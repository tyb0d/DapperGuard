using System.Collections.Immutable;
using System.Composition;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Text;

namespace DapperGuard;

[ExportCodeFixProvider(LanguageNames.CSharp), Shared]
public sealed class AliasFix : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create("DG001", "DG002");
    public override FixAllProvider? GetFixAllProvider() => null;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (!diagnostic.Properties.TryGetValue("replacement", out var replacement) || replacement == null) continue;
            var title = diagnostic.Properties.TryGetValue("parameter", out var parameter)
                ? "Bind this value to @" + parameter : "Change alias to " + replacement;
            context.RegisterCodeFix(CodeAction.Create(title, async ct =>
            {
                var text = await context.Document.GetTextAsync(ct).ConfigureAwait(false);
                return context.Document.WithText(text.WithChanges(new TextChange(diagnostic.Location.SourceSpan, replacement)));
            }, diagnostic.Id + ":" + replacement), diagnostic);
        }
        return Task.CompletedTask;
    }
}
