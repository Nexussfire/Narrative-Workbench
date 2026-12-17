using NarrativeWorkbench.Core;

namespace NarrativeWorkbench.Core.Tests;

public sealed class QuestTests
{
    [Fact]
    public void QuestRetainsItsStages()
    {
        var stage = new QuestStage(10, "Find the missing courier.");
        var stages = new List<QuestStage> { stage };
        var quest = new Quest(
            "123ABC:Example.esp",
            "MissingCourierQuest",
            "The Missing Courier",
            stages);

        stages.Clear();

        Assert.Equal("123ABC:Example.esp", quest.SourceIdentifier);
        Assert.Equal("MissingCourierQuest", quest.EditorId);
        Assert.Equal("The Missing Courier", quest.DisplayName);
        Assert.Equal(stage, Assert.Single(quest.Stages));
    }
}
