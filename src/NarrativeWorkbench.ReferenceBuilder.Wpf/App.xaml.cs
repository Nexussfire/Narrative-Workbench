using System.Configuration;
using System.Data;
using System.Windows;
using NarrativeWorkbench.WpfCommon;

namespace NarrativeWorkbench.ReferenceBuilder.Wpf;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    public App()
    {
        WindowBoundsSafety.EnableForApplication();
    }

    private void Application_Startup(
        object sender,
        StartupEventArgs e)
    {
        string? source = null;
        string? output = null;
        for (var index = 0; index < e.Args.Length; index++)
        {
            if (e.Args[index].Equals("--source", StringComparison.OrdinalIgnoreCase)
                && index + 1 < e.Args.Length)
            {
                source = e.Args[++index];
            }
            else if (e.Args[index].Equals("--output", StringComparison.OrdinalIgnoreCase)
                && index + 1 < e.Args.Length)
            {
                output = e.Args[++index];
            }
        }

        MainWindow = new MainWindow(source, output);
        MainWindow.Show();
    }
}

