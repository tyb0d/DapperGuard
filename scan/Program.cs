using System.IO.Compression;
using System.Collections.Immutable;
using System.Text.RegularExpressions;
using DapperGuard;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

var expanded = Environment.GetEnvironmentVariable("EXPANDED") == "1";
var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
    .Append(typeof(Dapper.SqlMapper).Assembly.Location).Distinct()
    .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
var pattern = new Regex(@"^Query(?:(?:First|Single)(?:OrDefault)?)?(?:Async)?$");
Console.WriteLine("repo,files,candidates,bound,dto,resolvedSql,parsed,aliased,aliases,unmatched,checked,parameterized,DG001,DG002,DG003,DG004");
foreach (var file in args)
{
    using var archive = ZipFile.OpenRead(file);
    var repo = Path.GetFileNameWithoutExtension(file).Replace("__","/");
    var trees = archive.Entries.Where(e => e.Name.EndsWith(".cs") && e.Length < 1000000)
        .Where(e => repo != "DapperLib/Dapper" || e.FullName.Contains("/tests/Dapper.Tests/"))
        .Select(e=>{
        using var reader = new StreamReader(e.Open());
        return CSharpSyntaxTree.ParseText(reader.ReadToEnd(),path:e.FullName.Substring(e.FullName.IndexOf('/')+1));
    }).ToArray();
    var compilation = CSharpCompilation.Create("Survey", trees, refs,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    compilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("""
        global using System;
        global using System.Collections.Generic;
        global using System.Linq;
        global using System.Threading.Tasks;
        namespace Microsoft.Data.SqlClient { public abstract class SqlConnection : System.Data.Common.DbConnection {} }
        namespace System.Data.SqlClient { public abstract class SqlConnection : System.Data.Common.DbConnection {} }
        """));
    int candidates=0,bound=0;
    var diagnostics = new List<Diagnostic>();
    Survey.Reset(repo);
    foreach(var tree in trees)
    {
        if (!expanded && !tree.GetText().ToString().Contains("Query")) continue;
        var model = compilation.GetSemanticModel(tree);
        foreach (var syntax in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var name = syntax.Expression switch {
                MemberAccessExpressionSyntax m => m.Name, MemberBindingExpressionSyntax b => b.Name,
                GenericNameSyntax g => g, _ => null };
            if (name == null) continue;
            if (expanded)
            {
                if (name.Arity > 1 || (!pattern.IsMatch(name.Identifier.ValueText) &&
                    name.Identifier.ValueText is not ("Execute" or "ExecuteAsync" or "ExecuteScalar" or
                        "ExecuteScalarAsync" or "QueryMultiple" or "QueryMultipleAsync"))) continue;
            }
            else if(name is not GenericNameSyntax { Arity: 1 } || !pattern.IsMatch(name.Identifier.ValueText)) continue;
            candidates++;
            if(model.GetOperation(syntax) is IInvocationOperation op &&
                op.TargetMethod.ContainingType.ToDisplayString()=="Dapper.SqlMapper" &&
                op.TargetMethod.ContainingAssembly.Name=="Dapper")
            {
                bound++;
                AliasAnalyzer.Inspect(op, diagnostics.Add, default);
            }
        }
    }
    foreach(var d in diagnostics) Console.Error.WriteLine(repo+" "+d);
    if(diagnostics.Any(d=>d.Id is not ("DG001" or "DG002" or "DG003" or "DG004"))) throw new Exception("Analyzer failure");
    Console.WriteLine($"{repo},{trees.Length},{candidates},{bound},{string.Join(',',Survey.Counts)},{diagnostics.Count(d=>d.Id=="DG001")},{diagnostics.Count(d=>d.Id=="DG002")},{diagnostics.Count(d=>d.Id=="DG003")},{diagnostics.Count(d=>d.Id=="DG004")}");
}
internal static class Survey
{
    public static string Repo = "";
    public static int[] Counts = new int[8];
    public static void Reset(string repo) { Repo=repo; Array.Clear(Counts); }
    public static void Add(int i,int n=1) => Interlocked.Add(ref Counts[i],n);
}
