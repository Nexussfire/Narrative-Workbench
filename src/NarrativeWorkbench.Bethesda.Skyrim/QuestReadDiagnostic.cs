namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record QuestReadDiagnostic(
    QuestReadDiagnosticSeverity Severity,
    string Message,
    string? SourceContext = null);
