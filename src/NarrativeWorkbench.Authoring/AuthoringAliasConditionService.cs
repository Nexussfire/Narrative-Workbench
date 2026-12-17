namespace NarrativeWorkbench.Authoring;

public static class AuthoringAliasConditionService
{
    public static AuthoringCondition BindDraftAlias(
        AuthoringCondition condition,
        string parameterId,
        NarrativeBindingSlot alias)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentException.ThrowIfNullOrWhiteSpace(parameterId);
        ArgumentNullException.ThrowIfNull(alias);
        if (alias.Ownership != NarrativeBindingOwnership.DraftOwned)
        {
            throw new ArgumentException(
                "Draft alias binding requires a draft-owned Quest Alias.",
                nameof(alias));
        }

        var current = condition.Instance.GetParameter(parameterId)
            ?? throw new ArgumentException(
                $"Condition has no parameter '{parameterId}'.",
                nameof(parameterId));
        if (current.Kind != ConditionParameterKind.QuestAlias)
        {
            throw new ArgumentException(
                $"Condition parameter '{parameterId}' is not a Quest Alias.",
                nameof(parameterId));
        }

        var replacement = new ConditionParameterValue(
            current.ParameterId,
            current.Kind,
            alias.AliasId.Value,
            alias.AliasName,
            true,
            expectedRecordType: current.ExpectedRecordType,
            aliasReference: new DraftAliasReference(
                alias.OwningQuestId,
                alias.AliasId));
        return new AuthoringCondition(
            condition.Instance.WithParameter(replacement),
            condition.Preset,
            condition.HasFailBranch);
    }

    public static AuthoringCondition BindSourceAlias(
        AuthoringCondition condition,
        string parameterId,
        SourceAliasReference alias,
        string displayName)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentException.ThrowIfNullOrWhiteSpace(parameterId);
        ArgumentNullException.ThrowIfNull(alias);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        var current = condition.Instance.GetParameter(parameterId)
            ?? throw new ArgumentException(
                $"Condition has no parameter '{parameterId}'.",
                nameof(parameterId));
        if (current.Kind != ConditionParameterKind.QuestAlias)
        {
            throw new ArgumentException(
                $"Condition parameter '{parameterId}' is not a Quest Alias.",
                nameof(parameterId));
        }

        var replacement = new ConditionParameterValue(
            current.ParameterId,
            current.Kind,
            alias.RawValue,
            displayName,
            true,
            expectedRecordType: current.ExpectedRecordType,
            aliasReference: alias);
        return new AuthoringCondition(
            condition.Instance.WithParameter(replacement),
            condition.Preset,
            condition.HasFailBranch);
    }
}
