using System.Configuration;
using System.Data;
using System.Windows;
using NarrativeWorkbench.WpfCommon;
using Nodify;

namespace NarrativeWorkbench.App.Wpf;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    public App()
    {
        WindowBoundsSafety.EnableForApplication();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        NodifyEditor.OptimizeRenderingMinimumContainers =
            NarrativeGraphViewData.DenseGraphNodeThreshold;
        base.OnStartup(e);
    }
}

