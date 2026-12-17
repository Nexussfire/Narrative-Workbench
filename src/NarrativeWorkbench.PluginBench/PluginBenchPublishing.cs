using System.Collections.ObjectModel;

namespace NarrativeWorkbench.PluginBench;

public enum PluginBenchDeploymentEvidence
{
    PluginHeader,
    AuthoredReference,
    AdapterRequirement,
    UserDeclaration,
}

public enum PluginBenchDeploymentIntentStatus
{
    Proven,
    UserDeclared,
    Unresolved,
    Invalid,
}

public enum PluginBenchRelativeOrder
{
    Before,
    After,
}

public enum PluginBenchDeploymentDiagnosticSeverity
{
    Information,
    Warning,
    Error,
}

public sealed record PluginBenchRequiredDependency(
    string PluginFilename,
    PluginBenchDeploymentEvidence Evidence,
    PluginBenchDeploymentIntentStatus Status,
    string? Reason = null,
    string? SourceIdentity = null);

public sealed record PluginBenchRelativeOrderConstraint(
    string OtherPluginFilename,
    PluginBenchRelativeOrder Order,
    PluginBenchDeploymentEvidence Evidence,
    PluginBenchDeploymentIntentStatus Status,
    string Reason);

public sealed record PluginBenchPluginGroupHint(
    string GroupName,
    PluginBenchDeploymentEvidence Evidence,
    PluginBenchDeploymentIntentStatus Status,
    string Reason);

public sealed record PluginBenchCompatibilityNote(
    string Message,
    string? RelatedPluginFilename,
    PluginBenchDeploymentEvidence Evidence,
    PluginBenchDeploymentIntentStatus Status);

public sealed record PluginBenchIncompatibility(
    string OtherPluginFilename,
    PluginBenchDeploymentEvidence Evidence,
    PluginBenchDeploymentIntentStatus Status,
    string Reason);

public sealed record PluginBenchPublishingIntent
{
    public PluginBenchPublishingIntent(
        IReadOnlyList<string> plannedOutputMasters,
        IReadOnlyList<PluginBenchRequiredDependency> requiredDependencies,
        IReadOnlyList<PluginBenchRelativeOrderConstraint> relativeOrderConstraints,
        IReadOnlyList<PluginBenchPluginGroupHint> pluginGroupHints,
        IReadOnlyList<PluginBenchCompatibilityNote> compatibilityNotes,
        IReadOnlyList<PluginBenchIncompatibility> incompatibilities)
    {
        ArgumentNullException.ThrowIfNull(plannedOutputMasters);
        ArgumentNullException.ThrowIfNull(requiredDependencies);
        ArgumentNullException.ThrowIfNull(relativeOrderConstraints);
        ArgumentNullException.ThrowIfNull(pluginGroupHints);
        ArgumentNullException.ThrowIfNull(compatibilityNotes);
        ArgumentNullException.ThrowIfNull(incompatibilities);

        PlannedOutputMasters = ReadOnly(plannedOutputMasters
            .Select(NormalizePluginName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase));
        RequiredDependencies = ReadOnly(requiredDependencies
            .Select(item => item with
            {
                PluginFilename = NormalizePluginName(item.PluginFilename),
                Reason = NormalizeOptional(item.Reason),
                SourceIdentity = NormalizeOptional(item.SourceIdentity),
            })
            .OrderBy(item => item.PluginFilename, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Evidence));
        RelativeOrderConstraints = ReadOnly(relativeOrderConstraints
            .Select(item => item with
            {
                OtherPluginFilename = NormalizePluginName(item.OtherPluginFilename),
                Reason = item.Reason?.Trim() ?? string.Empty,
            })
            .OrderBy(item => item.OtherPluginFilename, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Order));
        PluginGroupHints = ReadOnly(pluginGroupHints
            .Select(item => item with
            {
                GroupName = NormalizeRequired(item.GroupName, nameof(item.GroupName)),
                Reason = item.Reason?.Trim() ?? string.Empty,
            })
            .OrderBy(item => item.GroupName, StringComparer.OrdinalIgnoreCase));
        CompatibilityNotes = ReadOnly(compatibilityNotes
            .Select(item => item with
            {
                Message = NormalizeRequired(item.Message, nameof(item.Message)),
                RelatedPluginFilename = string.IsNullOrWhiteSpace(item.RelatedPluginFilename)
                    ? null
                    : NormalizePluginName(item.RelatedPluginFilename),
            })
            .OrderBy(item => item.RelatedPluginFilename, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Message, StringComparer.Ordinal));
        Incompatibilities = ReadOnly(incompatibilities
            .Select(item => item with
            {
                OtherPluginFilename = NormalizePluginName(item.OtherPluginFilename),
                Reason = item.Reason?.Trim() ?? string.Empty,
            })
            .OrderBy(item => item.OtherPluginFilename, StringComparer.OrdinalIgnoreCase));
    }

    public IReadOnlyList<string> PlannedOutputMasters { get; }

    public IReadOnlyList<PluginBenchRequiredDependency> RequiredDependencies { get; }

    public IReadOnlyList<PluginBenchRelativeOrderConstraint> RelativeOrderConstraints { get; }

    public IReadOnlyList<PluginBenchPluginGroupHint> PluginGroupHints { get; }

    public IReadOnlyList<PluginBenchCompatibilityNote> CompatibilityNotes { get; }

    public IReadOnlyList<PluginBenchIncompatibility> Incompatibilities { get; }

    public static PluginBenchPublishingIntent FromDeclaredMasters(
        IEnumerable<string> declaredMasters)
    {
        ArgumentNullException.ThrowIfNull(declaredMasters);
        var masters = declaredMasters
            .Select(NormalizePluginName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return new PluginBenchPublishingIntent(
            masters,
            masters.Select(master => new PluginBenchRequiredDependency(
                master,
                PluginBenchDeploymentEvidence.PluginHeader,
                PluginBenchDeploymentIntentStatus.Proven,
                "Declared by the imported plugin header.")).ToArray(),
            [],
            [],
            [],
            []);
    }

    private static ReadOnlyCollection<T> ReadOnly<T>(IEnumerable<T> source) =>
        Array.AsReadOnly(source.ToArray());

    private static string NormalizePluginName(string value)
    {
        var normalized = NormalizeRequired(value, nameof(value));
        if (!string.Equals(normalized, Path.GetFileName(normalized), StringComparison.Ordinal))
        {
            throw new ArgumentException("Plugin identities must be filenames, not paths.");
        }

        return normalized;
    }

    private static string NormalizeRequired(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        return value.Trim();
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record PluginBenchDeploymentDiagnostic(
    PluginBenchDeploymentDiagnosticSeverity Severity,
    string Code,
    string Message,
    string? SourceContext = null);

public sealed record PluginBenchPublishingValidationResult
{
    public PluginBenchPublishingValidationResult(
        IReadOnlyList<PluginBenchDeploymentDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
    }

    public IReadOnlyList<PluginBenchDeploymentDiagnostic> Diagnostics { get; }

    public bool IsValid => Diagnostics.All(diagnostic =>
        diagnostic.Severity != PluginBenchDeploymentDiagnosticSeverity.Error);
}

public sealed class PluginBenchPublishingIntentValidator
{
    public PluginBenchPublishingValidationResult Validate(PluginBenchManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var diagnostics = new List<PluginBenchDeploymentDiagnostic>();
        var intent = manifest.PublishingIntent;
        var currentPlugin = manifest.OriginalPluginFilename;

        foreach (var dependency in intent.RequiredDependencies)
        {
            ValidateStatus(dependency.Status, dependency.PluginFilename);
            if (SamePlugin(dependency.PluginFilename, currentPlugin))
            {
                Error("DEP_SELF_REFERENCE", "A plugin cannot depend on itself.", dependency.PluginFilename);
            }

            if (!intent.PlannedOutputMasters.Contains(
                    dependency.PluginFilename,
                    StringComparer.OrdinalIgnoreCase))
            {
                Error(
                    "DEP_NOT_PLANNED",
                    $"Required dependency '{dependency.PluginFilename}' is absent from the intended output master list.",
                    dependency.PluginFilename);
            }

            if (dependency.Evidence != PluginBenchDeploymentEvidence.PluginHeader
                && string.IsNullOrWhiteSpace(dependency.Reason))
            {
                Error("DEP_REASON_REQUIRED", "A non-header dependency requires an explanation.", dependency.PluginFilename);
            }

            if (dependency.Evidence == PluginBenchDeploymentEvidence.AuthoredReference
                && string.IsNullOrWhiteSpace(dependency.SourceIdentity))
            {
                Error(
                    "AUTHORED_REFERENCE_SOURCE_REQUIRED",
                    "A dependency derived from an authored reference must retain the source identity that proves it.",
                    dependency.PluginFilename);
            }
        }

        foreach (var duplicate in intent.RequiredDependencies
                     .GroupBy(item => item.PluginFilename, StringComparer.OrdinalIgnoreCase)
                     .Where(group => group.Count() > 1))
        {
            Error("DEP_DUPLICATE", $"Dependency '{duplicate.Key}' is declared more than once.", duplicate.Key);
        }

        foreach (var plannedMaster in intent.PlannedOutputMasters)
        {
            if (SamePlugin(plannedMaster, currentPlugin))
            {
                Error("MASTER_SELF_REFERENCE", "A plugin cannot list itself as an intended output master.", plannedMaster);
            }
        }

        foreach (var master in manifest.DeclaredMasters)
        {
            if (!intent.RequiredDependencies.Any(dependency =>
                    SamePlugin(dependency.PluginFilename, master)))
            {
                Error("HEADER_DEP_MISSING", $"Declared master '{master}' is missing from required dependencies.", master);
            }
        }

        foreach (var constraint in intent.RelativeOrderConstraints)
        {
            ValidateStatus(constraint.Status, constraint.OtherPluginFilename);
            if (SamePlugin(constraint.OtherPluginFilename, currentPlugin))
            {
                Error("ORDER_SELF_REFERENCE", "A plugin cannot be ordered relative to itself.", constraint.OtherPluginFilename);
            }


            if (string.IsNullOrWhiteSpace(constraint.Reason))
            {
                Error("ORDER_REASON_REQUIRED", "A relative ordering rule requires an explanation.", constraint.OtherPluginFilename);
            }
        }


        foreach (var hint in intent.PluginGroupHints)
        {
            ValidateStatus(hint.Status, hint.GroupName);
            if (string.IsNullOrWhiteSpace(hint.Reason))
            {
                Error("GROUP_REASON_REQUIRED", "A plugin group hint requires an explanation.", hint.GroupName);
            }
        }

        foreach (var group in intent.RelativeOrderConstraints
                     .GroupBy(item => item.OtherPluginFilename, StringComparer.OrdinalIgnoreCase))
        {
            if (group.Select(item => item.Order).Distinct().Count() > 1)
            {
                Error("ORDER_CYCLE", $"'{currentPlugin}' is constrained both before and after '{group.Key}'.", group.Key);
            }
        }

        foreach (var incompatibility in intent.Incompatibilities)
        {
            ValidateStatus(incompatibility.Status, incompatibility.OtherPluginFilename);
            if (SamePlugin(incompatibility.OtherPluginFilename, currentPlugin))
            {
                Error("INCOMPATIBLE_SELF", "A plugin cannot be incompatible with itself.", currentPlugin);
            }


            if (string.IsNullOrWhiteSpace(incompatibility.Reason))
            {
                Error("INCOMPATIBILITY_REASON_REQUIRED", "An incompatibility declaration requires an explanation.", incompatibility.OtherPluginFilename);
            }
        }


        foreach (var note in intent.CompatibilityNotes)
        {
            ValidateStatus(note.Status, note.RelatedPluginFilename ?? note.Message);
        }

        return new PluginBenchPublishingValidationResult(
            Array.AsReadOnly(diagnostics.ToArray()));

        void Error(string code, string message, string? context) =>
            diagnostics.Add(new PluginBenchDeploymentDiagnostic(
                PluginBenchDeploymentDiagnosticSeverity.Error,
                code,
                message,
                context));

        void ValidateStatus(
            PluginBenchDeploymentIntentStatus status,
            string context)
        {
            if (status == PluginBenchDeploymentIntentStatus.Invalid)
            {
                Error("INTENT_INVALID", "The deployment intent is explicitly marked invalid.", context);
            }
            else if (status == PluginBenchDeploymentIntentStatus.Unresolved)
            {
                diagnostics.Add(new PluginBenchDeploymentDiagnostic(
                    PluginBenchDeploymentDiagnosticSeverity.Warning,
                    "INTENT_UNRESOLVED",
                    "The deployment intent requires resolution before publishing metadata can be emitted.",
                    context));
            }
        }
    }

    private static bool SamePlugin(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
