using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Avalonia;

public sealed partial class ActorSearchViewModel : ObservableObject
{
    private readonly SkyrimActorSearchIndex _index;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _uniqueOnly;

    [ObservableProperty]
    private bool _hasPlacement;

    [ObservableProperty]
    private SkyrimActorSearchRecord? _selectedActor;

    public ActorSearchViewModel(SkyrimActorSearchLoadResult result)
    {
        _index = result.Index;
        Status = $"{result.Index.Records.Count:N0} actors from "
            + $"{result.LoadedPlugins.Count:N0} plugin caches in "
            + $"{result.LoadTime.TotalSeconds:F2} seconds.";
        Diagnostics = string.Join(Environment.NewLine,
            result.Diagnostics.Select(value => $"{value.Severity}: {value.Message}"));
        ApplyFilter();
    }

    public ObservableCollection<SkyrimActorSearchRecord> Actors { get; } = [];

    public string Status { get; }

    public string Diagnostics { get; }

    public bool HasDiagnostics => !string.IsNullOrWhiteSpace(Diagnostics);

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnUniqueOnlyChanged(bool value) => ApplyFilter();

    partial void OnHasPlacementChanged(bool value) => ApplyFilter();

    private void ApplyFilter()
    {
        var matches = _index.Search(new SkyrimActorSearchQuery(
            SearchText: SearchText,
            UniqueOnly: UniqueOnly,
            HasPlacedReference: HasPlacement ? true : null));
        Actors.Clear();
        foreach (var actor in matches)
        {
            Actors.Add(actor);
        }

        if (SelectedActor is null || !Actors.Contains(SelectedActor))
        {
            SelectedActor = Actors.FirstOrDefault();
        }
    }
}
