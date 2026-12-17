using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimNarrativeDictionaryEntry(
    string Function,
    string Title,
    NarrativeExplanationCategory Category,
    string DetailSection,
    IReadOnlyList<string> ParameterRoles);

public static class SkyrimNarrativeDictionary
{
    private static readonly IReadOnlyDictionary<string, SkyrimNarrativeDictionaryEntry>
        Entries = new ReadOnlyDictionary<string, SkyrimNarrativeDictionaryEntry>(
            new Dictionary<string, SkyrimNarrativeDictionaryEntry>(
                StringComparer.Ordinal)
            {
                ["GetItemCount"] = Entry(
                    "GetItemCount", "Inventory Requirement",
                    NarrativeExplanationCategory.InventoryCheck,
                    "What this requires", "Item"),
                ["GetIsID"] = Entry(
                    "GetIsID", "Identity Requirement",
                    NarrativeExplanationCategory.IdentityCheck,
                    "What this checks", "Reference"),
                ["GetIsAliasRef"] = Entry(
                    "GetIsAliasRef", "Alias Requirement",
                    NarrativeExplanationCategory.AliasCheck,
                    "What this checks", "Alias"),
                ["GetStage"] = Entry(
                    "GetStage", "Quest Stage Requirement",
                    NarrativeExplanationCategory.QuestProgressCheck,
                    "What this requires", "Quest"),
                ["GetStageDone"] = Entry(
                    "GetStageDone", "Quest Stage Completion",
                    NarrativeExplanationCategory.QuestProgressCheck,
                    "What this checks", "Quest", "Stage"),
                ["GetQuestRunning"] = Entry(
                    "GetQuestRunning", "Quest Running State",
                    NarrativeExplanationCategory.QuestProgressCheck,
                    "What this checks", "Quest"),
                ["GetVMQuestVariable"] = Entry(
                    "GetVMQuestVariable", "Quest Variable State",
                    NarrativeExplanationCategory.StateCheck,
                    "What this checks", "Quest", "Variable"),
                ["GetInFaction"] = Entry(
                    "GetInFaction", "Faction Membership",
                    NarrativeExplanationCategory.FactionCheck,
                    "What this checks", "Faction"),
                ["GetDead"] = Entry(
                    "GetDead", "Life State",
                    NarrativeExplanationCategory.StateCheck,
                    "What this checks"),
                ["GetDisabled"] = Entry(
                    "GetDisabled", "Enabled State",
                    NarrativeExplanationCategory.StateCheck,
                    "What this checks"),
                ["GetGlobalValue"] = Entry(
                    "GetGlobalValue", "Global Value",
                    NarrativeExplanationCategory.StateCheck,
                    "What this checks", "Global"),
                ["GetIsReference"] = Entry(
                    "GetIsReference", "Reference Identity",
                    NarrativeExplanationCategory.IdentityCheck,
                    "What this checks", "Reference"),
                ["GetInCell"] = Entry(
                    "GetInCell", "Cell Membership",
                    NarrativeExplanationCategory.LocationCheck,
                    "What this checks", "Cell"),
                ["GetIsEditorLocation"] = Entry(
                    "GetIsEditorLocation", "Editor Location",
                    NarrativeExplanationCategory.LocationCheck,
                    "What this checks", "Location"),
                ["GetIsEditorLocAlias"] = Entry(
                    "GetIsEditorLocAlias", "Editor Location Alias",
                    NarrativeExplanationCategory.LocationCheck,
                    "What this checks", "Location alias"),
                ["GetInCurrentLoc"] = Entry(
                    "GetInCurrentLoc", "Location Membership",
                    NarrativeExplanationCategory.LocationCheck,
                    "What this checks", "Location"),
                ["GetInCurrentLocAlias"] = Entry(
                    "GetInCurrentLocAlias", "Location Alias Membership",
                    NarrativeExplanationCategory.LocationCheck,
                    "What this checks", "Location alias"),
                ["GetRelationshipRank"] = Entry(
                    "GetRelationshipRank", "Actor Relationship Rank",
                    NarrativeExplanationCategory.StateCheck,
                    "What this requires", "Other actor"),
            });

    public static bool TryGet(
        string function,
        out SkyrimNarrativeDictionaryEntry? entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(function);
        return Entries.TryGetValue(function, out entry);
    }

    public static IReadOnlyCollection<string> SupportedFunctions =>
        Array.AsReadOnly(Entries.Keys.Order(StringComparer.Ordinal).ToArray());

    private static SkyrimNarrativeDictionaryEntry Entry(
        string function,
        string title,
        NarrativeExplanationCategory category,
        string detailSection,
        params string[] parameterRoles)
    {
        return new SkyrimNarrativeDictionaryEntry(
            function,
            title,
            category,
            detailSection,
            Array.AsReadOnly(parameterRoles));
    }
}
