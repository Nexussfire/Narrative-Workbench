using System.IO;
using NarrativeWorkbench.App.Wpf;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class NarrativeFlowGuidanceTests
{
    [Fact]
    public void GuidanceCatalogCoversEveryNarrativeFlowChoice()
    {
        AssertComplete<DialoguePlacementKind>(NarrativeFlowDisplayText.Placements);
        AssertComplete<DialogueNecessity>(NarrativeFlowDisplayText.Necessities);
        AssertComplete<DialogueOccurrence>(NarrativeFlowDisplayText.Occurrences);
        AssertComplete<AvailabilityMatchKind>(NarrativeFlowDisplayText.AvailabilityMatches);
        AssertComplete<AvailabilityPredicateKind>(NarrativeFlowDisplayText.PredicateKinds);
        AssertComplete<ConversationSatisfactionKind>(NarrativeFlowDisplayText.SatisfactionKinds);
        AssertComplete<DialogueEffectKind>(NarrativeFlowDisplayText.EffectKinds);
        AssertComplete<DialogueEffectTargetKind>(NarrativeFlowDisplayText.EffectTargetKinds);
        AssertComplete<AuthoringTerminalKind>(NarrativeFlowDisplayText.TerminalKinds);
        AssertComplete<NarrativeAlignment>(NarrativeFlowDisplayText.Alignments);
        AssertComplete<NarrativeRoleKind>(NarrativeFlowDisplayText.RoleKinds);
        AssertComplete<OutcomeDirection>(NarrativeFlowDisplayText.OutcomeDirections);
        AssertComplete<NarrativeProgressState>(NarrativeFlowDisplayText.ProgressStates);
        AssertComplete<StoryBeatRelationshipKind>(NarrativeFlowDisplayText.StoryBeatRelationships);
        AssertComplete<ObjectiveImportance>(NarrativeFlowDisplayText.ObjectiveImportances);

        AssertStateChoices<StoryBeatPredicateState>(AvailabilityPredicateKind.StoryBeatState);
        AssertStateChoices<ObjectivePredicateState>(AvailabilityPredicateKind.ObjectiveState);
        AssertStateChoices<OutcomePredicateState>(AvailabilityPredicateKind.OutcomeState);
    }

    [Fact]
    public void MultiwordEnumNamesAreNotPresentedAsRawPascalCase()
    {
        var choices = NarrativeFlowDisplayText.Placements.Select(value => (value.Value.ToString(), value.Label))
            .Concat(NarrativeFlowDisplayText.Occurrences.Select(value => (value.Value.ToString(), value.Label)))
            .Concat(NarrativeFlowDisplayText.PredicateKinds.Select(value => (value.Value.ToString(), value.Label)))
            .Concat(NarrativeFlowDisplayText.SatisfactionKinds.Select(value => (value.Value.ToString(), value.Label)))
            .Concat(NarrativeFlowDisplayText.EffectKinds.Select(value => (value.Value.ToString(), value.Label)))
            .Concat(NarrativeFlowDisplayText.EffectTargetKinds.Select(value => (value.Value.ToString(), value.Label)))
            .Concat(NarrativeFlowDisplayText.TerminalKinds.Select(value => (value.Value.ToString(), value.Label)))
            .Concat(NarrativeFlowDisplayText.RoleKinds.Select(value => (value.Value.ToString(), value.Label)))
            .Concat(NarrativeFlowDisplayText.OutcomeDirections.Select(value => (value.Value.ToString(), value.Label)))
            .Concat(NarrativeFlowDisplayText.ProgressStates.Select(value => (value.Value.ToString(), value.Label)))
            .Concat(NarrativeFlowDisplayText.StoryBeatRelationships.Select(value => (value.Value.ToString(), value.Label)))
            .Concat(NarrativeFlowDisplayText.ObjectiveImportances.Select(value => (value.Value.ToString(), value.Label)));

        foreach (var (raw, label) in choices.Where(value => HasInternalUppercase(value.Item1)))
            Assert.NotEqual(raw, label);
    }

    [Fact]
    public void EveryChoiceProvidesReusableHelpAndRendersAsItsLabel()
    {
        var choices = NarrativeFlowDisplayText.Placements.Cast<INarrativeFlowChoice>()
            .Concat(NarrativeFlowDisplayText.Necessities)
            .Concat(NarrativeFlowDisplayText.Occurrences)
            .Concat(NarrativeFlowDisplayText.PredicateKinds)
            .Concat(NarrativeFlowDisplayText.SatisfactionKinds)
            .Concat(NarrativeFlowDisplayText.EffectKinds)
            .Concat(NarrativeFlowDisplayText.EffectTargetKinds)
            .Concat(NarrativeFlowDisplayText.TerminalKinds)
            .Concat(NarrativeFlowDisplayText.Alignments)
            .Concat(NarrativeFlowDisplayText.RoleKinds)
            .Concat(NarrativeFlowDisplayText.OutcomeDirections)
            .Concat(NarrativeFlowDisplayText.ProgressStates)
            .Concat(NarrativeFlowDisplayText.StoryBeatRelationships)
            .Concat(NarrativeFlowDisplayText.ObjectiveImportances);

        Assert.All(choices, choice =>
        {
            Assert.False(string.IsNullOrWhiteSpace(choice.LongHelpText));
            Assert.Equal(choice.Label, choice.ToString());
        });
    }

    [Theory]
    [InlineData(SkyrimActorRepresentation.UniqueActorConfirmed, "Confirmed unique actor")]
    [InlineData(SkyrimActorSourceScope.DeclaredMaster, "Declared master")]
    [InlineData(NwrefActorRecordKind.ActorBase, "Actor base")]
    [InlineData(NwrefActorUniquenessState.NotUnique, "Not unique")]
    public void ActorSearchValuesUseHumanFacingLabels(object value, string expected)
    {
        Assert.Equal(expected, NarrativeFlowDisplayText.Label(value));
    }

    [Fact]
    public void InspectorAndActorSearchEnumsDoNotLeakMultiwordNames()
    {
        AssertLabels<AuthoringConditionPreset>();
        AssertLabels<AuthoringComparisonOperator>();
        AssertLabels<ConditionRunOnTargetKind>();
        AssertLabels<ConditionLogicOperator>();
        AssertLabels<SkyrimActorRepresentation>();
        AssertLabels<SkyrimActorSourceScope>();
        AssertLabels<NwrefActorRecordKind>();
        AssertLabels<NwrefActorUniquenessState>();
    }

    [Fact]
    public void SatisfactionSummaryDoesNotLeakRecordRepresentation()
    {
        var satisfaction = new ConversationSatisfaction(
            ConversationSatisfactionKind.CompletionNodeReached,
            "node-1");

        var summary = NarrativeFlowDisplayText.Summary(satisfaction);

        Assert.Equal("Completion node reached: node-1", summary);
        Assert.DoesNotContain(nameof(ConversationSatisfaction), summary, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(DialoguePlacementKind.BeforeBeat, DialogueOccurrence.Once, true, false, false, false)]
    [InlineData(DialoguePlacementKind.CustomOrUndecided, DialogueOccurrence.OncePerBeat, false, true, true, false)]
    [InlineData(DialoguePlacementKind.PersistentAmbient, DialogueOccurrence.RepeatableAfterNarrativeReset, false, false, false, true)]
    [InlineData(DialoguePlacementKind.AtQuestCompletion, DialogueOccurrence.Unspecified, false, false, false, false)]
    public void ContextPresentationShowsOnlyApplicableInputs(
        DialoguePlacementKind placement,
        DialogueOccurrence occurrence,
        bool placementBeat,
        bool customPlacement,
        bool occurrenceBeat,
        bool resetDescription)
    {
        var result = NarrativeFlowContextPresentation.For(placement, occurrence);

        Assert.Equal(placementBeat, result.ShowPlacementStoryBeat);
        Assert.Equal(customPlacement, result.ShowCustomPlacement);
        Assert.Equal(occurrenceBeat, result.ShowOccurrenceStoryBeat);
        Assert.Equal(resetDescription, result.ShowResetDescription);
    }

    [Fact]
    public void PlacementAndOccurrenceContextsRemainIndependent()
    {
        var questId = AuthoringQuestId.Create();
        var conversation = new AuthoringConversation(
            ConversationId.Create(), questId, "Resettable custom exchange",
            new DialoguePlacement(
                DialoguePlacementKind.CustomOrUndecided,
                customDescription: "After the camp is secured"),
            occurrence: DialogueOccurrence.RepeatableAfterNarrativeReset,
            unresolvedResetDescription: "When the camp encounter resets");

        var context = NarrativeFlowConversationContext.From(conversation);

        Assert.Equal("After the camp is secured", context.ToPlacement().CustomDescription);
        Assert.Equal("When the camp encounter resets", context.ApplicableResetDescription);
        Assert.Null(context.ApplicableOccurrenceStoryBeatId);
    }

    [Fact]
    public void StoryBeatPlacementAndOccurrenceMayUseDifferentStableIdentities()
    {
        var placementBeat = StoryBeatId.Create();
        var occurrenceBeat = StoryBeatId.Create();
        var context = new NarrativeFlowConversationContext(
            DialoguePlacementKind.DuringBeat,
            placementBeat,
            null,
            DialogueOccurrence.OncePerBeat,
            occurrenceBeat,
            null);

        Assert.Equal(placementBeat, context.ToPlacement().StoryBeatId);
        Assert.Equal(occurrenceBeat, context.ApplicableOccurrenceStoryBeatId);
    }

    [Theory]
    [InlineData(false, 0, 0, 0, NarrativeFlowNextStepKind.CreateConversation)]
    [InlineData(true, 0, 0, 0, NarrativeFlowNextStepKind.CreateDialogueNodes)]
    [InlineData(true, 2, 0, 2, NarrativeFlowNextStepKind.AttachUngroupedNodes)]
    [InlineData(true, 2, 2, 0, NarrativeFlowNextStepKind.ReviewConversation)]
    public void NextStepGuidanceReflectsDocumentState(
        bool hasConversation,
        int totalNodes,
        int groupedNodes,
        int ungroupedNodes,
        NarrativeFlowNextStepKind expected)
    {
        var result = NarrativeFlowDisplayText.NextStep(
            hasConversation, totalNodes, groupedNodes, ungroupedNodes);

        Assert.Equal(expected, result.Kind);
        Assert.StartsWith("Next:", result.Message);
    }

    [Fact]
    public void GuidePreferenceDefaultsExpandedAndRoundTripsAtomically()
    {
        using var temporary = new TemporaryDirectory();
        var path = Path.Combine(temporary.Path, "narrative-flow-ui.json");
        var store = new NarrativeFlowEditorSettingsStore(path);

        Assert.True(store.Load().IsGuideExpanded);
        store.Save(new NarrativeFlowEditorSettings(false));
        store.Save(new NarrativeFlowEditorSettings(true));

        Assert.True(store.Load().IsGuideExpanded);
        Assert.Single(Directory.GetFiles(temporary.Path));
    }

    [Fact]
    public void CorruptGuidePreferenceFallsBackToExpanded()
    {
        using var temporary = new TemporaryDirectory();
        var path = Path.Combine(temporary.Path, "narrative-flow-ui.json");
        File.WriteAllText(path, "{not-json");

        Assert.True(new NarrativeFlowEditorSettingsStore(path).Load().IsGuideExpanded);
    }

    private static void AssertComplete<T>(IReadOnlyList<NarrativeFlowChoice<T>> choices)
        where T : struct, Enum
    {
        Assert.Equal(Enum.GetValues<T>().Length, choices.Count);
        Assert.Equal(choices.Count, choices.Select(value => value.Value).Distinct().Count());
        Assert.Equal(choices.Count, choices.Select(value => value.Label).Distinct(StringComparer.Ordinal).Count());
        Assert.All(choices, value =>
        {
            Assert.False(string.IsNullOrWhiteSpace(value.Label));
            Assert.False(string.IsNullOrWhiteSpace(value.Description));
            Assert.False(string.IsNullOrWhiteSpace(value.LongHelpText));
        });
    }

    private static void AssertStateChoices<T>(AvailabilityPredicateKind kind)
        where T : struct, Enum
    {
        var choices = NarrativeFlowDisplayText.PredicateStates(kind);
        Assert.Equal(Enum.GetValues<T>().Select(value => value.ToString()),
            choices.Select(value => value.Value));
        Assert.All(choices, value => Assert.False(string.IsNullOrWhiteSpace(value.Description)));
    }

    private static bool HasInternalUppercase(string value) =>
        value.Skip(1).Any(char.IsUpper);

    private static void AssertLabels<T>() where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
        {
            var raw = value.ToString();
            var label = NarrativeFlowDisplayText.Label(value);
            Assert.False(string.IsNullOrWhiteSpace(label));
            if (HasInternalUppercase(raw)) Assert.NotEqual(raw, label);
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "NarrativeWorkbench.Tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
