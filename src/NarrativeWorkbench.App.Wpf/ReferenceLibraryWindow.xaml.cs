using System.Diagnostics;
using System.IO;
using System.Windows;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.App.Wpf;

public partial class ReferenceLibraryWindow : Window
{
    private readonly IReferenceLibrary _library;
    private readonly Func<string?> _dataDirectoryProvider;
    private readonly ReferenceContextService _contextService;
    private readonly ReferenceBuilderLauncher _builderLauncher;
    private PluginReferenceContext _context;

    public PluginReferenceContext Context => _context;

    public ReferenceLibraryWindow(
        IReferenceLibrary library,
        Func<string?> dataDirectoryProvider,
        PluginReferenceContext context,
        ReferenceBuilderLauncher builderLauncher)
    {
        InitializeComponent();
        _library = library;
        _dataDirectoryProvider = dataDirectoryProvider;
        _contextService = new ReferenceContextService(library);
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _builderLauncher = builderLauncher
            ?? throw new ArgumentNullException(nameof(builderLauncher));
        LibraryPathText.Text = library.LibraryPath;
        ShowResult();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        IsEnabled = false;
        try
        {
            var profile = SkyrimReferenceProfile.Create(
                _dataDirectoryProvider(),
                _library.LibraryPath);
            _context = await _contextService.EvaluateAsync(
                profile,
                _context.SourcePluginName,
                _context.DeclaredMasters,
                includeSelectedPlugin: _context.SourcePluginName is not null);
            ShowResult();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                exception.Message,
                "Reference Library",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private async void BuildSelected_Click(object sender, RoutedEventArgs e)
    {
        if (EntriesGrid.SelectedItem is not ReferenceRequirement requirement)
        {
            MessageBox.Show(
                this,
                "Select a reference requirement first.",
                "NWREF Builder",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }
        if (string.IsNullOrWhiteSpace(requirement.SourcePath)
            || !File.Exists(requirement.SourcePath))
        {
            MessageBox.Show(
                this,
                $"The source plugin is unavailable at '{requirement.SourcePath ?? "(not configured)"}'.",
                "NWREF Builder",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var operation = _builderLauncher.LaunchTracked(
            requirement.SourcePath,
            requirement.ExpectedCachePath);
        if (!operation.Result.WasStarted)
        {
            MessageBox.Show(
                this,
                operation.Result.Message,
                "NWREF Builder",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        IsEnabled = false;
        try
        {
            await operation.Completion;
            var profile = SkyrimReferenceProfile.Create(
                _dataDirectoryProvider(),
                _library.LibraryPath);
            _context = await _contextService.EvaluateAsync(
                profile,
                _context.SourcePluginName,
                _context.DeclaredMasters,
                includeSelectedPlugin: _context.SourcePluginName is not null);
            ShowResult();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                "NWREF Builder closed, but the reference library could not "
                    + "be refreshed: " + exception.Message,
                "Reference Library",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_library.LibraryPath);
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{_library.LibraryPath}\"",
            UseShellExecute = true,
        });
    }

    private void ShowResult()
    {
        EntriesGrid.ItemsSource = _context.Requirements;
        DiagnosticsList.ItemsSource = _context.Diagnostics;
        SummaryText.Text = $"{_context.State}; "
            + $"{_context.Requirements.Count} scoped requirement(s), "
            + $"{_context.UsableIdentityCount:N0} usable identities, "
            + $"{_context.LoadTime.TotalSeconds:F2} seconds.";
    }
}
