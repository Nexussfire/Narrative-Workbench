namespace NarrativeWorkbench.Authoring;

public sealed record PluginBenchDraftCatalogEntry(
    string? DraftPath,
    NarrativeAuthoringDocument Document);

public sealed record PluginBenchDraftCatalogDiagnostic(
    AuthoringDiagnosticSeverity Severity,
    string Message,
    string? SourcePath = null);

public sealed record PluginBenchDraftCatalogResult(
    IReadOnlyList<PluginBenchDraftCatalogEntry> Entries,
    IReadOnlyList<PluginBenchDraftCatalogDiagnostic> Diagnostics);

public sealed class PluginBenchDraftCatalog
{
    private readonly NarrativeAuthoringDocumentReader _reader;

    public PluginBenchDraftCatalog(
        NarrativeAuthoringDocumentReader? reader = null)
    {
        _reader = reader ?? new NarrativeAuthoringDocumentReader();
    }

    public async Task<PluginBenchDraftCatalogResult> LoadAsync(
        string draftsDirectory,
        string pluginBenchProjectId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(draftsDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginBenchProjectId);
        cancellationToken.ThrowIfCancellationRequested();
        if (!Directory.Exists(draftsDirectory))
        {
            return new PluginBenchDraftCatalogResult([], []);
        }

        var entries = new List<PluginBenchDraftCatalogEntry>();
        var diagnostics = new List<PluginBenchDraftCatalogDiagnostic>();
        foreach (var path in Directory.EnumerateFiles(
            draftsDirectory,
            "*.nwdraft",
            SearchOption.TopDirectoryOnly).OrderBy(
                value => value,
                StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var document = await _reader.ReadAsync(
                    path,
                    cancellationToken);
                if (!string.Equals(
                        document.PluginBenchProjectId,
                        pluginBenchProjectId,
                        StringComparison.OrdinalIgnoreCase))
                {
                    diagnostics.Add(new PluginBenchDraftCatalogDiagnostic(
                        AuthoringDiagnosticSeverity.Warning,
                        "Draft belongs to another PluginBench project and "
                            + "was not added to Quest Explorer.",
                        path));
                    continue;
                }

                var duplicateId = entries.FirstOrDefault(entry =>
                    entry.Document.AuthoringQuestId
                        == document.AuthoringQuestId);
                if (duplicateId is not null)
                {
                    diagnostics.Add(new PluginBenchDraftCatalogDiagnostic(
                        AuthoringDiagnosticSeverity.Error,
                        $"Draft duplicates authoring quest ID "
                            + $"'{document.AuthoringQuestId}' from "
                            + $"'{duplicateId.DraftPath}' and was skipped.",
                        path));
                    continue;
                }

                if (document.AuthoringKey is { } authoringKey)
                {
                    var duplicateKey = entries.FirstOrDefault(entry =>
                        entry.Document.AuthoringKey is { } existingKey
                        && AuthoringProjectCatalog.AuthoringKeyComparer.Equals(
                            existingKey,
                            authoringKey));
                    if (duplicateKey is not null)
                    {
                        diagnostics.Add(new PluginBenchDraftCatalogDiagnostic(
                            AuthoringDiagnosticSeverity.Error,
                            $"Draft duplicates AuthoringKey '{authoringKey}' "
                                + $"from '{duplicateKey.DraftPath}' and was "
                                + "skipped.",
                            path));
                        continue;
                    }
                }

                entries.Add(new PluginBenchDraftCatalogEntry(
                    Path.GetFullPath(path),
                    document));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (NarrativeAuthoringDraftException exception)
            {
                diagnostics.Add(new PluginBenchDraftCatalogDiagnostic(
                    AuthoringDiagnosticSeverity.Warning,
                    exception.Message,
                    path));
            }
        }

        return new PluginBenchDraftCatalogResult(
            Array.AsReadOnly(entries
                .OrderBy(
                    value => value.Document.AuthoringQuestId.Value,
                    StringComparer.Ordinal)
                .ToArray()),
            Array.AsReadOnly(diagnostics.ToArray()));
    }
}
