namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimNarrativeProjectionDiagnostic
{
    public SkyrimNarrativeProjectionDiagnostic(
        QuestReadDiagnosticSeverity severity,
        string message,
        string? nodeIdentifier = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        Severity = severity;
        Message = message;
        NodeIdentifier = nodeIdentifier;
    }

    public QuestReadDiagnosticSeverity Severity { get; }

    public string Message { get; }

    public string? NodeIdentifier { get; }
}
