using ICSharpCode.AvalonEdit.Document;
using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.App.Wpf;

internal static class ScribeCodeActionApplicator
{
    public static bool TryApply(
        TextDocument document,
        PapyrusCodeAction action,
        long documentVersion,
        long workspaceGeneration,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(action);
        if (action.DocumentVersion != documentVersion
            || action.WorkspaceGeneration != workspaceGeneration)
        {
            error = "The selected Scribe fix is stale.";
            return false;
        }
        var edits = action.Edits.OrderByDescending(value =>
            value.Span.Start.Offset).ToArray();
        if (edits.Count(value => value.Span.Length == 0
                && value.Span.Start.Offset == document.TextLength) > 1
            || edits.Any(value => value.Span.Start.Offset < 0
                || value.Span.End.Offset > document.TextLength)
            || edits.Zip(edits.Skip(1), (later, earlier) =>
                    earlier.Span.End.Offset > later.Span.Start.Offset
                    || earlier.Span.Length == 0 && later.Span.Length == 0
                    && earlier.Span.Start.Offset == later.Span.Start.Offset)
                .Any(value => value))
        {
            error = "The selected Scribe fix contains invalid or overlapping edits.";
            return false;
        }
        using (document.RunUpdate())
        {
            foreach (var edit in edits)
                document.Replace(edit.Span.Start.Offset,
                    edit.Span.Length, edit.NewText);
        }
        error = null;
        return true;
    }
}
