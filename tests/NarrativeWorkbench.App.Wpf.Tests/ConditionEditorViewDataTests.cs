using NarrativeWorkbench.App.Wpf;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class ConditionEditorViewDataTests
{
    [Fact]
    public void FieldsUseDefinitionOrderLabelsKindsAndHelp()
    {
        var definition = SkyrimConditionLibrary.Default.Definitions.Single(
            value => value.Id.Value == "skyrim.quest.stage-done");
        var changed = new List<string>();
        var fields = definition.Parameters
            .Select(parameter => new ConditionEditorFieldViewData(
                parameter,
                null,
                (field, _) => changed.Add(field.ParameterId)))
            .ToArray();

        Assert.Equal(["quest", "stage"], fields.Select(field =>
            field.ParameterId));
        Assert.Equal(["Quest", "Stage"], fields.Select(field => field.Label));
        Assert.All(fields, field => Assert.NotEmpty(field.HelpText));

        fields[1].Value = "50";
        Assert.Equal(["stage"], changed);
    }
}
