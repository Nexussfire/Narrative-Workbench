using System.Globalization;
using System.Windows;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public partial class SkyrimPreviewStateWindow : Window
{
    public SkyrimPreviewStateWindow()
    {
        InitializeComponent();
    }

    public SkyrimPreviewState? PreviewState { get; private set; }

    public bool ClearRequested { get; private set; }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            PreviewState = new SkyrimPreviewState(
                CurrentReferenceTextBox.Text,
                CurrentLocationTextBox.Text,
                Split(LocationContextTextBox.Text),
                ParseIntMap(QuestStagesTextBox.Text, "quest stage"),
                ParseBoolMap(QuestRunningTextBox.Text, "quest running state"),
                ParseDoubleMap(GlobalsTextBox.Text, "global value"),
                ParseDoubleMap(QuestVariablesTextBox.Text, "quest variable"),
                ParseBoolMap(CompletedStagesTextBox.Text, "completed quest stage"),
                ParseIntMap(ItemCountsTextBox.Text, "item count"),
                ParseBoolMap(FactionMembershipTextBox.Text, "faction membership"),
                ParseIntMap(RelationshipRanksTextBox.Text, "relationship rank"),
                ParseTextMap(AliasBindingsTextBox.Text, "alias fill"));
            DialogResult = true;
        }
        catch (FormatException exception)
        {
            MessageBox.Show(
                this,
                exception.Message,
                "Invalid Preview State",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        ClearRequested = true;
        PreviewState = null;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private static IReadOnlyList<string> Split(string? value) =>
        (value ?? string.Empty)
            .Split(',', StringSplitOptions.TrimEntries
                | StringSplitOptions.RemoveEmptyEntries);

    private static IReadOnlyDictionary<string, string> ParseTextMap(
        string? text,
        string label)
    {
        var result = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var line in Lines(text))
        {
            var pair = Pair(line, label);
            result[pair.Key] = pair.Value;
        }
        return result;
    }

    private static IReadOnlyDictionary<string, int> ParseIntMap(
        string? text,
        string label)
    {
        var result = new Dictionary<string, int>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var line in Lines(text))
        {
            var pair = Pair(line, label);
            if (!int.TryParse(
                    pair.Value,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var value))
            {
                throw new FormatException(
                    $"{label}: '{pair.Value}' is not an integer.");
            }
            result[pair.Key] = value;
        }
        return result;
    }

    private static IReadOnlyDictionary<string, double> ParseDoubleMap(
        string? text,
        string label)
    {
        var result = new Dictionary<string, double>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var line in Lines(text))
        {
            var pair = Pair(line, label);
            if (!double.TryParse(
                    pair.Value,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var value))
            {
                throw new FormatException(
                    $"{label}: '{pair.Value}' is not a number.");
            }
            result[pair.Key] = value;
        }
        return result;
    }

    private static IReadOnlyDictionary<string, bool> ParseBoolMap(
        string? text,
        string label)
    {
        var result = new Dictionary<string, bool>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var line in Lines(text))
        {
            var pair = Pair(line, label);
            if (!bool.TryParse(pair.Value, out var value))
            {
                throw new FormatException(
                    $"{label}: '{pair.Value}' must be true or false.");
            }
            result[pair.Key] = value;
        }
        return result;
    }

    private static IReadOnlyList<string> Lines(string? text) =>
        (text ?? string.Empty)
            .Split(['\r', '\n'], StringSplitOptions.TrimEntries
                | StringSplitOptions.RemoveEmptyEntries)
            .Where(line => !line.StartsWith('#'))
            .ToArray();

    private static (string Key, string Value) Pair(
        string line,
        string label)
    {
        var separator = line.IndexOf('=');
        if (separator <= 0 || separator == line.Length - 1)
        {
            throw new FormatException(
                $"{label}: '{line}' must use key=value.");
        }
        return (
            line[..separator].Trim(),
            line[(separator + 1)..].Trim());
    }
}
