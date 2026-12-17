using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public partial class ScriptSourceWindow : Window, INotifyPropertyChanged
{
    private string _sourceText;
    private readonly Func<CancellationToken, Task<SkyrimPapyrusSourceAnalysis>>?
        _analysisFactory;
    private readonly CancellationTokenSource _analysisCancellation = new();
    private SkyrimPapyrusSourceAnalysis? _analysis;
    private bool _isAnalysisLoading;
    private string _analysisStatus = "Source analysis is not available.";

    public ScriptSourceWindow(
        string scriptName,
        string sourcePath,
        string sourceText,
        bool canEdit,
        int? targetLine = null,
        string? statusText = null,
        Func<CancellationToken, Task<SkyrimPapyrusSourceAnalysis>>?
            analysisFactory = null)
    {
        InitializeComponent();
        ScriptName = scriptName;
        SourcePath = sourcePath;
        _sourceText = sourceText;
        CanSave = canEdit;
        IsReadOnly = !canEdit;
        StatusText = statusText
            ?? (canEdit
                ? "PluginBench draft edit"
                : "Read-only source view");
        _analysisFactory = analysisFactory;
        DataContext = this;
        Loaded += async (_, _) =>
        {
            NavigateToLine(targetLine);
            await LoadAnalysisAsync();
        };
        Closed += (_, _) => _analysisCancellation.Cancel();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string ScriptName { get; }

    public string SourcePath { get; }

    public bool CanSave { get; }

    public bool IsReadOnly { get; }

    public string StatusText { get; }

    public string LineNumberText => CreateLineNumberText(SourceText);

    public SkyrimPapyrusSourceAnalysis? Analysis
    {
        get => _analysis;
        private set
        {
            _analysis = value;
            OnPropertyChanged();
        }
    }

    public bool IsAnalysisLoading
    {
        get => _isAnalysisLoading;
        private set
        {
            _isAnalysisLoading = value;
            OnPropertyChanged();
        }
    }

    public string AnalysisStatus
    {
        get => _analysisStatus;
        private set
        {
            _analysisStatus = value;
            OnPropertyChanged();
        }
    }

    public bool SaveRequested { get; private set; }

    public string SourceText
    {
        get => _sourceText;
        set
        {
            if (_sourceText == value)
            {
                return;
            }

            _sourceText = value;
            OnPropertyChanged(nameof(SourceText));
            OnPropertyChanged(nameof(LineNumberText));
        }
    }

    private void SaveDraft_Click(object sender, RoutedEventArgs e)
    {
        SaveRequested = true;
        DialogResult = true;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void NavigateToLine(int? targetLine)
    {
        if (targetLine is null || targetLine < 1)
        {
            return;
        }

        var lineIndex = Math.Min(
            targetLine.Value - 1,
            Math.Max(0, SourceTextBox.LineCount - 1));
        var characterIndex = SourceTextBox.GetCharacterIndexFromLineIndex(
            lineIndex);
        if (characterIndex < 0)
        {
            return;
        }

        SourceTextBox.Focus();
        SourceTextBox.Select(characterIndex, 0);
        SourceTextBox.ScrollToLine(lineIndex);
    }

    private async Task LoadAnalysisAsync()
    {
        if (_analysisFactory is null)
        {
            return;
        }

        IsAnalysisLoading = true;
        AnalysisStatus = "Analyzing syntax and catalog references...";
        try
        {
            Analysis = await _analysisFactory(_analysisCancellation.Token);
            AnalysisStatus = Analysis.StatusSummary;
            if (Analysis.FragmentMatch is { IsMatched: true } fragment)
            {
                NavigateToOffset(fragment.SourceOffset ?? 0, fragment.SourceLength ?? 0);
            }
        }
        catch (OperationCanceledException) when (_analysisCancellation.IsCancellationRequested)
        {
            AnalysisStatus = "Source analysis cancelled.";
        }
        catch (Exception exception)
        {
            AnalysisStatus = "Source analysis failed: " + exception.Message;
        }
        finally
        {
            IsAnalysisLoading = false;
        }
    }

    private void DeclarationList_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (DeclarationList.SelectedItem is SkyrimPapyrusDeclarationEvidence item)
        {
            NavigateToOffset(item.SourceOffset, item.SourceLength);
        }
    }

    private void CallList_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (CallList.SelectedItem is SkyrimPapyrusCallEvidence item)
        {
            NavigateToOffset(item.SourceOffset, item.SourceLength);
        }
    }

    private void SourceTextBox_ScrollChanged(
        object sender,
        ScrollChangedEventArgs e)
    {
        LineNumberScrollViewer.ScrollToVerticalOffset(e.VerticalOffset);
    }

    private void AnalysisScrollViewer_PreviewMouseWheel(
        object sender,
        MouseWheelEventArgs e)
    {
        const double wheelStep = 48;
        AnalysisScrollViewer.ScrollToVerticalOffset(
            AnalysisScrollViewer.VerticalOffset
            - Math.Sign(e.Delta) * wheelStep);
        e.Handled = true;
    }

    private void NavigateToOffset(int offset, int length)
    {
        var safeOffset = Math.Clamp(offset, 0, SourceTextBox.Text.Length);
        var safeLength = Math.Clamp(
            length,
            0,
            SourceTextBox.Text.Length - safeOffset);
        SourceTextBox.Focus();
        SourceTextBox.Select(safeOffset, safeLength);
        var line = SourceTextBox.GetLineIndexFromCharacterIndex(safeOffset);
        if (line >= 0)
        {
            SourceTextBox.ScrollToLine(line);
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private static string CreateLineNumberText(string sourceText)
    {
        var lineCount = 1;
        for (var index = 0; index < sourceText.Length; index++)
        {
            if (sourceText[index] == '\n'
                || sourceText[index] == '\r'
                && (index + 1 >= sourceText.Length
                    || sourceText[index + 1] != '\n'))
            {
                lineCount++;
            }
        }
        return string.Join('\n', Enumerable.Range(1, lineCount));
    }
}
