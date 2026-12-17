using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public enum NarrativeExplanationCategory
{
    Requirement,
    StateCheck,
    IdentityCheck,
    QuestProgressCheck,
    InventoryCheck,
    LocationCheck,
    FactionCheck,
    AliasCheck,
    ScriptAction,
    StageEffect,
    DialogueAvailability,
    SceneRequirement,
    UnknownOrUnsupported,
}

public enum NarrativeExplanationConfidence
{
    Known,
    Resolved,
    PartiallyResolved,
    Unknown,
}

public sealed record NarrativeExplanationDetail
{
    public NarrativeExplanationDetail(string label, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Label = label;
        Value = value;
    }

    public string Label { get; }

    public string Value { get; }
}

public sealed record NarrativeExplanationSection
{
    public NarrativeExplanationSection(
        string title,
        IEnumerable<NarrativeExplanationDetail> details)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(details);
        Title = title;
        Details = Array.AsReadOnly(details.ToArray());
    }

    public string Title { get; }

    public IReadOnlyList<NarrativeExplanationDetail> Details { get; }
}

public sealed record NarrativeExplanation
{
    public NarrativeExplanation(
        string title,
        string summary,
        NarrativeExplanationCategory category,
        NarrativeExplanationConfidence confidence,
        IEnumerable<NarrativeExplanationSection>? sections = null,
        string? dialogueText = null,
        string? engineExpression = null,
        IEnumerable<string>? rawSourceContext = null,
        IEnumerable<string>? scriptsOrFragments = null,
        IEnumerable<string>? warnings = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(summary);
        Title = title;
        Summary = summary;
        Category = category;
        Confidence = confidence;
        Sections = Array.AsReadOnly((sections ?? []).ToArray());
        DialogueText = dialogueText;
        EngineExpression = engineExpression;
        RawSourceContext = Array.AsReadOnly(
            (rawSourceContext ?? []).ToArray());
        ScriptsOrFragments = Array.AsReadOnly(
            (scriptsOrFragments ?? []).ToArray());
        Warnings = Array.AsReadOnly((warnings ?? []).ToArray());
    }

    public string Title { get; }

    public string Summary { get; }

    public NarrativeExplanationCategory Category { get; }

    public NarrativeExplanationConfidence Confidence { get; }

    public IReadOnlyList<NarrativeExplanationSection> Sections { get; }

    public string? DialogueText { get; }

    public string? EngineExpression { get; }

    public IReadOnlyList<string> RawSourceContext { get; }

    public IReadOnlyList<string> ScriptsOrFragments { get; }

    public IReadOnlyList<string> Warnings { get; }
}

public interface INarrativeExplanationService
{
    NarrativeExplanation Explain(
        SkyrimNarrativeNode node,
        SkyrimQuestTopology topology);
}
