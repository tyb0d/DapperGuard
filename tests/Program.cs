using System.Collections.Immutable;
using Dapper;
using DapperGuard;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

using var workspace = new AdhocWorkspace();
var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
    .Append(typeof(Dapper.SqlMapper).Assembly.Location).Distinct()
    .Select(path => MetadataReference.CreateFromFile(path));
var project = workspace.AddProject("Test", LanguageNames.CSharp)
    .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
    .AddMetadataReferences(refs);
var analyzer = new AliasAnalyzer();
var count = 0;

async Task<ImmutableArray<Diagnostic>> Analyze(Document doc)
{
    var compilation = (await doc.Project.GetCompilationAsync())!;
    var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);
    if (errors.Any()) throw new Exception(string.Join("\n", errors));
    return await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(analyzer))
        .GetAnalyzerDiagnosticsAsync();
}

async Task Check(string label, string source, string? replace = null, string? expected = null, bool reportOnly = false, string id = "DG001")
{
    var doc = project.AddDocument("Case.cs", SourceText.From(source));
    var diagnostics = await Analyze(doc);
    var wanted = replace != null || reportOnly ? 1 : 0;
    if (diagnostics.Length != wanted || diagnostics.Any(d => d.Id != id))
        throw new Exception($"{label} expected {wanted}, got {string.Join(", ", diagnostics)}");
    if (wanted == 1)
    {
        var actions = new List<CodeAction>();
        await new AliasFix().RegisterCodeFixesAsync(new CodeFixContext(doc, diagnostics.Single(),
            (a, _) => actions.Add(a), default));
        if (reportOnly && actions.Count != 0) throw new Exception(label + " unsafe fix");
        if (!reportOnly)
        {
            var ops = await actions.Single().GetOperationsAsync(default);
            var edited = ops.OfType<ApplyChangesOperation>().Single().ChangedSolution.GetDocument(doc.Id)!;
            if ((await edited.GetTextAsync()).ToString() != source.Replace(replace!, expected)
                || !(await Analyze(edited)).IsEmpty) throw new Exception(label + " incorrect edit");
        }
    }
    Console.WriteLine("PASS " + label);
    count++;
}

const string header = """
using System;
using System.Data;
using Dapper;
class Parent { public string LastName {get;set;} }
class Person : Parent { public string FirstName {get;set;} public int Id; public int Cat; public int Cut; }
class Reader { public object Read(IDbConnection db, string sql) =>
""";
string Query(string sql, string method = "Query") => header + $"db.{method}<Person>({sql}); }}";
foreach (var typo in new[] {"FristName","FirstNme","FirstNamee","FirstNamo"})
    await Check(typo, Query($"\"SELECT x AS {typo} FROM T\""), typo, "[FirstName]");
await Check("async", Query("@\"select 1 as [Idd]\"", "QueryAsync"), "[Idd]", "[Id]");
await Check("raw", Query("\"\"\"select 1 as LastNme\"\"\"", "QuerySingle"), "LastNme", "[LastName]");
await Check("correct", Query("\"select 1 as firstname, 2 AS [ID]\""));
await Check("partial", Query("\"select 1 as LastName\""));
await Check("ambiguous", Query("\"select 1 as Cot\""));
await Check("already assigned", Query("\"select FirstName, 1 as FristName from T\""));
await Check("wildcard", Query("\"select *, 1 as FristName from T\""));
await Check("dynamic", Query("sql"));
await Check("invalid SQL", Query("\"select from as FristName\""));
await Check("multiple statements", Query("\"select 1 as FristName; select 2\""));
await Check("escaped", Query("\"select 1\\nas FristName\""), reportOnly:true);
await Check("other API", header + "Query<Person>(\"select 1 as FristName\"); object Query<T>(string s) => s; }");
await Check("named parameter", Query("sql: \"select 1 as FristName\""), "FristName", "[FirstName]");
await Check("not a near miss", Query("\"select 1 as ExtraColumn\""));
string Block(string body) => header.Replace("string sql) =>", "string sql) {") + body + " } }";
await Check("explicit underscore mapping", Block("""
    DefaultTypeMap.MatchNamesWithUnderscores = true;
    return db.Query<Person>("select 1 as first_name");
    """));
await Check("disabled underscore mapping", Block("""
    DefaultTypeMap.MatchNamesWithUnderscores = false;
    return db.Query<Person>("select 1 as first_name");
    """), "first_name", "[FirstName]");
await Check("default strict mapping", Query("\"select 1 as first_name\""), "first_name", "[FirstName]");
await Check("single use local", Block("""
    var query = "select 1 as FristName";
    return db.Query<Person>(query);
    """), reportOnly:true);
await Check("reassigned local", Block("""
    var query = "select 1 as FristName";
    query = sql;
    return db.Query<Person>(query);
    """));
await Check("reused local", Block("""
    var query = "select 1 as FristName";
    Console.WriteLine(query);
    return db.Query<Person>(query);
    """));
await Check("inline command", Query("new CommandDefinition(\"select 1 as FristName\")"), "FristName", "[FirstName]");
await Check("dynamic command", Query("new CommandDefinition(sql)"));
async Task Params(string label, string call, params string[] expected)
{
    var doc = project.AddDocument("Parameters.cs", SourceText.From(header + call + "; }"));
    var result = await Analyze(doc);
    if (!result.Select(d => d.Id).Order().SequenceEqual(expected.Order()))
        throw new Exception($"{label} expected {string.Join(",", expected)}, got {string.Join(", ", result)}");
    Console.WriteLine("PASS " + label);
    count++;
}
await Params("mismatch", """db.Query<Person>("select * from People where Id=@UserId", new { Id = 1 })""", "DG002");
await Params("omitted", """db.Query<int>("select @Id")""", "DG002");
await Params("null", """db.Query("select @Id", null)""", "DG002");
await Params("unused", """db.Query("select @a", new { a=1, b=2 })""", "DG003");
await Params("extra only", """db.Query("select 1", new { x=1 })""", "DG003");
await Params("ignore comments and strings", """db.Query("select '@A', @@VERSION /* @B */ -- @C")""");
await Params("declare", """db.Execute("declare @x int = @input; set @x=@x+1; select @x",new { input=1 })""");
await Params("repeat", """db.Query("select @A, @a, @A")""", "DG002");
await Params("case", """db.Query("select @A, @a", new { a=1 })""");
await Params("named args", """db.ExecuteAsync(param:new { a=1 },sql:"update T set a=@a where b=@b")""", "DG002");
await Params("delete", """db.Execute("delete from T where Id=@Id")""", "DG002");
await Params("insert", """db.Execute("insert into T (x) values (@x)", new {x=1})""");
await Params("scalar", """db.ExecuteScalar<int>("select @a")""", "DG002");
await Params("multiple", """db.QueryMultiple("select @a; select @b")""", "DG002","DG002");
await Params("procedure", """db.Query("GetUser", new { x=1 },commandType:CommandType.StoredProcedure)""");
await Params("text", """db.Query("select @x",commandType:CommandType.Text)""", "DG002");
await Params("command parameter", """db.Query<Person>(new CommandDefinition("select @x",new { a=1 }))""", "DG002");
await Params("unknown params", """db.Query("select @x", new DynamicParameters())""");
await Params("unknown sql", """db.Query(sql, new { x=1 })""");
await Params("list expansion skip", """db.Query("select * from T where Id in @Ids",new { Ids = new[] { 1 } })""");
await Params("alias plus missing", """db.Query<Person>("select @x as FristName")""", "DG001","DG002");
await Params("missing value in predicate", """db.Execute("delete from Sample where Id=@itemId and @label=@value and Kind=@kind", new {itemId=1,label="apple",kind="fruit"})""", "DG002");
await Params("corrected predicate", """db.Execute("delete from Sample where Id=@itemId and Label=@label and Kind=@kind", new {itemId=1,label="apple",kind="fruit"})""");
await Params("duplicate alias", """db.Query<Person>("select 1 as Id, 2 as [ID]")""", "DG004");
await Params("duplicate joined column", """db.QueryAsync<Person>("select a.Id, b.Id from A a join B b on a.Id=b.Id")""", "DG004");
await Params("mixed alias and bare column", """db.Query<Person>("select a.Id, b.X as Id from A a, B b")""", "DG004");
await Params("distinct aliases", """db.Query<Person>("select a.Id as Cat, b.Id as Cut from A a, B b")""");
await Params("ignore nested select", """db.Query<Person>("select (select 1 as Id) as Cat, 2 as Id")""");
await Params("skip multi-map", """db.Query<Person, Person, Person>("select 1 as Id, 2 as Id", (a,b)=>a)""");
await Params("skip runtime multi-map", """db.QueryAsync<Person>("select 1 as Id, 2 as Id", new[] { typeof(Person), typeof(Person) }, parts => (Person)parts[0])""");
await Params("skip wildcard duplicates", """db.Query<Person>("select *, Id, Id from A")""");
await Params("three occurrences", """db.Query<Person>("select 1 as Id, 2 as Id, 3 as Id")""", "DG004","DG004");
await Check("explicit parameter rename", Query(""" "select @UserId", new { Id = 1 }"""), "Id = 1", "UserId = 1", id:"DG002");
await Check("inferred parameter", Query(""" "select @UserId", new { sql }"""), "{ sql }", "{ UserId = sql }", id:"DG002");
await Check("preserve expression", Query(""" "select @UserId", new { sql.Length }"""), "{ sql.Length }", "{ UserId = sql.Length }", id:"DG002");
await Check("parameter keyword", Query(""" "select @class", new { Id = 1 }"""), "Id = 1", "@class = 1", id:"DG002");
await Check("do not edit shared parameters", Block("""
    var args = new { Id = 1 };
    return db.Query<Person>("select @UserId", args);
    """), reportOnly:true, id:"DG002");
await Check("no value to rename", Query("\"select @UserId\""), reportOnly:true, id:"DG002");
foreach (var path in args)
{
    var source = File.ReadAllText(path);
    await Check(Path.GetFileName(path), source);
    var pair = Path.GetFileNameWithoutExtension(path) switch
    {
        "orders" => ("as ordernumber", "as ordernubmer"),
        "groups" => ("as [{nameof(MeetingGroupDto.Name)}]", "as [Naem]"),
        "fooz" => ("as [Id]", "as [Idd]"),
        _ => throw new Exception(path)
    };
    await Check(path + " injected typo", source.Replace(pair.Item1, pair.Item2),
        reportOnly: path.EndsWith("groups.cs"),
        replace: path.EndsWith("orders.cs") ? "ordernubmer" : path.EndsWith("fooz.cs") ? "[Idd]" : null,
        expected: path.EndsWith("orders.cs") ? "[ordernumber]" : "[Id]");
}
foreach (var column in new[] { "FristName", "FirstName" })
{
    using var table = new System.Data.DataTable();
    table.Columns.Add(column, typeof(string));
    table.Rows.Add("Tyler");
    using var reader = table.CreateDataReader();
    var value = reader.Parse<SampleUser>().Single().FirstName;
    if (value != (column == "FirstName" ? "Tyler" : null)) throw new Exception("Unexpected Dapper mapping");
    Console.WriteLine($"PASS Dapper runtime {column} -> {value ?? "null"}");
    count++;
}
Console.WriteLine($"{count} passed");

public class SampleUser { public string? FirstName { get; set; } }
