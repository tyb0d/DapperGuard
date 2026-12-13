using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace DapperGuard;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed partial class AliasAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule = new("DG001", "Possible Dapper alias typo",
        "Alias '{0}' does not match a member of {1}, possible match '{2}'",
        "Mapping", DiagnosticSeverity.Warning, true);

    private static readonly DiagnosticDescriptor Duplicate = new("DG004", "Duplicate Dapper result column",
        "Column '{0}' occurs more than once in the result for {1}. Give each column a distinct name.",
        "Mapping", DiagnosticSeverity.Warning, true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule, Missing, Unused, Duplicate);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterOperationAction(Analyze, OperationKind.Invocation);
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        Inspect((IInvocationOperation)context.Operation, context.ReportDiagnostic, context.CancellationToken);
    }

    internal static void Inspect(IInvocationOperation call, Action<Diagnostic> report, System.Threading.CancellationToken token)
    {
        var method = call.TargetMethod;
        bool queryMethod = method.Name is "Query" or "QueryAsync" or "QueryFirst" or "QueryFirstAsync"
            or "QueryFirstOrDefault" or "QueryFirstOrDefaultAsync" or "QuerySingle" or "QuerySingleAsync"
            or "QuerySingleOrDefault" or "QuerySingleOrDefaultAsync";
        if ((!queryMethod && method.Name is not ("Execute" or "ExecuteAsync" or "ExecuteScalar" or "ExecuteScalarAsync"
            or "QueryMultiple" or "QueryMultipleAsync")) || method.TypeArguments.Length > 1
            || method.ContainingAssembly.Name != "Dapper" || method.ContainingType.ToDisplayString() != "Dapper.SqlMapper") return;

        var dto = queryMethod && !method.Parameters.Any(p => p.Name == "splitOn") ? method.TypeArguments.FirstOrDefault() as INamedTypeSymbol : null;
        if (dto is not { TypeKind: TypeKind.Class, SpecialType: SpecialType.None }
            || !dto.InstanceConstructors.Any(c => c.Parameters.Length == 0)) dto = null;
#if SCAN
        if (dto != null) Survey.Add(0);
#endif
        var args = call.Arguments;
        var arg = args.FirstOrDefault(a => a.Parameter?.Name == "sql")?.Value;
        if (arg == null && args.FirstOrDefault(a => a.Parameter?.Type.ToDisplayString() == "Dapper.CommandDefinition")
            ?.Value is IObjectCreationOperation command)
        {
            args = command.Arguments;
            arg = args.FirstOrDefault(a => a.Parameter?.Ordinal == 0)?.Value;
        }
        if (arg == null) return;
        var sql = arg.ConstantValue is { HasValue: true, Value: string text } ? text : SingleUseSql(arg, token);
        if (sql == null || sql.Length > 65536) return;
#if SCAN
        if (dto != null) Survey.Add(1);
#endif
        token.ThrowIfCancellationRequested();
        var tree = new TSql160Parser(true).Parse(new StringReader(sql), out var errors);
        if (errors.Count != 0 || tree is not TSqlScript script || script.Batches.Count != 1) return;
        CheckParameters(args, arg, script, report);
        if (dto == null) return;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var type = dto; type != null; type = type.BaseType)
            foreach (var m in type.GetMembers())
                if (!m.IsStatic && (m is IPropertySymbol { SetMethod: not null, IsIndexer: false } ||
                    m is IFieldSymbol { IsImplicitlyDeclared: false })) names.Add(m.Name);
        if (names.Count == 0) return;

        if (script.Batches[0].Statements.Count != 1
            || script.Batches[0].Statements[0] is not SelectStatement { QueryExpression: QuerySpecification query }
            || query.SelectElements.Any(e => e is not SelectScalarExpression)) return;

#if SCAN
        Survey.Add(2);
#endif
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var aliases = new List<Identifier>();
        foreach (var item in query.SelectElements.Cast<SelectScalarExpression>())
        {
            var id = item.ColumnName?.Identifier;
            if (id != null) aliases.Add(id);
            var name = item.ColumnName?.Value ??
                (item.Expression as ColumnReferenceExpression)?.MultiPartIdentifier?.Identifiers.LastOrDefault()?.Value;
            if (name != null && !selected.Add(name))
            {
                TSqlFragment fragment = item.ColumnName ?? (TSqlFragment)item.Expression;
                var duplicate = ProjectionLocation(arg, sql, fragment) ?? arg.Syntax.GetLocation();
                report(Diagnostic.Create(Duplicate, duplicate, name, dto.Name));
            }
        }

#if SCAN
        if (aliases.Count > 0) Survey.Add(3);
        Survey.Add(4, aliases.Count);
        foreach (var a in aliases.Where(a => !names.Contains(a.Value)))
        {
            Survey.Add(5);
            Console.Error.WriteLine($"{Survey.Repo} {arg.Syntax.GetLocation().GetLineSpan()} {dto.Name}.{a.Value} candidates: {string.Join(",", names.Take(35))}");
        }
#endif
        var ignoreUnderscores = aliases.Any(a => a.Value.Contains("_")) && UnderscoreModeEnabled(call, token);
        foreach (var alias in aliases)
        {
            var bad = alias.Value;
            if (names.Contains(bad) || bad.Length < 3) continue;
            if (ignoreUnderscores && names.Any(n => string.Equals(n.Replace("_", ""), bad.Replace("_", ""),
                StringComparison.OrdinalIgnoreCase))) continue;
            var matches = names.Where(n => !selected.Contains(n) && OneEdit(bad, n)).Take(2).ToArray();
            if (matches.Length != 1) continue;

            // Only edit a literal when the decoded SQL occurs verbatim at a known source offset.
            var exact = ProjectionLocation(arg, sql, alias);
            var location = exact ?? arg.Syntax.GetLocation();
            var props = ImmutableDictionary<string, string?>.Empty;
            if (exact != null) props = props.Add("replacement", "[" + matches[0] + "]");
            report(Diagnostic.Create(Rule, location, props, bad, dto.Name, matches[0]));
        }
    }

    private static Location? ProjectionLocation(IOperation arg, string sql, TSqlFragment fragment)
    {
        if (arg.Syntax is not LiteralExpressionSyntax literal) return null;
        var raw = literal.Token.Text;
        var start = raw.IndexOf(sql, StringComparison.Ordinal);
        if (start < 0 || start != raw.LastIndexOf(sql, StringComparison.Ordinal)) return null;
        var span = new TextSpan(literal.SpanStart + start + fragment.StartOffset, fragment.FragmentLength);
        return Location.Create(literal.SyntaxTree, span);
    }

    // A single use rules out assignment, capture elsewhere and ref/out escapes.
    // Keep the diagnostic on the use and never rewrite a separate declaration.
    private static string? SingleUseSql(IOperation arg, System.Threading.CancellationToken token)
    {
        if (arg is not ILocalReferenceOperation local || local.Local.RefKind != RefKind.None
            || local.Local.DeclaringSyntaxReferences.Length != 1 || arg.SemanticModel is not { } model
            || local.Local.DeclaringSyntaxReferences[0].GetSyntax(token) is not VariableDeclaratorSyntax
               { Initializer.Value: var value, Parent.Parent.Parent: BlockSyntax block }
            || model.GetConstantValue(value, token) is not { HasValue: true, Value: string sql }) return null;

        foreach (var name in block.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (name.Span == arg.Syntax.Span || name.Identifier.ValueText != local.Local.Name) continue;
            if (SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(name, token).Symbol, local.Local)) return null;
        }
        return sql;
    }

    // Only trust an explicit setting immediately before this statement in the same block.
    private static bool UnderscoreModeEnabled(IInvocationOperation call, System.Threading.CancellationToken token)
    {
        if (call.Syntax.FirstAncestorOrSelf<StatementSyntax>() is not { Parent: BlockSyntax block } statement
            || call.SemanticModel is not { } model) return false;
        int index = block.Statements.IndexOf(statement);
        if (index < 1 || block.Statements[index - 1] is not ExpressionStatementSyntax previous) return false;
        return model.GetOperation(previous.Expression, token) is ISimpleAssignmentOperation
            { Target: IPropertyReferenceOperation target, Value.ConstantValue: { HasValue: true, Value: true } }
            && target.Property.Name == "MatchNamesWithUnderscores"
            && target.Property.ContainingType.ToDisplayString() == "Dapper.DefaultTypeMap"
            && target.Property.ContainingAssembly.Name == "Dapper";
    }

    // One insertion, deletion, substitution or adjacent transposition.
    private static bool OneEdit(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1) return false;
        a = a.ToUpperInvariant();
        b = b.ToUpperInvariant();
        if (a.Length < b.Length) (a, b) = (b, a);
        int i = 0;
        while (i < b.Length && a[i] == b[i]) i++;
        if (a.Length != b.Length) return a.Substring(i + 1) == b.Substring(i);
        return i < b.Length && (a.Substring(i + 1) == b.Substring(i + 1)
            || i + 1 < b.Length && a[i] == b[i + 1] && a[i + 1] == b[i]
            && a.Substring(i + 2) == b.Substring(i + 2));
    }
}
