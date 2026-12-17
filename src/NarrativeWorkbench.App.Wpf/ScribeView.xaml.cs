using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using ICSharpCode.AvalonEdit.Rendering;
using NarrativeWorkbench.Bethesda.Papyrus;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.PluginBench;

namespace NarrativeWorkbench.App.Wpf;

public partial class ScribeView : UserControl
{
    private CompletionWindow? _completionWindow;
    private ScribeDiagnosticRenderer? _diagnosticRenderer;
    private int[]? _snippetTabStops;
    private int _snippetTabStopIndex;
    private bool _synchronizingEditor;
    private bool _initializingTypography = true;
    private readonly ScribePresentationSettingsStore _presentationStore = new();
    private CancellationTokenSource? _presentationSaveCancellation;
    private CancellationTokenSource? _completionCancellation;

    public ScribeView()
    {
        InitializeComponent();
        SourceEditor.SyntaxHighlighting = LoadHighlighting();
        SourceEditor.TextArea.TextEntered += SourceEditor_TextEntered;
        SourceEditor.TextArea.TextEntering += SourceEditor_TextEntering;
        SourceEditor.TextArea.Caret.PositionChanged += Caret_PositionChanged;
        SourceEditor.TextArea.TextView.MouseHover += TextView_MouseHover;
        DataContextChanged += (_, _) => SynchronizeEditor();
        var preferences = _presentationStore.Load();
        var fontFamilies = Fonts.SystemFontFamilies
            .OrderBy(value => value.Source, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        EditorFontFamilyComboBox.ItemsSource = fontFamilies;
        EditorFontFamilyComboBox.SelectedItem = fontFamilies
            .FirstOrDefault(value => value.Source.Equals(
                preferences.FontFamily, StringComparison.OrdinalIgnoreCase))
            ?? fontFamilies.FirstOrDefault(value => value.Source.Equals(
                "Consolas", StringComparison.OrdinalIgnoreCase))
            ?? fontFamilies.FirstOrDefault();
        var sizes = new double[]
            { 10, 11, 12, 13, 14, 16, 18, 20, 22, 24, 28, 32 }
            .Append(preferences.FontSize).Distinct().OrderBy(value => value)
            .ToArray();
        EditorFontSizeComboBox.ItemsSource = sizes;
        EditorFontSizeComboBox.SelectedItem = preferences.FontSize;
        EditorBoldCheckBox.IsChecked = preferences.IsBold;
        EditorItalicCheckBox.IsChecked = preferences.IsItalic;
        ApplyEditorTypography();
        _initializingTypography = false;
    }

    private ScribeWorkspaceViewData? ViewData =>
        DataContext as ScribeWorkspaceViewData;

    private static IHighlightingDefinition LoadHighlighting()
    {
        var resource = Application.GetResourceStream(new Uri(
            "/NarrativeWorkbench.App.Wpf;component/Papyrus.xshd",
            UriKind.RelativeOrAbsolute))
            ?? throw new InvalidOperationException(
                "The Papyrus syntax-highlighting resource is missing.");
        using var reader = XmlReader.Create(resource.Stream);
        return HighlightingLoader.Load(reader, HighlightingManager.Instance);
    }

    private async void NewScript_Click(object sender, RoutedEventArgs e)
    {
        if (ViewData is null) return;
        try
        {
            await ViewData.NewAsync(NewScriptNameTextBox.Text.Trim());
            SynchronizeEditor();
        }
        catch (Exception exception) when (exception is PluginBenchException
            or ArgumentException)
        {
            MessageBox.Show(Window.GetWindow(this), exception.Message,
                "Scribe", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (ViewData?.SelectedDocument is not { } document) return;
        try { await ViewData.SaveAsync(document); }
        catch (Exception exception) when (exception is PluginBenchException
            or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(Window.GetWindow(this), exception.Message,
                "Scribe Save", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void SaveAll_Click(object sender, RoutedEventArgs e)
    {
        if (ViewData is null) return;
        await ViewData.SaveAllAsync();
    }

    private async void RestoreRecovery_Click(object sender, RoutedEventArgs e)
    {
        if (ViewData?.SelectedDocument is { } document)
            await ViewData.RestoreRecoveryAsync(document);
        SynchronizeEditor();
    }

    private async void DiscardRecovery_Click(object sender, RoutedEventArgs e)
    {
        if (ViewData?.SelectedDocument is { } document)
            await ViewData.DiscardRecoveryAsync(document);
    }

    private async void Verify_Click(object sender, RoutedEventArgs e)
    {
        if (ViewData?.SelectedDocument is { } document)
            await ViewData.VerifyAsync(document);
    }

    private async void RefreshIntelligence_Click(
        object sender, RoutedEventArgs e)
    {
        if (ViewData is not null) await ViewData.RefreshIntelligenceAsync();
    }

    private async void ScriptListBox_MouseDoubleClick(
        object sender, MouseButtonEventArgs e)
    {
        if (ViewData is not null
            && ScriptListBox.SelectedItem is SkyrimScribeScript script)
        {
            await ViewData.OpenAsync(script);
            SynchronizeEditor();
        }
    }

    private async void DeleteScript_Click(object sender, RoutedEventArgs e)
    {
        if (ViewData is null
            || ScriptListBox.SelectedItem is not SkyrimScribeScript script)
            return;
        await ConfirmDeleteAsync(script);
        SynchronizeEditor();
    }

    private async void RenameScript_Click(object sender, RoutedEventArgs e)
    {
        if (ViewData is null
            || ScriptListBox.SelectedItem is not SkyrimScribeScript script)
            return;
        var name = PromptForScriptName(script.DisplayScriptName);
        if (name is null) return;
        try
        {
            await ViewData.RenameAsync(script, name);
            SynchronizeEditor();
        }
        catch (Exception exception) when (exception is PluginBenchException
            or IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(Window.GetWindow(this), exception.Message,
                "Rename Scribe Script", MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void VerifyScript_Click(object sender, RoutedEventArgs e)
    {
        if (ViewData is null
            || ScriptListBox.SelectedItem is not SkyrimScribeScript script)
            return;
        var document = await ViewData.OpenAsync(script);
        SynchronizeEditor();
        await ViewData.VerifyAsync(document);
    }

    private async void DeleteContextScript_Click(object sender, RoutedEventArgs e)
    {
        if (ScriptListBox.SelectedItem is SkyrimScribeScript script)
            await ConfirmDeleteAsync(script);
        SynchronizeEditor();
    }

    private void ScriptListBox_PreviewMouseRightButtonDown(
        object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(
                ScriptListBox, e.OriginalSource as DependencyObject)
            is ListBoxItem item)
            item.IsSelected = true;
    }

    private async Task ConfirmDeleteAsync(SkyrimScribeScript script)
    {
        if (ViewData is null) return;
        if (MessageBox.Show(Window.GetWindow(this),
                $"Delete Scribe scratch script '{script.ScriptName}.psc'?",
                "Delete Scribe Script", MessageBoxButton.YesNo,
                MessageBoxImage.Warning) == MessageBoxResult.Yes)
            await ViewData.DeleteAsync(script);
    }

    private string? PromptForScriptName(string currentName)
    {
        var input = new TextBox
        {
            Text = currentName,
            MinWidth = 280,
            Margin = new Thickness(0, 8, 0, 12),
        };
        var accept = new Button
        {
            Content = "Rename",
            IsDefault = true,
            MinWidth = 80,
            Margin = new Thickness(0, 0, 6, 0),
        };
        var cancel = new Button
        {
            Content = "Cancel",
            IsCancel = true,
            MinWidth = 80,
        };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        buttons.Children.Add(accept);
        buttons.Children.Add(cancel);
        var content = new StackPanel { Margin = new Thickness(14) };
        content.Children.Add(new TextBlock
        {
            Text = "New Papyrus script name",
            FontWeight = FontWeights.SemiBold,
        });
        content.Children.Add(input);
        content.Children.Add(buttons);
        var dialog = new Window
        {
            Owner = Window.GetWindow(this),
            Title = "Rename Scribe Script",
            Content = content,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = FindResource("Brush.PanelBackground") as Brush,
            Foreground = FindResource("Brush.PrimaryText") as Brush,
        };
        accept.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(input.Text)) dialog.DialogResult = true;
        };
        input.SelectAll();
        input.Focus();
        return dialog.ShowDialog() == true ? input.Text.Trim() : null;
    }

    private void EditorFontFamily_SelectionChanged(
        object sender, SelectionChangedEventArgs e)
    {
        ApplyEditorTypography();
        ScheduleTypographySave();
    }

    private void EditorFontSize_SelectionChanged(
        object sender, SelectionChangedEventArgs e)
    {
        ApplyEditorTypography();
        ScheduleTypographySave();
    }

    private void EditorFontStyle_Changed(object sender, RoutedEventArgs e)
    {
        ApplyEditorTypography();
        ScheduleTypographySave();
    }

    private void ApplyEditorTypography()
    {
        if (EditorFontFamilyComboBox.SelectedItem is FontFamily family)
            SourceEditor.FontFamily = family;
        if (EditorFontSizeComboBox.SelectedItem is double size)
            SourceEditor.FontSize = size;
        SourceEditor.FontWeight = EditorBoldCheckBox.IsChecked == true
            ? FontWeights.Bold : FontWeights.Normal;
        SourceEditor.FontStyle = EditorItalicCheckBox.IsChecked == true
            ? FontStyles.Italic : FontStyles.Normal;
    }

    private void ScheduleTypographySave()
    {
        if (_initializingTypography
            || EditorFontFamilyComboBox.SelectedItem is not FontFamily family
            || EditorFontSizeComboBox.SelectedItem is not double size)
            return;
        _presentationSaveCancellation?.Cancel();
        _presentationSaveCancellation?.Dispose();
        var cancellation = new CancellationTokenSource();
        _presentationSaveCancellation = cancellation;
        _ = SaveAsync();
        async Task SaveAsync()
        {
            try
            {
                await _presentationStore.SaveAsync(
                    new ScribePresentationSettings(
                        family.Source, size,
                        EditorBoldCheckBox.IsChecked == true,
                        EditorItalicCheckBox.IsChecked == true),
                    cancellation.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException or InvalidOperationException)
            {
                ViewData?.ReportPresentationStatus(
                    "Scribe font preference could not be saved: "
                    + exception.Message);
            }
        }
    }

    private void DocumentTabControl_SelectionChanged(
        object sender, SelectionChangedEventArgs e) => SynchronizeEditor();

    private void SynchronizeEditor()
    {
        _synchronizingEditor = true;
        try
        {
            SourceEditor.IsReadOnly = ViewData?.CanAuthor != true;
            SourceEditor.Text = ViewData?.SelectedDocument?.Text ?? string.Empty;
            RefreshDiagnostics();
        }
        finally { _synchronizingEditor = false; }
    }

    private void SourceEditor_TextChanged(object? sender, EventArgs e)
    {
        if (_synchronizingEditor
            || ViewData?.SelectedDocument is not { } document) return;
        ViewData.UpdateText(document, SourceEditor.Text);
        _completionWindow?.Close();
        _ = RefreshAfterAnalysisAsync(document);
    }

    private async Task RefreshAfterAnalysisAsync(ScribeDocumentViewData document)
    {
        await Task.Delay(300);
        if (ReferenceEquals(ViewData?.SelectedDocument, document))
            RefreshDiagnostics();
    }

    private void RefreshDiagnostics()
    {
        if (_diagnosticRenderer is not null)
            SourceEditor.TextArea.TextView.BackgroundRenderers.Remove(
                _diagnosticRenderer);
        _diagnosticRenderer = new ScribeDiagnosticRenderer(
            ViewData?.SelectedDocument?.Diagnostics ?? []);
        SourceEditor.TextArea.TextView.BackgroundRenderers.Add(
            _diagnosticRenderer);
        SourceEditor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
    }

    private async void SourceEditor_PreviewKeyDown(
        object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            e.Handled = TryApplySelectedDiagnosticFix();
            return;
        }
        if (e.Key == Key.Tab && _snippetTabStops is not null)
        {
            e.Handled = true;
            _snippetTabStopIndex++;
            if (_snippetTabStopIndex < _snippetTabStops.Length)
                SourceEditor.CaretOffset = Math.Min(
                    _snippetTabStops[_snippetTabStopIndex],
                    SourceEditor.Document.TextLength);
            else
                _snippetTabStops = null;
            return;
        }
        if (e.Key == Key.S && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                SaveAll_Click(sender, e);
            else
                Save_Click(sender, e);
            return;
        }
        if (e.Key == Key.F6)
        {
            e.Handled = true;
            Verify_Click(sender, e);
            return;
        }
        if (e.Key == Key.Space && Keyboard.Modifiers.HasFlag(
                ModifierKeys.Control))
        {
            e.Handled = true;
            await ShowCompletionAsync(isExplicit: true);
        }
    }

    private async void SourceEditor_TextEntered(object? sender, TextCompositionEventArgs e)
    {
        if (e.Text == ".") await ShowCompletionAsync();
        else if (e.Text.Length == 1 && IsIdentifier(e.Text[0])
                 && IdentifierLengthBeforeCaret() >= 2)
            ScheduleAutomaticCompletion();
        if (e.Text is "(" or "," && ViewData?.SelectedDocument is { } document)
            await ViewData.UpdateSignatureHelpAsync(document,
                SourceEditor.CaretOffset);
    }

    private void SourceEditor_TextEntering(object? sender, TextCompositionEventArgs e)
    {
        if (_completionWindow is not null
            && e.Text.Length > 0
            && !char.IsLetterOrDigit(e.Text[0])
            && e.Text[0] != '_')
            _completionWindow.CompletionList.RequestInsertion(e);
    }

    private async Task ShowCompletionAsync(bool isExplicit = false)
    {
        if (ViewData?.SelectedDocument is not { } document) return;
        var result = await ViewData.CompleteAsync(
            document, SourceEditor.CaretOffset, isExplicit);
        if (document.Version != result.Version
            || ViewData.IntelligenceGeneration != result.WorkspaceGeneration
            || result.Items.Count == 0) return;
        _completionWindow?.Close();
        _completionWindow = new CompletionWindow(SourceEditor.TextArea)
        {
            StartOffset = result.ReplacementOffset,
            EndOffset = result.ReplacementOffset + result.ReplacementLength,
        };
        ApplyCompletionTheme(_completionWindow);
        foreach (var item in result.Items)
            _completionWindow.CompletionList.CompletionData.Add(
                new ScribeCompletionData(item));
        _completionWindow.Closed += (_, _) => _completionWindow = null;
        _completionWindow.Show();
    }

    private void ApplyCompletionTheme(CompletionWindow window)
    {
        var panel = (Brush)FindResource("Brush.PanelBackground");
        var elevated = (Brush)FindResource("Brush.ElevatedBackground");
        var foreground = (Brush)FindResource("Brush.PrimaryText");
        var border = (Brush)FindResource("Brush.Border");
        var selection = (Brush)FindResource("Brush.Selection");

        window.Background = panel;
        window.Foreground = foreground;
        window.BorderBrush = border;
        window.BorderThickness = new Thickness(1);

        window.CompletionList.ApplyTemplate();
        var listBox = window.CompletionList.ListBox;
        listBox.Background = panel;
        listBox.Foreground = foreground;
        listBox.BorderBrush = border;
        listBox.BorderThickness = new Thickness(0);

        var itemStyle = new Style(typeof(ListBoxItem));
        itemStyle.Setters.Add(new Setter(Control.BackgroundProperty,
            Brushes.Transparent));
        itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, foreground));
        itemStyle.Setters.Add(new Setter(Control.PaddingProperty,
            new Thickness(6, 4, 8, 4)));
        itemStyle.Triggers.Add(new Trigger
        {
            Property = ListBoxItem.IsMouseOverProperty,
            Value = true,
            Setters = { new Setter(Control.BackgroundProperty, elevated) },
        });
        itemStyle.Triggers.Add(new Trigger
        {
            Property = ListBoxItem.IsSelectedProperty,
            Value = true,
            Setters =
            {
                new Setter(Control.BackgroundProperty, selection),
                new Setter(Control.ForegroundProperty, foreground),
            },
        });
        listBox.ItemContainerStyle = itemStyle;
    }

    private void ScheduleAutomaticCompletion()
    {
        _completionCancellation?.Cancel();
        _completionCancellation?.Dispose();
        var cancellation = new CancellationTokenSource();
        _completionCancellation = cancellation;
        _ = RunAsync();
        async Task RunAsync()
        {
            try
            {
                await Task.Delay(120, cancellation.Token);
                await ShowCompletionAsync();
            }
            catch (OperationCanceledException) { }
        }
    }

    private int IdentifierLengthBeforeCaret()
    {
        var offset = Math.Clamp(SourceEditor.CaretOffset, 0,
            SourceEditor.Document.TextLength);
        var start = offset;
        while (start > 0 && IsIdentifier(SourceEditor.Document.GetCharAt(start - 1)))
            start--;
        return offset - start;
    }

    private static bool IsIdentifier(char value) =>
        char.IsLetterOrDigit(value) || value == '_';

    private async void Caret_PositionChanged(object? sender, EventArgs e)
    {
        if (ViewData?.SelectedDocument is { } document)
            await ViewData.UpdateSignatureHelpAsync(
                document, SourceEditor.CaretOffset);
    }

    private async void TextView_MouseHover(object? sender, MouseEventArgs e)
    {
        if (ViewData?.SelectedDocument is not { } document) return;
        var position = SourceEditor.TextArea.TextView.GetPosition(
            e.GetPosition(SourceEditor.TextArea.TextView));
        if (position is null) return;
        var offset = SourceEditor.Document.GetOffset(position.Value.Location);
        var hover = await ViewData.HoverAsync(document, offset);
        SourceEditor.ToolTip = hover is null ? null
            : string.Join(Environment.NewLine,
                new[] { hover.Title, hover.Declaration, hover.Documentation,
                    hover.RuntimeRequirement, hover.Provenance }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private void DiagnosticsListBox_SelectionChanged(
        object sender, SelectionChangedEventArgs e)
    {
        RefreshDiagnosticFixState();
        if (DiagnosticsListBox.SelectedItem is not PapyrusDiagnostic diagnostic)
            return;
        SourceEditor.Focus();
        SourceEditor.Select(diagnostic.Span.Start.Offset,
            diagnostic.Span.Length);
        SourceEditor.ScrollToLine(diagnostic.Span.Start.Line);
    }

    private void ApplyDiagnosticFix_Click(object sender, RoutedEventArgs e) =>
        TryApplySelectedDiagnosticFix();

    private void RefreshDiagnosticFixState()
    {
        ApplyDiagnosticFixButton.IsEnabled = CanApplySelectedDiagnosticFix();
    }

    private bool CanApplySelectedDiagnosticFix()
    {
        if (SourceEditor.IsReadOnly
            || ViewData?.SelectedDocument is not { } document
            || document.Analysis?.Snapshot.Version != document.Version
            || DiagnosticsListBox.SelectedItem is not PapyrusDiagnostic diagnostic
            || diagnostic.PreferredAction is not { } action)
            return false;
        return action.DocumentVersion == document.Version
            && action.WorkspaceGeneration == ViewData.IntelligenceGeneration;
    }

    private bool TryApplySelectedDiagnosticFix()
    {
        if (!CanApplySelectedDiagnosticFix()
            || ViewData?.SelectedDocument is not { } document
            || DiagnosticsListBox.SelectedItem is not PapyrusDiagnostic diagnostic
            || diagnostic.PreferredAction is not { } action)
            return false;
        if (!ScribeCodeActionApplicator.TryApply(
                SourceEditor.Document, action, document.Version,
                ViewData.IntelligenceGeneration, out var error))
        {
            ViewData.ReportPresentationStatus(
                error ?? "The selected Scribe fix could not be applied.");
            return false;
        }
        DiagnosticsListBox.SelectedItem = null;
        RefreshDiagnosticFixState();
        SourceEditor.Focus();
        return true;
    }

    private void SnippetListBox_MouseDoubleClick(
        object sender, MouseButtonEventArgs e)
    {
        if (SnippetListBox.SelectedItem is not PapyrusSnippet snippet
            || SourceEditor.IsReadOnly) return;
        var offset = SourceEditor.CaretOffset;
        SourceEditor.Document.Insert(offset, snippet.Text);
        _snippetTabStops = snippet.TabStops
            .Where(value => value >= 0 && value <= snippet.Text.Length)
            .Select(value => offset + value)
            .Distinct()
            .ToArray();
        _snippetTabStopIndex = 0;
        SourceEditor.CaretOffset = _snippetTabStops.Length > 0
            ? _snippetTabStops[0]
            : offset + snippet.Text.Length;
        if (_snippetTabStops.Length == 0) _snippetTabStops = null;
        SourceEditor.Focus();
    }

    private sealed class ScribeCompletionData : ICompletionData
    {
        private readonly PapyrusCompletionItem _item;
        public ScribeCompletionData(PapyrusCompletionItem item) => _item = item;
        public ImageSource? Image => null;
        public string Text => _item.DisplayText;
        public object Content => _item.RequiresExtender
            ? _item.DisplayText + "  [extender]" : _item.DisplayText;
        public object Description => _item.Detail ?? _item.Kind.ToString();
        public double Priority => _item.Rank;
        public void Complete(TextArea textArea, ISegment completionSegment,
            EventArgs insertionRequestEventArgs) =>
            textArea.Document.Replace(completionSegment, _item.InsertText);
    }

    private sealed class ScribeDiagnosticRenderer : IBackgroundRenderer
    {
        private readonly IReadOnlyList<PapyrusDiagnostic> _diagnostics;
        public ScribeDiagnosticRenderer(IReadOnlyList<PapyrusDiagnostic> diagnostics) =>
            _diagnostics = diagnostics;
        public KnownLayer Layer => KnownLayer.Selection;
        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (!textView.VisualLinesValid) return;
            foreach (var diagnostic in _diagnostics)
            {
                var length = Math.Max(1, diagnostic.Span.Length);
                var start = Math.Min(diagnostic.Span.Start.Offset,
                    textView.Document.TextLength);
                length = Math.Min(length, textView.Document.TextLength - start);
                if (length <= 0) continue;
                var pen = new Pen(
                    diagnostic.Severity == PapyrusDiagnosticSeverity.Error
                        ? Brushes.IndianRed : Brushes.Goldenrod, 1);
                foreach (var rectangle in BackgroundGeometryBuilder.GetRectsForSegment(
                             textView, new TextSegment { StartOffset = start, Length = length }))
                    drawingContext.DrawLine(pen,
                        new Point(rectangle.Left, rectangle.Bottom - 1),
                        new Point(rectangle.Right, rectangle.Bottom - 1));
            }
        }
    }
}
