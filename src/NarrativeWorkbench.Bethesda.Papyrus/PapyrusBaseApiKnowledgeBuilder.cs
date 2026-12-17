using System.Collections.ObjectModel;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Cryptography;

namespace NarrativeWorkbench.Bethesda.Papyrus;

public sealed record PapyrusKnowledgeCoverageField(
    string Field,
    int Exact,
    int Documented,
    int Derived,
    int Curated,
    int Observed,
    int Unknown,
    int Conflict,
    double UsefulCoveragePercent);

public sealed class PapyrusKnowledgeSymbolCoverage
{
    public PapyrusKnowledgeSymbolCoverage(
        string identity,
        IReadOnlyDictionary<string, PapyrusKnowledgeEvidenceState> fields)
    {
        Identity = identity;
        Fields = new ReadOnlyDictionary<string, PapyrusKnowledgeEvidenceState>(
            new SortedDictionary<string, PapyrusKnowledgeEvidenceState>(
                fields.ToDictionary(
                    value => value.Key,
                    value => value.Value,
                    StringComparer.Ordinal),
                StringComparer.Ordinal));
    }

    public string Identity { get; }
    public IReadOnlyDictionary<string, PapyrusKnowledgeEvidenceState> Fields { get; }
}

public sealed class PapyrusKnowledgeCoverageReport
{
    public PapyrusKnowledgeCoverageReport(
        int formatVersion,
        int symbolCount,
        IEnumerable<PapyrusKnowledgeCoverageField> aggregate,
        IEnumerable<PapyrusKnowledgeSymbolCoverage> symbols)
    {
        FormatVersion = formatVersion;
        SymbolCount = symbolCount;
        Aggregate = Array.AsReadOnly(aggregate
            .OrderBy(value => value.Field, StringComparer.Ordinal).ToArray());
        Symbols = Array.AsReadOnly(symbols
            .OrderBy(value => value.Identity, StringComparer.Ordinal).ToArray());
    }

    public int FormatVersion { get; }
    public int SymbolCount { get; }
    public IReadOnlyList<PapyrusKnowledgeCoverageField> Aggregate { get; }
    public IReadOnlyList<PapyrusKnowledgeSymbolCoverage> Symbols { get; }
}

public sealed record PapyrusBaseApiKnowledgeBuildResult(
    PapyrusKnowledgeLibrary Library,
    PapyrusKnowledgeCoverageReport Coverage,
    string HumanReport);

public sealed record PapyrusBaseApiBuildExpectations(
    int OwnerCount,
    int FunctionCount,
    int EventCount,
    int TotalCount)
{
    public static PapyrusBaseApiBuildExpectations SkyrimSeCurrent { get; } =
        new(43, 745, 197, 942);
}

public sealed class PapyrusBaseApiKnowledgeBuilder
{
    public const int SelectionPolicyVersion = 1;
    public const string LibraryId = "skyrimse-base-api";

    private const string CatalogProvenance = "catalog:skyrim-functions";
    private const string CuratedProvenance = "curation:nw-base-api-v1";
    private const string LatentProvenance = "ckwiki:latent-functions";
    private const string UpdatesProvenance = "ckwiki:papyrus-updates";

    private static readonly CuratedSymbol[] CuratedCorpus =
    [
        F("Quest", "SetStage", "SetStage(int)"),
        F("Quest", "GetStage", "GetStage()"),
        F("Quest", "GetCurrentStageID", "GetCurrentStageID()"),
        F("Quest", "IsStageDone", "IsStageDone(int)"),
        F("Quest", "GetStageDone", "GetStageDone(int)"),
        F("Quest", "SetObjectiveDisplayed", "SetObjectiveDisplayed(int,bool,bool)"),
        F("Quest", "IsObjectiveDisplayed", "IsObjectiveDisplayed(int)"),
        F("Quest", "SetObjectiveCompleted", "SetObjectiveCompleted(int,bool)"),
        F("Quest", "IsObjectiveCompleted", "IsObjectiveCompleted(int)"),
        F("Quest", "Start", "Start()"),
        F("Actor", "SetRelationshipRank", "SetRelationshipRank(Actor,int)"),
        F("Actor", "GetRelationshipRank", "GetRelationshipRank(Actor)"),
        F("Actor", "SetFactionRank", "SetFactionRank(Faction,int)"),
        F("Actor", "AddSpell", "AddSpell(Spell,bool)"),
        F("Actor", "EvaluatePackage", "EvaluatePackage()"),
        F("Actor", "Kill", "Kill(Actor)"),
        F("Actor", "Resurrect", "Resurrect()"),
        F("ObjectReference", "AddItem", "AddItem(Form,int,bool)"),
        F("ObjectReference", "RemoveItem", "RemoveItem(Form,int,bool,ObjectReference)"),
        F("ObjectReference", "GetItemCount", "GetItemCount(Form)"),
        F("ObjectReference", "RemoveAllItems", "RemoveAllItems(ObjectReference,bool,bool)", "RemoveAllItems(...)"),
        F("ObjectReference", "Enable", "Enable(bool)"),
        F("ObjectReference", "Disable", "Disable(bool)"),
        F("ObjectReference", "MoveTo", "MoveTo(ObjectReference,float,float,float,bool)"),
        F("Utility", "Wait", "Wait(float)"),
        F("Utility", "WaitGameTime", "WaitGameTime(float)"),
        F("Utility", "WaitMenuMode", "WaitMenuMode(float)"),
        F("Form", "RegisterForUpdate", "RegisterForUpdate(float)"),
        F("Form", "UnregisterForUpdate", "UnregisterForUpdate()"),
        new("Form", "OnUpdate", "OnUpdate()", PapyrusKnowledgeSymbolKind.Event),
    ];

    private static readonly HashSet<string> Queries = new(
        ["GetStage", "GetCurrentStageID", "IsStageDone", "GetStageDone",
         "IsObjectiveDisplayed", "IsObjectiveCompleted", "GetRelationshipRank",
         "GetItemCount"], StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> Latent = new(
        ["SetStage", "Start", "AddItem", "Enable", "Disable", "MoveTo",
         "Resurrect", "Wait", "WaitGameTime", "WaitMenuMode"],
        StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> Descriptions = new(
        StringComparer.OrdinalIgnoreCase)
    {
        ["Quest.SetStage"] = "Attempts to set a quest stage and reports whether the stage was set.",
        ["Quest.GetStage"] = "Returns the quest's current stage value.",
        ["Quest.GetCurrentStageID"] = "Returns the quest's current stage index.",
        ["Quest.IsStageDone"] = "Reports whether the specified quest stage has been visited or completed.",
        ["Quest.GetStageDone"] = "Compatibility wrapper for querying whether a stage is done.",
        ["Quest.SetObjectiveDisplayed"] = "Changes whether a quest objective is displayed.",
        ["Quest.IsObjectiveDisplayed"] = "Reports whether a quest objective is displayed.",
        ["Quest.SetObjectiveCompleted"] = "Changes whether a quest objective is completed.",
        ["Quest.IsObjectiveCompleted"] = "Reports whether a quest objective is completed.",
        ["Quest.Start"] = "Starts the quest and reports whether it started successfully.",
        ["Actor.SetRelationshipRank"] = "Sets this actor's relationship rank with another actor.",
        ["Actor.GetRelationshipRank"] = "Returns this actor's relationship rank with another actor.",
        ["Actor.SetFactionRank"] = "Sets this actor's rank in a faction.",
        ["Actor.AddSpell"] = "Adds a spell to an actor.",
        ["Actor.EvaluatePackage"] = "Requests immediate reevaluation of the actor's AI packages.",
        ["Actor.Kill"] = "Kills the actor, optionally attributing a killer.",
        ["Actor.Resurrect"] = "Resurrects the actor.",
        ["ObjectReference.AddItem"] = "Adds forms or inventory represented by a form to this reference.",
        ["ObjectReference.RemoveItem"] = "Removes items and may transfer them to another reference.",
        ["ObjectReference.GetItemCount"] = "Returns the count of a form in this reference's inventory.",
        ["ObjectReference.RemoveAllItems"] = "Removes all inventory and may transfer it to another reference.",
        ["ObjectReference.Enable"] = "Enables this reference, optionally fading it in.",
        ["ObjectReference.Disable"] = "Disables this reference, optionally fading it out.",
        ["ObjectReference.MoveTo"] = "Moves this reference relative to another reference.",
        ["Utility.Wait"] = "Suspends the current Papyrus stack for approximately the requested real-time seconds.",
        ["Utility.WaitGameTime"] = "Suspends the current Papyrus stack for the requested game-time hours.",
        ["Utility.WaitMenuMode"] = "Suspends the current Papyrus stack for real-time seconds while menu mode is included.",
        ["Form.RegisterForUpdate"] = "Registers scripts on the form to receive recurring OnUpdate events.",
        ["Form.UnregisterForUpdate"] = "Cancels recurring OnUpdate delivery previously requested by the form.",
        ["Form.OnUpdate"] = "Event delivered after a registered update interval.",
    };

    public async Task<PapyrusBaseApiKnowledgeBuildResult> BuildAsync(
        string catalogPath,
        PapyrusBaseApiBuildExpectations? expectations = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(catalogPath);
        var fullPath = Path.GetFullPath(catalogPath);
        var catalogBytes = await File.ReadAllBytesAsync(fullPath, cancellationToken);
        var catalogSha256 = Convert.ToHexString(SHA256.HashData(catalogBytes));
        var loaded = await new PapyrusCatalogLoader().LoadAsync(
            fullPath, cancellationToken);
        if (!loaded.IsAvailable)
        {
            throw new InvalidDataException(loaded.Diagnostic
                ?? "The structural Papyrus catalog is unavailable.");
        }

        var catalog = loaded.Catalog!;
        var curatedEntries = CuratedCorpus.Select(spec => BuildEntry(spec, catalog)).ToArray();
        ValidateCurated(curatedEntries);
        var curatedByIdentity = curatedEntries.ToDictionary(value => value.Identity,
            StringComparer.OrdinalIgnoreCase);
        var baseScripts = catalog.Scripts.Values
            .Where(value => value.Functions.Values.Any(callable => callable.IsNative))
            .OrderBy(value => value.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var entries = baseScripts.SelectMany(script =>
                script.Functions.Values.Select(callable =>
                        BuildBaseEntry(script, callable, PapyrusKnowledgeSymbolKind.Function))
                    .Concat(script.Events.Values.Select(callable =>
                        BuildBaseEntry(script, callable, PapyrusKnowledgeSymbolKind.Event))))
            .Select(value => curatedByIdentity.GetValueOrDefault(value.Identity) ?? value)
            .OrderBy(value => value.Identity, StringComparer.Ordinal)
            .ToArray();
        var appliedCuratedEntries = entries.Count(value =>
            curatedByIdentity.ContainsKey(value.Identity));
        if (appliedCuratedEntries != curatedEntries.Length)
            throw new InvalidDataException(
                $"Only {appliedCuratedEntries} of {curatedEntries.Length} curated "
                + "Base API entries matched the selected catalog surface.");
        var functionCount = entries.Count(value =>
            value.SymbolKind == PapyrusKnowledgeSymbolKind.Function);
        var eventCount = entries.Count(value =>
            value.SymbolKind == PapyrusKnowledgeSymbolKind.Event);
        ValidateBaseApi(baseScripts.Length, functionCount, eventCount, entries,
            expectations ?? PapyrusBaseApiBuildExpectations.SkyrimSeCurrent);
        var library = new PapyrusKnowledgeLibrary(
            PapyrusKnowledgeLibraryFormat.CurrentVersion, "SkyrimSE", entries,
            new(LibraryId, SelectionPolicyVersion, catalogSha256,
                functionCount, eventCount,
                LocalSymbolCount: entries.Length));
        var coverage = PapyrusKnowledgeCoverage.Create(library);
        return new PapyrusBaseApiKnowledgeBuildResult(
            library, coverage, CreateBaseApiReport(library, coverage,
                baseScripts.Length, appliedCuratedEntries));
    }

    private static PapyrusKnowledgeEntry BuildBaseEntry(
        PapyrusCatalogScript script,
        PapyrusCatalogCallable callable,
        PapyrusKnowledgeSymbolKind kind)
    {
        var provenance = new PapyrusKnowledgeProvenance(
            CatalogProvenance, PapyrusKnowledgeSourceClass.StructuralCatalog,
            "skyrim_functions.json",
            "Script-keyed structural declaration catalog.");
        var declaration = new PapyrusKnowledgeDeclaration(callable.Signature,
            callable.ReturnType,
            callable.Parameters.Select(value => new PapyrusKnowledgeParameterDeclaration(
                value.Name, value.Type, value.DefaultValue)).ToArray(),
            callable.IsNative, callable.IsGlobal, script.BaseScript,
            CatalogProvenance);
        var execution = new[]
        {
            Unknown("controlFlow"), Unknown("latentStatus"),
            Unknown("menuTimeBehavior"), Unknown("scheduling"),
            Unknown("timeDomain"), Unknown("timingPrecision"),
        };
        var semantics = new[]
        {
            Unknown("domains"), Unknown("narrativeRoles"), Unknown("operation"),
            Unknown("persistentStateImpact"), Unknown("queryOrMutation"),
            Unknown("sideEffects"),
        };
        var parameters = callable.Parameters.Select(value =>
            new PapyrusKnowledgeParameterSemantics(value.Name,
                Unknown("parameterMeaning"), Unknown("valueDomain"),
                Unknown("constraints"), Unknown("units"),
                Unknown("polymorphism"), Unknown("parameterCaveats"))).ToArray();
        var returnSemantics = new[] { Unknown("returnMeaning") };
        var documentation = new[]
        {
            Unknown("description"), Unknown("caveats"), Unknown("examples"),
        };
        var unresolved = execution.Concat(semantics).Concat(returnSemantics)
            .Concat(documentation)
            .Concat(parameters.SelectMany(value => new[]
            {
                value.Meaning, value.ValueDomain, value.Constraints,
                value.Units, value.Polymorphism, value.Caveats,
            }))
            .Select(value => new PapyrusKnowledgeUnresolvedField(value.Field,
                "The structural catalog does not establish this semantic field."))
            .Distinct()
            .ToArray();
        return new PapyrusKnowledgeEntry(
            Identity(script.Name, callable.Name, callable.Parameters), "SkyrimSE",
            kind, callable.Name, script.Name, [callable.Name],
            PapyrusKnowledgeOrigin.BaseApi, declaration, execution, semantics,
            parameters, returnSemantics, [], documentation, [provenance], unresolved);
    }

    private static PapyrusKnowledgeEntry BuildEntry(
        CuratedSymbol spec,
        PapyrusCatalog catalog)
    {
        if (!catalog.TryGetScript(spec.Owner, out var script) || script is null)
        {
            throw new InvalidDataException($"Curated owner '{spec.Owner}' is missing.");
        }
        var source = spec.Kind == PapyrusKnowledgeSymbolKind.Event
            ? script.Events
            : script.Functions;
        if (!source.TryGetValue(spec.Name, out var callable))
        {
            throw new InvalidDataException(
                $"Curated symbol '{spec.Owner}.{spec.LookupKey}' is missing.");
        }

        var identity = Identity(spec.Owner, callable.Name, callable.Parameters);
        var docId = "ckwiki:" + spec.Owner.ToLowerInvariant() + "."
            + spec.Name.ToLowerInvariant();
        var provenance = new[]
        {
            new PapyrusKnowledgeProvenance(
                CatalogProvenance,
                PapyrusKnowledgeSourceClass.StructuralCatalog,
                Path.GetFileName("skyrim_functions.json"),
                "Script-keyed structural declaration catalog."),
            new PapyrusKnowledgeProvenance(
                docId,
                PapyrusKnowledgeSourceClass.CreationKitWiki,
                $"https://ck.uesp.net/wiki/{spec.Name}_-_{spec.Owner}",
                "Build-time documentation reference; no runtime network dependency."),
            new PapyrusKnowledgeProvenance(
                CuratedProvenance,
                PapyrusKnowledgeSourceClass.ManualCuration,
                "Skyrim Base API curated enrichment v1",
                "Bounded Narrative Workbench semantic review."),
            new PapyrusKnowledgeProvenance(
                LatentProvenance,
                PapyrusKnowledgeSourceClass.CreationKitWiki,
                "https://ck.uesp.net/wiki/Category:Latent_Functions"),
            new PapyrusKnowledgeProvenance(
                UpdatesProvenance,
                PapyrusKnowledgeSourceClass.CreationKitWiki,
                "https://ck.uesp.net/wiki/Differences_from_Previous_Scripting",
                "Documents RegisterForUpdate and OnUpdate behavior."),
        };
        var declaration = new PapyrusKnowledgeDeclaration(
            callable.Signature,
            callable.ReturnType,
            callable.Parameters.Select(value =>
                new PapyrusKnowledgeParameterDeclaration(
                    value.Name, value.Type, value.DefaultValue)).ToArray(),
            callable.IsNative,
            callable.IsGlobal,
            script.BaseScript,
            CatalogProvenance);
        var execution = Execution(spec, docId);
        var semantics = Semantics(spec);
        var parameterSemantics = callable.Parameters.Select(parameter =>
            Parameter(spec, parameter, docId)).ToArray();
        var returnSemantics = Return(spec, callable, docId);
        var relationships = Relationships(spec);
        var documentation = new[]
        {
            Fact("description", Descriptions[$"{spec.Owner}.{spec.Name}"],
                PapyrusKnowledgeEvidenceState.Curated, CuratedProvenance),
            DocumentationFact("caveats", Caveats(spec), docId),
            DocumentationFact("examples", Examples(spec), docId),
        };
        var unresolved = execution.Concat(semantics)
            .Concat(returnSemantics)
            .Concat(documentation)
            .Concat(parameterSemantics.SelectMany(value => new[]
            {
                value.Meaning, value.ValueDomain, value.Constraints,
                value.Units, value.Polymorphism, value.Caveats,
            }))
            .Where(value => value.Evidence == PapyrusKnowledgeEvidenceState.Unknown)
            .Select(value => new PapyrusKnowledgeUnresolvedField(
                value.Field,
                "The curated Base API evidence does not establish this field."))
            .Distinct()
            .ToArray();
        var usedProvenance = new HashSet<string>(StringComparer.Ordinal)
        {
            CatalogProvenance,
        };
        foreach (var fact in execution.Concat(semantics)
                     .Concat(returnSemantics).Concat(documentation)
                     .Concat(parameterSemantics.SelectMany(value => new[]
                     {
                         value.Meaning, value.ValueDomain, value.Constraints,
                         value.Units, value.Polymorphism, value.Caveats,
                     })))
            usedProvenance.UnionWith(fact.ProvenanceIds);
        foreach (var relationship in relationships)
            usedProvenance.UnionWith(relationship.ProvenanceIds);
        return new PapyrusKnowledgeEntry(
            identity, "SkyrimSE", spec.Kind, callable.Name, spec.Owner,
            [callable.Name, spec.DisplaySpelling ?? callable.Name],
            PapyrusKnowledgeOrigin.BaseApi,
            declaration, execution, semantics, parameterSemantics,
            returnSemantics, relationships, documentation,
            provenance.Where(value => usedProvenance.Contains(value.Id)).ToArray(), unresolved);
    }

    private static IReadOnlyList<PapyrusKnowledgeFact> Execution(
        CuratedSymbol spec, string docId)
    {
        var isLatent = Latent.Contains(spec.Name);
        var isWait = spec.Owner == "Utility" && spec.Name.StartsWith(
            "Wait", StringComparison.OrdinalIgnoreCase);
        var isUpdate = spec.Name is "RegisterForUpdate" or "UnregisterForUpdate" or "OnUpdate";
        return
        [
            isLatent
                ? Fact("latentStatus", "true", PapyrusKnowledgeEvidenceState.Documented, LatentProvenance)
                : Unknown("latentStatus"),
            isWait
                ? Fact("controlFlow", "SuspendsCurrentStack", PapyrusKnowledgeEvidenceState.Documented, docId)
                : Unknown("controlFlow"),
            spec.Name == "WaitGameTime"
                ? Fact("timeDomain", "GameTime", PapyrusKnowledgeEvidenceState.Documented, docId)
                : isWait
                    ? Fact("timeDomain", "RealTime", PapyrusKnowledgeEvidenceState.Documented, docId)
                    : isUpdate
                        ? Fact("timeDomain", "RecurringRealTimeInterval", PapyrusKnowledgeEvidenceState.Documented, UpdatesProvenance)
                        : Unknown("timeDomain"),
            isWait || isUpdate
                ? Fact("scheduling", "PapyrusScheduler", PapyrusKnowledgeEvidenceState.Documented,
                    isUpdate ? UpdatesProvenance : docId)
                : Unknown("scheduling"),
            isWait
                ? Fact("timingPrecision", "MinimumDelayNotExactDeadline", PapyrusKnowledgeEvidenceState.Documented, docId)
                : Unknown("timingPrecision"),
            spec.Name == "WaitMenuMode"
                ? Fact("menuTimeBehavior", "IncludesMenuMode", PapyrusKnowledgeEvidenceState.Documented, docId)
                : spec.Name == "Start"
                    ? Fact("menuTimeBehavior", "InitializationDeferredUntilMenuExit", PapyrusKnowledgeEvidenceState.Documented, docId)
                    : Unknown("menuTimeBehavior"),
        ];
    }

    private static IReadOnlyList<PapyrusKnowledgeFact> Semantics(CuratedSymbol spec)
    {
        var domains = spec.Owner switch
        {
            "Quest" => spec.Name.Contains("Objective", StringComparison.OrdinalIgnoreCase)
                ? new[] { "Quest", "Objective", "Progression" }
                : new[] { "Quest", "Progression" },
            "Actor" when spec.Name.Contains("Relationship", StringComparison.OrdinalIgnoreCase)
                => ["Actor", "Relationship"],
            "Actor" when spec.Name.Contains("Faction", StringComparison.OrdinalIgnoreCase)
                => ["Actor", "Faction"],
            "Actor" => ["Actor"],
            "ObjectReference" when spec.Name.Contains("Item", StringComparison.OrdinalIgnoreCase)
                => ["ObjectReference", "Inventory"],
            "ObjectReference" => ["ObjectReference", "WorldState"],
            "Utility" => ["Utility", "Timing"],
            _ => ["Form", "UpdateEvent"],
        };
        var query = Queries.Contains(spec.Name);
        var narrative = NarrativeRoles(spec);
        return
        [
            new PapyrusKnowledgeFact("domains", domains,
                PapyrusKnowledgeEvidenceState.Curated, [CuratedProvenance]),
            Fact("operation", Operation(spec), PapyrusKnowledgeEvidenceState.Curated, CuratedProvenance),
            Fact("queryOrMutation", query ? "Query" : spec.Kind == PapyrusKnowledgeSymbolKind.Event ? "Event" : "Mutation",
                PapyrusKnowledgeEvidenceState.Curated, CuratedProvenance),
            query || spec.Kind == PapyrusKnowledgeSymbolKind.Event
                ? Fact("persistentStateImpact", "NoneByOperation", PapyrusKnowledgeEvidenceState.Curated, CuratedProvenance)
                : Unknown("persistentStateImpact"),
            spec.Name == "SetStage"
                ? Fact("sideEffects", "MayExecuteStageFragments",
                    PapyrusKnowledgeEvidenceState.Documented, "ckwiki:quest.setstage")
                : query
                ? Fact("sideEffects", "NoneExpected", PapyrusKnowledgeEvidenceState.Curated, CuratedProvenance)
                : Unknown("sideEffects"),
            narrative.Count > 0
                ? new PapyrusKnowledgeFact("narrativeRoles", narrative,
                    PapyrusKnowledgeEvidenceState.Curated, [CuratedProvenance])
                : Unknown("narrativeRoles"),
        ];
    }

    private static PapyrusKnowledgeParameterSemantics Parameter(
        CuratedSymbol spec,
        PapyrusCatalogParameter parameter,
        string docId)
    {
        var meaning = ParameterMeaning(parameter.Name);
        var rank = spec.Name.Contains("RelationshipRank", StringComparison.OrdinalIgnoreCase)
            && parameter.Name.Equals("aiRank", StringComparison.OrdinalIgnoreCase);
        var units = parameter.Name.StartsWith("afSeconds", StringComparison.OrdinalIgnoreCase)
            ? "Seconds"
            : parameter.Name.StartsWith("afHours", StringComparison.OrdinalIgnoreCase)
                ? "GameHours"
                : null;
        var polymorphic = spec.Owner == "ObjectReference"
            && parameter.Type.Equals("Form", StringComparison.OrdinalIgnoreCase);
        return new PapyrusKnowledgeParameterSemantics(
            parameter.Name,
            Fact("parameterMeaning", meaning,
                PapyrusKnowledgeEvidenceState.Curated, CuratedProvenance),
            rank
                ? new PapyrusKnowledgeFact("valueDomain",
                ["-4=Archnemesis", "-3=Enemy", "-2=Foe", "-1=Rival",
                 "0=Acquaintance", "1=Friend", "2=Confidant", "3=Ally", "4=Lover"],
                PapyrusKnowledgeEvidenceState.Curated, [CuratedProvenance])
                : Unknown("valueDomain"),
            Unknown("constraints"),
            units is null ? Unknown("units") : Fact("units", units,
                PapyrusKnowledgeEvidenceState.Documented, docId),
            polymorphic ? Fact("polymorphism", "FormMayRepresentItemOrInventorySource",
                PapyrusKnowledgeEvidenceState.Documented, docId) : Unknown("polymorphism"),
            Unknown("parameterCaveats"));
    }

    private static IReadOnlyList<PapyrusKnowledgeFact> Return(
        CuratedSymbol spec, PapyrusCatalogCallable callable, string docId)
    {
        if (string.IsNullOrWhiteSpace(callable.ReturnType)
            || callable.ReturnType.Equals("void", StringComparison.OrdinalIgnoreCase))
        {
            return [Fact("returnMeaning", "NoValue", PapyrusKnowledgeEvidenceState.Exact, CatalogProvenance)];
        }
        var meaning = spec.Name switch
        {
            "SetStage" => "TrueWhenStageWasSuccessfullySet",
            "Start" => "TrueWhenQuestWasSuccessfullyStarted",
            "AddSpell" => "TrueWhenSpellWasAdded",
            "GetStage" or "GetCurrentStageID" => "CurrentQuestStageIndex",
            "IsStageDone" or "GetStageDone" => "WhetherSpecifiedStageHasBeenDone",
            "IsObjectiveDisplayed" => "WhetherSpecifiedObjectiveIsDisplayed",
            "IsObjectiveCompleted" => "WhetherSpecifiedObjectiveIsCompleted",
            "GetRelationshipRank" => "RelationshipRankWithOtherActor",
            "GetItemCount" => "NumberOfMatchingItems",
            _ => null,
        };
        return [meaning is null ? Unknown("returnMeaning") : Fact(
            "returnMeaning", meaning,
            spec.Name is "SetStage" or "Start"
                ? PapyrusKnowledgeEvidenceState.Documented
                : PapyrusKnowledgeEvidenceState.Curated,
            spec.Name is "SetStage" or "Start" ? docId : CuratedProvenance)];
    }

    private static IReadOnlyList<PapyrusKnowledgeRelationship> Relationships(
        CuratedSymbol spec)
    {
        var key = $"{spec.Owner}.{spec.Name}";
        var relationships = new List<PapyrusKnowledgeRelationship>();
        void Add(PapyrusKnowledgeRelationshipKind kind, string target,
            PapyrusKnowledgeEvidenceState evidence, string provenance,
            string? note = null) => relationships.Add(new(
                kind, Target(target), evidence, [provenance], note));
        switch (key)
        {
            case "Quest.SetStage":
                Add(PapyrusKnowledgeRelationshipKind.RelatedStateQuery,
                    "Quest.IsStageDone", PapyrusKnowledgeEvidenceState.Curated, CuratedProvenance);
                break;
            case "Quest.GetStageDone":
                Add(PapyrusKnowledgeRelationshipKind.AliasOf,
                    "Quest.IsStageDone", PapyrusKnowledgeEvidenceState.Documented,
                    "ckwiki:quest.getstagedone");
                break;
            case "Actor.SetRelationshipRank":
                Add(PapyrusKnowledgeRelationshipKind.ReadCounterpart,
                    "Actor.GetRelationshipRank", PapyrusKnowledgeEvidenceState.Curated, CuratedProvenance);
                break;
            case "Actor.GetRelationshipRank":
                Add(PapyrusKnowledgeRelationshipKind.WriteCounterpart,
                    "Actor.SetRelationshipRank", PapyrusKnowledgeEvidenceState.Curated, CuratedProvenance);
                break;
            case "ObjectReference.AddItem":
                Add(PapyrusKnowledgeRelationshipKind.InverseOperation,
                    "ObjectReference.RemoveItem", PapyrusKnowledgeEvidenceState.Derived, CuratedProvenance);
                Add(PapyrusKnowledgeRelationshipKind.RelatedStateQuery,
                    "ObjectReference.GetItemCount", PapyrusKnowledgeEvidenceState.Curated, CuratedProvenance);
                break;
            case "ObjectReference.RemoveItem":
                Add(PapyrusKnowledgeRelationshipKind.InverseOperation,
                    "ObjectReference.AddItem", PapyrusKnowledgeEvidenceState.Derived, CuratedProvenance);
                break;
            case "ObjectReference.Enable":
                Add(PapyrusKnowledgeRelationshipKind.InverseOperation,
                    "ObjectReference.Disable", PapyrusKnowledgeEvidenceState.Derived, CuratedProvenance);
                break;
            case "ObjectReference.Disable":
                Add(PapyrusKnowledgeRelationshipKind.InverseOperation,
                    "ObjectReference.Enable", PapyrusKnowledgeEvidenceState.Derived, CuratedProvenance);
                break;
            case "Form.RegisterForUpdate":
                Add(PapyrusKnowledgeRelationshipKind.RegistersEvent,
                    "Form.OnUpdate", PapyrusKnowledgeEvidenceState.Documented, UpdatesProvenance);
                Add(PapyrusKnowledgeRelationshipKind.ProducesEvent,
                    "Form.OnUpdate", PapyrusKnowledgeEvidenceState.Documented, UpdatesProvenance);
                break;
            case "Form.UnregisterForUpdate":
                Add(PapyrusKnowledgeRelationshipKind.CancelsEvent,
                    "Form.OnUpdate", PapyrusKnowledgeEvidenceState.Documented, UpdatesProvenance);
                break;
        }
        return relationships;
    }

    private static void ValidateCurated(IReadOnlyCollection<PapyrusKnowledgeEntry> entries)
    {
        if (entries.Count != 30) throw new InvalidDataException("The curated enrichment set must contain exactly 30 symbols.");
        var identities = entries.Select(value => value.Identity)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (identities.Count != 30) throw new InvalidDataException("Curated enrichment identities are not unique.");
        foreach (var entry in entries)
        {
            var provenance = entry.Provenance.Select(value => value.Id)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var fact in entry.AllFacts())
            {
                if (fact.Evidence is not PapyrusKnowledgeEvidenceState.Unknown
                    && fact.ProvenanceIds.Count == 0)
                    throw new InvalidDataException($"Fact '{entry.Identity}/{fact.Field}' has no provenance.");
                if (fact.ProvenanceIds.Any(id => !provenance.Contains(id)))
                    throw new InvalidDataException($"Fact '{entry.Identity}/{fact.Field}' has invalid provenance.");
            }
            foreach (var relationship in entry.Relationships)
            {
                if (!identities.Contains(relationship.TargetIdentity))
                    throw new InvalidDataException($"Relationship target '{relationship.TargetIdentity}' is outside the curated enrichment set.");
            }
        }
    }

    private static void ValidateBaseApi(int ownerCount, int functionCount,
        int eventCount, IReadOnlyCollection<PapyrusKnowledgeEntry> entries,
        PapyrusBaseApiBuildExpectations expected)
    {
        if (ownerCount != expected.OwnerCount
            || functionCount != expected.FunctionCount
            || eventCount != expected.EventCount
            || entries.Count != expected.TotalCount)
        {
            throw new InvalidDataException(
                "The selected catalog does not match the approved Skyrim Base API "
                + $"surface. Expected {expected.OwnerCount} owners, "
                + $"{expected.FunctionCount} functions, {expected.EventCount} events, "
                + $"and {expected.TotalCount} total symbols; found {ownerCount}, "
                + $"{functionCount}, {eventCount}, and {entries.Count}.");
        }
        if (entries.Select(value => value.Identity)
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() != entries.Count)
            throw new InvalidDataException("Skyrim Base API symbol identities are not unique.");
        var overloads = entries.GroupBy(value =>
                $"{value.Owner}.{value.SymbolKind}.{value.CanonicalName}",
                StringComparer.OrdinalIgnoreCase)
            .Where(value => value.Count() > 1).ToArray();
        if (overloads.Length > 0)
            throw new InvalidDataException(
                $"The Skyrim Base API contains {overloads.Length} callable name overload group(s); "
                + "the current catalog index cannot preserve them safely.");
    }

    private static string CreateBaseApiReport(
        PapyrusKnowledgeLibrary library,
        PapyrusKnowledgeCoverageReport coverage,
        int ownerCount,
        int curatedCount)
    {
        var lines = new List<string>
        {
            "# Skyrim Base API Knowledge Library v1",
            "",
            $"Symbols: {library.Entries.Count}",
            $"Engine base-script owners: {ownerCount}",
            $"Functions: {library.Header!.FunctionCount}",
            $"Native functions: {library.Entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Function && value.Declaration.IsNative)}",
            $"PSC wrapper functions: {library.Entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Function && !value.Declaration.IsNative)}",
            $"Events: {library.Header.EventCount}",
            $"Curated enrichments: {curatedCount}",
            "",
            "This deterministic library preserves the complete callable surface of catalog scripts that declare at least one native Skyrim function. Structural declarations are exact; unknown semantics remain explicit.",
            "",
            "## Coverage",
            "",
            "| Field | Useful coverage | Unknown | Conflict |",
            "|---|---:|---:|---:|",
        };
        lines.AddRange(coverage.Aggregate.Select(value =>
            $"| {value.Field} | {value.UsefulCoveragePercent:0.0}% | {value.Unknown} | {value.Conflict} |"));
        lines.AddRange([
            "", "## Evidence Boundary", "",
            "- All 942 entries are Base API declarations from the fingerprinted catalog.",
            "- The former 30-symbol corpus supplies curated enrichment only where identities match exactly.",
            "- No prose or runtime behavior is generated for uncurated APIs.",
            "- NWMap observations are applied through a separate overlay.",
            "", "## Remaining Gaps", "",
            "- Documentation-derived descriptions and parameter meaning remain incomplete.",
            "- Calls and declarations do not prove runtime scheduling, side effects, or narrative meaning.",
            "- Gameplay-script callables outside engine base scripts are not included.",
            "- All-catalog expansion requires overload-safe catalog indexing.",
        ]);
        return string.Join('\n', lines) + "\n";
    }

    private static PapyrusKnowledgeFact Fact(
        string field, string value, PapyrusKnowledgeEvidenceState evidence,
        string provenance) => new(field, [value], evidence, [provenance]);

    private static PapyrusKnowledgeFact Unknown(string field) =>
        new(field, [], PapyrusKnowledgeEvidenceState.Unknown, [], 0);

    private static PapyrusKnowledgeFact DocumentationFact(
        string field, string? value, string provenance) => value is null
        ? Unknown(field)
        : Fact(field, value, PapyrusKnowledgeEvidenceState.Documented, provenance);

    private static CuratedSymbol F(string owner, string name, string lookup,
        string? display = null) => new(owner, name, lookup,
            PapyrusKnowledgeSymbolKind.Function, display);

    private static string Identity(
        string owner, string name, IEnumerable<PapyrusCatalogParameter> parameters) =>
        "skyrimse:" + owner.ToLowerInvariant() + "." + name.ToLowerInvariant()
        + "(" + string.Join(',', parameters.Select(value => value.Type.ToLowerInvariant())) + ")";

    private static string Target(string ownerAndName)
    {
        var spec = CuratedCorpus.Single(value => string.Equals(
            $"{value.Owner}.{value.Name}", ownerAndName,
            StringComparison.OrdinalIgnoreCase));
        var parameterTypes = spec.LookupKey[(spec.LookupKey.IndexOf('(') + 1)..^1];
        return "skyrimse:" + spec.Owner.ToLowerInvariant() + "."
            + spec.Name.ToLowerInvariant() + "(" + parameterTypes.ToLowerInvariant() + ")";
    }

    private static string Operation(CuratedSymbol spec) => spec.Name switch
    {
        "SetStage" or "SetRelationshipRank" or "SetFactionRank" => "Set",
        "GetStage" or "GetCurrentStageID" or "GetStageDone" or "GetRelationshipRank" or "GetItemCount" => "Get",
        "IsStageDone" or "IsObjectiveDisplayed" or "IsObjectiveCompleted" => "QueryState",
        "RegisterForUpdate" => "Register",
        "UnregisterForUpdate" => "Unregister",
        "OnUpdate" => "ReceiveEvent",
        _ => spec.Name,
    };

    private static IReadOnlyList<string> NarrativeRoles(CuratedSymbol spec) =>
        $"{spec.Owner}.{spec.Name}" switch
        {
            "Quest.SetStage" => ["QuestProgression", "DialogueConsequence", "AvailabilityChange"],
            "Quest.IsStageDone" or "Quest.GetStageDone" => ["Condition", "DialogueAvailability"],
            "Quest.Start" => ["QuestProgression", "DialogueConsequence"],
            "Actor.SetRelationshipRank" => ["RelationshipConsequence"],
            "Actor.GetRelationshipRank" => ["Condition", "DialogueAvailability"],
            "Actor.SetFactionRank" => ["FactionConsequence"],
            "Actor.AddSpell" => ["RewardOrConsequence"],
            "ObjectReference.AddItem" or "ObjectReference.RemoveItem" => ["InventoryConsequence"],
            "ObjectReference.GetItemCount" => ["Condition"],
            "Actor.Kill" or "Actor.Resurrect" => ["WorldStateConsequence"],
            _ => [],
        };

    private static string ParameterMeaning(string name) => name.ToLowerInvariant() switch
    {
        "aistage" => "Quest stage index",
        "aiobjective" => "Quest objective index",
        "abcompleted" => "Desired completion state",
        "abdisplayed" => "Desired display state",
        "abforce" => "Whether to force the display-state operation",
        "akother" => "Other actor in the relationship",
        "airank" => "Rank value to assign",
        "akfaction" => "Faction whose membership rank is changed",
        "akspell" => "Spell to add",
        "abverbose" => "Whether normal user feedback is shown",
        "akkiller" => "Actor credited as the killer",
        "akitemtoadd" => "Form or inventory source to add",
        "akitemtoremove" => "Form to remove from inventory",
        "akitem" => "Form whose inventory count is queried",
        "aicount" => "Number of items",
        "absilent" => "Whether normal inventory feedback is suppressed",
        "akothercontainer" => "Optional destination for removed items",
        "aktransferto" => "Optional destination for removed inventory",
        "abkeepownership" => "Whether ownership data is retained",
        "abremovequestitems" => "Whether quest items may be removed",
        "abfadein" => "Whether enabling uses a fade transition",
        "abfadeout" => "Whether disabling uses a fade transition",
        "aktarget" => "Reference used as the movement destination",
        "afxoffset" => "X-axis offset from the target",
        "afyoffset" => "Y-axis offset from the target",
        "afzoffset" => "Z-axis offset from the target",
        "abmatchrotation" => "Whether target rotation is copied",
        "afseconds" => "Requested wait duration",
        "afhours" => "Requested game-time wait duration",
        "afinterval" => "Recurring update interval",
        _ => "Parameter meaning requires review",
    };

    private static string? Caveats(CuratedSymbol spec) =>
        $"{spec.Owner}.{spec.Name}" switch
        {
            "Quest.SetStage" => "Visited lower stages may still run fragments or show journal entries even when the current stage index cannot move backward.",
            "Quest.IsStageDone" => "Stage-done state is not equivalent to comparing the current numeric stage against the requested index.",
            "Quest.Start" => "Starting from menu mode may defer initialization until menu mode ends.",
            "Utility.Wait" or "Utility.WaitGameTime" or "Utility.WaitMenuMode" => "The requested duration is a minimum scheduling delay, not an exact deadline.",
            "Form.RegisterForUpdate" => "Every script attached to the registered form may receive update events; long handlers can overlap later deliveries.",
            _ => null,
        };

    private static string? Examples(CuratedSymbol spec) =>
        $"{spec.Owner}.{spec.Name}" switch
        {
            "Quest.SetStage" => "MyQuest.SetStage(20)",
            "Actor.SetRelationshipRank" => "Speaker.SetRelationshipRank(PlayerRef, 1)",
            "Utility.Wait" => "Utility.Wait(1.0)",
            "Form.RegisterForUpdate" => "RegisterForUpdate(10.0)",
            _ => null,
        };

    private sealed record CuratedSymbol(
        string Owner,
        string Name,
        string LookupKey,
        PapyrusKnowledgeSymbolKind Kind,
        string? DisplaySpelling = null);
}

public static class PapyrusKnowledgeCoverage
{
    public static IReadOnlyList<string> FieldNames { get; } = Array.AsReadOnly(new[]
    {
        "caveats", "declaration", "description", "examples",
        "executionSemantics", "latentStatus", "narrativeRelevance",
        "observedArgumentShapes", "observedControlFlowContext",
        "observedReceiverTypes", "observedSourceCallUse",
        "observedSourceDeclaration",
        "observedStructuralUse", "ownerTypeResolution", "parameterMeaning",
        "persistenceStateImpact",
        "provenance", "queryMutation", "relationships", "returnMeaning",
        "sideEffects", "valueDomains",
    });

    public static PapyrusKnowledgeCoverageReport Create(PapyrusKnowledgeLibrary library)
    {
        var symbols = library.Entries.Select(entry =>
        {
            var facts = entry.AllFacts().GroupBy(value => value.Field)
                .ToDictionary(group => group.Key, group => Best(group), StringComparer.Ordinal);
            var fields = new SortedDictionary<string, PapyrusKnowledgeEvidenceState>(StringComparer.Ordinal)
            {
                ["declaration"] = entry.Declaration.Evidence,
                ["ownerTypeResolution"] = PapyrusKnowledgeEvidenceState.Exact,
                ["description"] = Get(facts, "description"),
                ["parameterMeaning"] = entry.Declaration.Parameters.Count == 0
                    ? PapyrusKnowledgeEvidenceState.Exact : Get(facts, "parameterMeaning"),
                ["returnMeaning"] = Get(facts, "returnMeaning"),
                ["executionSemantics"] = Best(entry.Execution.Where(value =>
                    value.Field != "latentStatus")),
                ["latentStatus"] = Get(facts, "latentStatus"),
                ["queryMutation"] = Get(facts, "queryOrMutation"),
                ["persistenceStateImpact"] = Get(facts, "persistentStateImpact"),
                ["sideEffects"] = Get(facts, "sideEffects"),
                ["valueDomains"] = entry.Declaration.Parameters.Count == 0
                    ? PapyrusKnowledgeEvidenceState.Exact : Get(facts, "valueDomain"),
                ["relationships"] = entry.Relationships.Count == 0
                    ? PapyrusKnowledgeEvidenceState.Unknown
                    : Best(entry.Relationships.Select(value => value.Evidence)),
                ["caveats"] = Get(facts, "caveats"),
                ["examples"] = Get(facts, "examples"),
                ["narrativeRelevance"] = Get(facts, "narrativeRoles"),
                ["observedArgumentShapes"] = PapyrusKnowledgeEvidenceState.Unknown,
                ["observedControlFlowContext"] = PapyrusKnowledgeEvidenceState.Unknown,
                ["observedReceiverTypes"] = PapyrusKnowledgeEvidenceState.Unknown,
                ["observedSourceCallUse"] = PapyrusKnowledgeEvidenceState.Unknown,
                ["observedSourceDeclaration"] = PapyrusKnowledgeEvidenceState.Unknown,
                ["observedStructuralUse"] = PapyrusKnowledgeEvidenceState.Unknown,
                ["provenance"] = entry.Provenance.Count > 0
                    ? PapyrusKnowledgeEvidenceState.Exact
                    : PapyrusKnowledgeEvidenceState.Unknown,
            };
            return new PapyrusKnowledgeSymbolCoverage(
                entry.Identity,
                new SortedDictionary<string, PapyrusKnowledgeEvidenceState>(fields, StringComparer.Ordinal));
        }).ToArray();

        var aggregate = FieldNames.Select(field =>
        {
            var states = symbols.Select(value => value.Fields[field]).ToArray();
            int Count(PapyrusKnowledgeEvidenceState state) => states.Count(value => value == state);
            var useful = states.Count(value => value is not
                (PapyrusKnowledgeEvidenceState.Unknown or PapyrusKnowledgeEvidenceState.Conflict));
            return new PapyrusKnowledgeCoverageField(
                field,
                Count(PapyrusKnowledgeEvidenceState.Exact),
                Count(PapyrusKnowledgeEvidenceState.Documented),
                Count(PapyrusKnowledgeEvidenceState.Derived),
                Count(PapyrusKnowledgeEvidenceState.Curated),
                Count(PapyrusKnowledgeEvidenceState.Observed),
                Count(PapyrusKnowledgeEvidenceState.Unknown),
                Count(PapyrusKnowledgeEvidenceState.Conflict),
                Math.Round(useful * 100.0 / states.Length, 1));
        });
        return new PapyrusKnowledgeCoverageReport(1, symbols.Length, aggregate, symbols);
    }

    private static PapyrusKnowledgeEvidenceState Get(
        IReadOnlyDictionary<string, PapyrusKnowledgeEvidenceState> facts,
        string field) => facts.TryGetValue(field, out var value)
            ? value : PapyrusKnowledgeEvidenceState.Unknown;

    private static PapyrusKnowledgeEvidenceState Best(
        IEnumerable<PapyrusKnowledgeFact> values) => Best(values.Select(value => value.Evidence));

    private static PapyrusKnowledgeEvidenceState Best(
        IEnumerable<PapyrusKnowledgeEvidenceState> values)
    {
        var states = values.ToArray();
        if (states.Contains(PapyrusKnowledgeEvidenceState.Conflict)) return PapyrusKnowledgeEvidenceState.Conflict;
        foreach (var state in new[] { PapyrusKnowledgeEvidenceState.Exact,
                     PapyrusKnowledgeEvidenceState.Documented,
                     PapyrusKnowledgeEvidenceState.Observed,
                     PapyrusKnowledgeEvidenceState.Derived,
                     PapyrusKnowledgeEvidenceState.Curated })
            if (states.Contains(state)) return state;
        return PapyrusKnowledgeEvidenceState.Unknown;
    }
}

public sealed class PapyrusKnowledgeJsonWriter
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
    };

    public byte[] WriteLibrary(PapyrusKnowledgeLibrary library) =>
        JsonSerializer.SerializeToUtf8Bytes(library, Options);

    public byte[] WriteCompressedLibrary(PapyrusKnowledgeLibrary library)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            gzip.Write(WriteLibrary(library));
        return output.ToArray();
    }

    public byte[] WriteCoverage(PapyrusKnowledgeCoverageReport report) =>
        JsonSerializer.SerializeToUtf8Bytes(report, Options);

    public byte[] WriteObservationOverlay(PapyrusKnowledgeObservationOverlay overlay) =>
        JsonSerializer.SerializeToUtf8Bytes(overlay, Options);

    public PapyrusKnowledgeLibrary ReadLibrary(ReadOnlySpan<byte> content)
    {
        try
        {
            var bytes = IsGzip(content) ? Decompress(content) : content.ToArray();
            using var document = JsonDocument.Parse(bytes);
            if (!document.RootElement.TryGetProperty("formatVersion", out var version)
                || !version.TryGetInt32(out var formatVersion))
                throw new InvalidDataException(
                    "The Papyrus Knowledge Library has no valid format version.");
            if (formatVersion is < PapyrusKnowledgeLibraryFormat.MinimumReadableVersion
                or > PapyrusKnowledgeLibraryFormat.CurrentVersion)
                throw new InvalidDataException(
                    $"Unsupported Papyrus Knowledge Library version {formatVersion}.");
            return JsonSerializer.Deserialize<PapyrusKnowledgeLibrary>(bytes, Options)
                ?? throw new InvalidDataException("The Papyrus Knowledge Library was empty.");
        }
        catch (InvalidDataException) { throw; }
        catch (Exception exception) when (exception is JsonException
            or NotSupportedException)
        {
            throw new InvalidDataException(
                "The Papyrus Knowledge Library is corrupt or incomplete.", exception);
        }
    }

    public async Task WriteFullAsync(
        PapyrusFullKnowledgeBuildResult result,
        string outputDirectory,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(outputDirectory);
        await WriteAtomicAsync(Path.Combine(outputDirectory,
            "skyrimse-papyrus-knowledge-v3.json.gz"),
            WriteCompressedLibrary(result.Library), cancellationToken);
        await WriteAtomicAsync(Path.Combine(outputDirectory,
            "skyrimse-papyrus-knowledge-v3-coverage.json"),
            WriteCoverage(result.Coverage), cancellationToken);
        await WriteAtomicAsync(Path.Combine(outputDirectory,
            "SKYRIMSE_PAPYRUS_KNOWLEDGE_V3.md"),
            System.Text.Encoding.UTF8.GetBytes(result.HumanReport), cancellationToken);
    }

    public async Task WriteLibraryAtomicAsync(
        string path,
        PapyrusKnowledgeLibrary library,
        CancellationToken cancellationToken = default) =>
        await WriteAtomicAsync(path, path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
            ? WriteCompressedLibrary(library) : WriteLibrary(library), cancellationToken);

    private static bool IsGzip(ReadOnlySpan<byte> content) =>
        content.Length >= 2 && content[0] == 0x1f && content[1] == 0x8b;

    private static byte[] Decompress(ReadOnlySpan<byte> content)
    {
        using var input = new MemoryStream(content.ToArray());
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        gzip.CopyTo(output);
        return output.ToArray();
    }

    public async Task WriteBaseApiAsync(
        PapyrusBaseApiKnowledgeBuildResult result,
        string outputDirectory,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(outputDirectory);
        await WriteAtomicAsync(Path.Combine(outputDirectory,
            "skyrim-base-api-v1.json"), WriteLibrary(result.Library), cancellationToken);
        await WriteAtomicAsync(Path.Combine(outputDirectory,
            "skyrim-base-api-v1-coverage.json"), WriteCoverage(result.Coverage), cancellationToken);
        await WriteAtomicAsync(Path.Combine(outputDirectory,
            "SKYRIM_BASE_API_V1.md"),
            System.Text.Encoding.UTF8.GetBytes(result.HumanReport), cancellationToken);
    }

    private static async Task WriteAtomicAsync(
        string path, byte[] content, CancellationToken cancellationToken)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, content, cancellationToken);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
