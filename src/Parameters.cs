using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace DapperGuard;

public sealed partial class AliasAnalyzer
{
    private static readonly DiagnosticDescriptor Missing = new("DG002", "Missing Dapper parameter",
        "SQL references '@{0}' but the call supplies no matching parameter{1}",
        "Parameters", DiagnosticSeverity.Warning, true);
    private static readonly DiagnosticDescriptor Unused = new("DG003", "Unused Dapper parameter",
        "Parameter '{0}' is supplied but unused in the SQL", "Parameters", DiagnosticSeverity.Info, true);

    private sealed class Locals : TSqlFragmentVisitor
    {
        internal readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase);
        public override void ExplicitVisit(DeclareVariableElement node) => Names.Add(node.VariableName.Value);
    }

    private static void CheckParameters(ImmutableArray<IArgumentOperation> args, IOperation sql,
        TSqlScript script, Action<Diagnostic> report)
    {
        var statements = script.Batches[0].Statements;
        if (statements.Count == 0 || statements.Any(s => s is not (SelectStatement or InsertStatement or
            UpdateStatement or DeleteStatement or DeclareVariableStatement or SetVariableStatement))) return;
        var type = args.FirstOrDefault(a => !a.IsImplicit && a.Parameter?.Name == "commandType")?.Value;
        if (type is not null && !(type.ConstantValue is { HasValue: true, Value: null }))
        {
            while (type is IConversionOperation c) type = c.Operand;
            if (type.ConstantValue is not { HasValue: true, Value: 1 }) return;
        }
        var value = args.FirstOrDefault(a => !a.IsImplicit && (a.Parameter?.Name is "param" or "parameters"))?.Value;
        while (value is IConversionOperation { IsImplicit: true } conversion) value = conversion.Operand;
        var supplied = new Dictionary<string, Location>(StringComparer.OrdinalIgnoreCase);
        if (value?.Type is INamedTypeSymbol { IsAnonymousType: true } obj)
        {
            foreach (var p in obj.GetMembers().OfType<IPropertySymbol>())
            {
                if (supplied.ContainsKey(p.Name)) return; // case-only collisions
                supplied[p.Name] = value.Syntax.GetLocation();
            }
            if (value.Syntax is AnonymousObjectCreationExpressionSyntax creation)
                foreach (var member in creation.Initializers)
                    if (MemberName(member) is string key && supplied.ContainsKey(key))
                        supplied[key] = member.GetLocation();
        }
        else if (value != null && value.ConstantValue is not { HasValue: true, Value: null }) return;

        var locals = new Locals();
        script.Accept(locals);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in script.ScriptTokenStream)
        {
            if (t.TokenType != TSqlTokenType.Variable || !t.Text.StartsWith("@", StringComparison.Ordinal)
                || t.Text.StartsWith("@@", StringComparison.Ordinal) || locals.Names.Contains(t.Text)) continue;
            used.Add(t.Text.Substring(1));
        }
#if SCAN
        Survey.Add(6);
        if (used.Count + supplied.Count > 0) Survey.Add(7);
#endif
        var missing = used.Where(n => !supplied.ContainsKey(n)).ToArray();
        var extra = supplied.Keys.Where(n => !used.Contains(n)).ToArray();
        // Pair a single mismatch into one actionable warning.
        bool pair = missing.Length == 1 && extra.Length == 1;
        foreach (var name in missing)
        {
            var location = sql.Syntax.GetLocation();
            var props = ImmutableDictionary<string, string?>.Empty;
            // Offer a reviewed edit only on the inline object, never on a shared declaration.
            if (pair && value is IAnonymousObjectCreationOperation { Syntax: AnonymousObjectCreationExpressionSyntax creation }
                && SyntaxFacts.IsValidIdentifier(name))
            {
                var member = creation.Initializers.FirstOrDefault(m => MemberName(m) == extra[0]);
                if (member != null)
                {
                    string identifier = SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name;
                    location = member.NameEquals?.Name.GetLocation() ?? member.Expression.GetLocation();
                    string replacement = member.NameEquals == null
                        ? identifier + " = " + member.Expression.ToString() : identifier;
                    props = props.Add("replacement", replacement).Add("parameter", name);
                }
            }
            report(Diagnostic.Create(Missing, location, props, name,
                pair ? $", unused member '{extra[0]}' may need renaming" : ""));
        }
        if (!pair)
            foreach (var name in extra)
                report(Diagnostic.Create(Unused, supplied[name], name));
    }

    private static string? MemberName(AnonymousObjectMemberDeclaratorSyntax member) =>
        member.NameEquals?.Name.Identifier.ValueText ?? (member.Expression switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
            _ => null
        });
}
