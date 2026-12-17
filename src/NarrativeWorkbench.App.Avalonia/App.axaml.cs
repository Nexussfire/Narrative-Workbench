using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.App.Avalonia;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = CreateShell(),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static WorkbenchShellViewModel CreateShell()
    {
        var overridePath = Environment.GetEnvironmentVariable(
            "NARRATIVE_WORKBENCH_REFLIB");
        var library = new ReferenceLibrary(
            new ReferenceLibraryPathResolver(
                AvaloniaReferenceLibraryPath.Resolve(overridePath)));
        return new WorkbenchShellViewModel(
            library,
            new MutagenSkyrimPluginMetadataReader(),
            resolver => new MutagenSkyrimQuestReader(resolver));
    }
}
