using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.App.Wpf;

public partial class PapyrusLibraryWindow : Window
{
    private readonly PapyrusKnowledgeRuntimeService _service;
    private readonly Task<PapyrusKnowledgeRuntimeLoadResult>? _startedLoad;
    private readonly DispatcherTimer _searchTimer;
    private CancellationTokenSource? _searchCancellation;
    private IPapyrusKnowledgeRuntime? _runtime;
    private string? _sourceUrl;

    public PapyrusLibraryWindow(
        PapyrusKnowledgeRuntimeService service,
        Task<PapyrusKnowledgeRuntimeLoadResult>? startedLoad = null)
    {
        InitializeComponent();
        _service = service;
        _startedLoad = startedLoad;
        _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(225) };
        _searchTimer.Tick += SearchTimer_Tick;
        PopulateFilters();
        Loaded += Window_Loaded;
    }

    private void PopulateFilters()
    {
        KindComboBox.ItemsSource = new[]
        {
            new FilterOption<PapyrusKnowledgeSymbolKind?>("Functions", PapyrusKnowledgeSymbolKind.Function),
            new FilterOption<PapyrusKnowledgeSymbolKind?>("All symbols", null),
            new FilterOption<PapyrusKnowledgeSymbolKind?>("Events", PapyrusKnowledgeSymbolKind.Event),
            new FilterOption<PapyrusKnowledgeSymbolKind?>("Properties", PapyrusKnowledgeSymbolKind.Property),
        };
        ImplementationComboBox.ItemsSource = new[]
        {
            new FilterOption<PapyrusKnowledgeImplementationFilter>("All implementations", PapyrusKnowledgeImplementationFilter.All),
            new FilterOption<PapyrusKnowledgeImplementationFilter>("Native", PapyrusKnowledgeImplementationFilter.Native),
            new FilterOption<PapyrusKnowledgeImplementationFilter>("PSC-defined", PapyrusKnowledgeImplementationFilter.PscDefined),
        };
        RuntimeComboBox.ItemsSource = AllOptions("All runtime sources", Enum.GetValues<PapyrusRuntimeSourceKind>());
        OriginComboBox.ItemsSource = AllOptions("All origins", Enum.GetValues<PapyrusKnowledgeOrigin>());
        EvidenceComboBox.ItemsSource = AllOptions("All declaration evidence", Enum.GetValues<PapyrusKnowledgeEvidenceState>());
        CompletenessComboBox.ItemsSource = AllOptions("All definition states",
            Enum.GetValues<PapyrusKnowledgeDefinitionCompleteness>());
        KindComboBox.SelectedIndex = ImplementationComboBox.SelectedIndex = 0;
        RuntimeComboBox.SelectedIndex = OriginComboBox.SelectedIndex =
            EvidenceComboBox.SelectedIndex = CompletenessComboBox.SelectedIndex = 0;
    }

    private static IReadOnlyList<FilterOption<T?>> AllOptions<T>(string allLabel, IEnumerable<T> values)
        where T : struct, Enum => new[] { new FilterOption<T?>(allLabel, null) }
            .Concat(values.Select(value => new FilterOption<T?>(
                PapyrusLibraryDisplayText.Label(value), value))).ToArray();

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var result = await (_startedLoad ?? _service.LoadAsync());
        if (!result.IsReady)
        {
            StatusTextBlock.Text = result.Diagnostics.FirstOrDefault()?.Message
                ?? "The Papyrus Knowledge Library could not be loaded.";
            return;
        }
        _runtime = result.Runtime;
        StatusTextBlock.Text = $"Loaded {_runtime!.Entries.Count:N0} symbols in {result.Duration.TotalMilliseconds:N0} ms | {result.LibraryPath}";
        await SearchAsync();
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || _runtime is null) return;
        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private async void SearchTimer_Tick(object? sender, EventArgs e)
    {
        _searchTimer.Stop();
        await SearchAsync();
    }

    private async Task SearchAsync()
    {
        if (_runtime is null) return;
        _searchCancellation?.Cancel();
        _searchCancellation?.Dispose();
        _searchCancellation = new CancellationTokenSource();
        var query = new PapyrusKnowledgeSearchQuery(
            SearchTextBox.Text,
            ((FilterOption<PapyrusKnowledgeSymbolKind?>)KindComboBox.SelectedItem).Value,
            ((FilterOption<PapyrusKnowledgeImplementationFilter>)ImplementationComboBox.SelectedItem).Value,
            ((FilterOption<PapyrusRuntimeSourceKind?>)RuntimeComboBox.SelectedItem).Value,
            ((FilterOption<PapyrusKnowledgeOrigin?>)OriginComboBox.SelectedItem).Value,
            ((FilterOption<PapyrusKnowledgeEvidenceState?>)EvidenceComboBox.SelectedItem).Value,
            DocumentedOnlyCheckBox.IsChecked == true,
            ((FilterOption<PapyrusKnowledgeDefinitionCompleteness?>)
                CompletenessComboBox.SelectedItem).Value);
        try
        {
            var result = await _runtime.SearchAsync(query, _searchCancellation.Token);
            IReadOnlyList<PapyrusKnowledgeRuntimeEntry> visible =
                HideFragmentsCheckBox.IsChecked == true
                ? result.Entries.Where(value =>
                    !PapyrusLibraryDisplayText.IsGeneratedFragmentOwner(value.Owner)).ToArray()
                : result.Entries;
            ResultsDataGrid.ItemsSource = visible;
            var fragmentStatus = HideFragmentsCheckBox.IsChecked == true
                ? $" | {result.TotalMatches - visible.Count:N0} fragment members hidden"
                : string.Empty;
            StatusTextBlock.Text = $"{visible.Count:N0} shown of {result.TotalMatches:N0} matches"
                + fragmentStatus
                + $" | {result.Duration.TotalMilliseconds:N0} ms | {_service.LibraryPath}";
        }
        catch (OperationCanceledException) { }
    }

    private void ResultsDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ResultsDataGrid.SelectedItem is not PapyrusKnowledgeRuntimeEntry entry)
        {
            ClearDetails();
            return;
        }
        SelectedTitleTextBlock.Text = $"{entry.QualifiedName} | "
            + PapyrusLibraryDisplayText.Label(entry.SymbolKind);
        DeclarationTextBlock.Text = BuildDeclaration(entry);
        DocumentationTextBlock.Text = BuildDocumentation(entry);
        EvidenceTextBlock.Text = BuildEvidence(entry);
        RelationshipsTextBlock.Text = entry.Relationships.Count == 0
            ? "No documented relationships."
            : string.Join(Environment.NewLine, entry.Relationships.Select(value =>
                $"{PapyrusLibraryDisplayText.Label(value.Kind)}: {value.TargetIdentity} "
                + $"[{PapyrusLibraryDisplayText.Label(value.Evidence)}]"));
        var extender = entry.RuntimeSource.Kind is PapyrusRuntimeSourceKind.SkyrimScriptExtender
            or PapyrusRuntimeSourceKind.OtherScriptExtender;
        ExtenderBadge.Visibility = extender ? Visibility.Visible : Visibility.Collapsed;
        ExtenderBadgeText.Text = extender
            ? entry.RuntimeSource.DisplayLabel + (entry.RuntimeSource.VersionRequirement is null
                ? " | version requirement not documented" : $" | {entry.RuntimeSource.VersionRequirement}")
            : string.Empty;
        _sourceUrl = entry.Provenance.Select(value => value.SourceUrl)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        OpenSourceButton.IsEnabled = CopySourceButton.IsEnabled = _sourceUrl is not null;
    }

    private static string BuildDeclaration(PapyrusKnowledgeRuntimeEntry entry)
    {
        var flags = new[] { entry.Declaration.IsNative ? "Native" : "PSC-defined", entry.Declaration.IsGlobal ? "Global" : null }
            .Where(value => value is not null);
        return $"Signature: {entry.Declaration.Signature}\nReturn type: {entry.Declaration.ReturnType ?? "None"}\nImplementation: {string.Join(", ", flags)}\nOrigin: {PapyrusLibraryDisplayText.Label(entry.Origin)}\nDeclaration evidence: {PapyrusLibraryDisplayText.Label(entry.Declaration.Evidence)}\nRuntime source: {entry.RuntimeSource.DisplayLabel}";
    }

    private static string BuildDocumentation(PapyrusKnowledgeRuntimeEntry entry)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Primary definition");
        builder.AppendLine(entry.DefinitionSummary ?? (entry.DefinitionCompleteness ==
            PapyrusKnowledgeDefinitionCompleteness.ExcludedFragment
                ? "Generated fragment member; definition synthesis is intentionally excluded."
                : "No synthesized definition is available."));
        builder.AppendLine();
        builder.AppendLine("Completeness: "
            + PapyrusLibraryDisplayText.Label(entry.DefinitionCompleteness));
        if (entry.DefinitionEvidence is { } definitionEvidence)
            builder.AppendLine("Definition evidence: "
                + PapyrusLibraryDisplayText.Label(definitionEvidence));
        if (!string.IsNullOrWhiteSpace(entry.DefinitionBasis))
            builder.AppendLine("Basis: " + entry.DefinitionBasis);
        if (!string.IsNullOrWhiteSpace(entry.SourceBehaviorSummary))
            builder.AppendLine("\nSource behavior evidence\n" + entry.SourceBehaviorSummary);
        if (!string.IsNullOrWhiteSpace(entry.ObservedUsageSummary))
            builder.AppendLine("\nObserved usage\n" + entry.ObservedUsageSummary);

        var documentation = entry.Documentation.Where(fact => fact.Field is not
            ("definitionSummary" or "definitionCompleteness" or "definitionBasis"
             or "sourceBehaviorSummary" or "observedUsageSummary")).ToArray();
        if (documentation.Length == 0 && entry.ParameterSemantics.Count == 0)
            builder.AppendLine("\nDocumentation\nNo independent semantic documentation is available; the exact declaration remains available on the Declaration tab.");
        else
            builder.AppendLine("\nDocumentation");
        foreach (var fact in documentation)
            builder.AppendLine($"{PapyrusLibraryDisplayText.Label(fact.Field)} "
                + $"[{PapyrusLibraryDisplayText.Label(fact.Evidence)}]\n"
                + $"{string.Join(Environment.NewLine, fact.Values)}\n");
        foreach (var parameter in entry.ParameterSemantics)
        {
            var values = new[] { parameter.Meaning, parameter.ValueDomain, parameter.Constraints, parameter.Units, parameter.Polymorphism, parameter.Caveats }
                .SelectMany(value => value.Values).ToArray();
            if (values.Length > 0) builder.AppendLine($"Parameter {parameter.ParameterName}: {string.Join("; ", values)}");
        }
        return builder.ToString().Trim();
    }

    private static string BuildEvidence(PapyrusKnowledgeRuntimeEntry entry)
    {
        var lines = entry.Provenance.Select(value =>
            $"{PapyrusLibraryDisplayText.Label(value.SourceClass)}: {value.PageTitle ?? value.Locator}\n{value.SourceUrl ?? value.Locator}\nLicense: {value.License ?? "Not specified"}").ToList();
        lines.AddRange(entry.UnresolvedFields.Select(value =>
            $"Unresolved {PapyrusLibraryDisplayText.Label(value.Field)}: {value.Reason}"));
        if (entry.RuntimeSource.Evidence.Count > 0)
            lines.Add("Runtime classification evidence: " + string.Join("; ", entry.RuntimeSource.Evidence));
        return lines.Count == 0 ? "No additional provenance details." : string.Join("\n\n", lines);
    }

    private void ClearDetails()
    {
        SelectedTitleTextBlock.Text = "No symbol selected";
        DeclarationTextBlock.Text = DocumentationTextBlock.Text = EvidenceTextBlock.Text = RelationshipsTextBlock.Text = string.Empty;
        ExtenderBadge.Visibility = Visibility.Collapsed;
        _sourceUrl = null;
        OpenSourceButton.IsEnabled = CopySourceButton.IsEnabled = false;
    }

    private void OpenSource_Click(object sender, RoutedEventArgs e)
    {
        if (_sourceUrl is not null) Process.Start(new ProcessStartInfo(_sourceUrl) { UseShellExecute = true });
    }

    private void CopySource_Click(object sender, RoutedEventArgs e)
    {
        if (_sourceUrl is not null) Clipboard.SetText(_sourceUrl);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_Closed(object? sender, EventArgs e)
    {
        _searchTimer.Stop();
        _searchCancellation?.Cancel();
        _searchCancellation?.Dispose();
    }

    private sealed record FilterOption<T>(string Label, T Value)
    {
        public override string ToString() => Label;
    }
}
