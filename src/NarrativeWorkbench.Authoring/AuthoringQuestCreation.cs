namespace NarrativeWorkbench.Authoring;

public sealed record InitialQuestParticipant(
    NarrativeIdentityReference ActorIdentity,
    string DisplayName,
    NarrativeRoleKind RoleKind,
    NarrativeBindingIntent BindingIntent,
    bool RequiresAliasPlan = false,
    string? AliasName = null);

public sealed record AuthoringQuestCreationRequest(
    string PluginBenchProjectId,
    string PluginBenchManifestPath,
    string PluginBenchBaselineRelativePath,
    string SourceAdapterId,
    string BaselinePluginFilename,
    string BaselinePluginPath,
    AuthoringSourceFingerprint BaselineFingerprint,
    string AuthoringKey,
    string? DisplayTitle = null,
    InitialQuestParticipant? InitialParticipant = null);

public sealed record AuthoringProjectCatalogEntry(
    NarrativeAuthoringDocument Document,
    string? DraftPath = null);

public sealed class AuthoringProjectCatalog
{
    public static StringComparer AuthoringKeyComparer { get; } =
        StringComparer.OrdinalIgnoreCase;

    private readonly Dictionary<AuthoringQuestId, AuthoringProjectCatalogEntry>
        _entries = [];

    public AuthoringProjectCatalog(string pluginBenchProjectId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginBenchProjectId);
        PluginBenchProjectId = pluginBenchProjectId.Trim();
    }

    public string PluginBenchProjectId { get; }

    public IReadOnlyList<AuthoringProjectCatalogEntry> Entries =>
        Array.AsReadOnly(_entries.Values
            .OrderBy(
                value => value.Document.AuthoringKey,
                AuthoringKeyComparer)
            .ThenBy(
                value => value.Document.AuthoringQuestId.Value,
                StringComparer.Ordinal)
            .ToArray());

    public bool Contains(AuthoringQuestId questId) =>
        _entries.ContainsKey(questId);

    public bool ContainsAuthoringKey(
        string authoringKey,
        AuthoringQuestId? exceptQuestId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authoringKey);
        var normalized = authoringKey.Trim();
        return _entries.Values.Any(entry =>
            entry.Document.AuthoringQuestId != exceptQuestId
            && entry.Document.AuthoringKey is { } existing
            && AuthoringKeyComparer.Equals(existing, normalized));
    }

    public void Add(AuthoringProjectCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var document = entry.Document;
        if (!string.Equals(
                document.PluginBenchProjectId,
                PluginBenchProjectId,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "The quest belongs to a different PluginBench project.");
        }

        if (_entries.ContainsKey(document.AuthoringQuestId))
        {
            throw new InvalidOperationException(
                $"Authoring quest ID '{document.AuthoringQuestId}' already "
                + "exists in this project.");
        }

        if (document.Origin == AuthoringQuestOrigin.NewQuest
            && string.IsNullOrWhiteSpace(document.AuthoringKey))
        {
            throw new InvalidOperationException(
                "Draft-new quests require an AuthoringKey.");
        }

        if (document.AuthoringKey is { } key
            && ContainsAuthoringKey(key))
        {
            throw new InvalidOperationException(
                $"AuthoringKey '{key}' already exists in this project.");
        }

        _entries.Add(
            document.AuthoringQuestId,
            entry with { Document = document.Clone() });
    }

    public bool Remove(
        AuthoringQuestId questId,
        out AuthoringProjectCatalogEntry? removed)
    {
        ArgumentNullException.ThrowIfNull(questId);
        if (!_entries.Remove(questId, out var value))
        {
            removed = null;
            return false;
        }

        removed = value;
        return true;
    }

    public AuthoringProjectCatalogEntry? Find(AuthoringQuestId questId) =>
        _entries.GetValueOrDefault(questId);

    public void Replace(AuthoringProjectCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var questId = entry.Document.AuthoringQuestId;
        if (!_entries.ContainsKey(questId))
        {
            throw new InvalidOperationException(
                $"Authoring quest '{questId}' is not in the project catalog.");
        }

        if (entry.Document.AuthoringKey is { } key
            && ContainsAuthoringKey(key, questId))
        {
            throw new InvalidOperationException(
                $"AuthoringKey '{key}' already exists in this project.");
        }

        _entries[questId] = entry with
        {
            Document = entry.Document.Clone(),
            DraftPath = string.IsNullOrWhiteSpace(entry.DraftPath)
                ? null
                : Path.GetFullPath(entry.DraftPath),
        };
    }

    public void SetDraftPath(AuthoringQuestId questId, string draftPath)
    {
        ArgumentNullException.ThrowIfNull(questId);
        ArgumentException.ThrowIfNullOrWhiteSpace(draftPath);
        if (!_entries.TryGetValue(questId, out var entry))
        {
            throw new InvalidOperationException(
                $"Authoring quest '{questId}' is not in the project catalog.");
        }

        _entries[questId] = entry with
        {
            DraftPath = Path.GetFullPath(draftPath),
        };
    }
}

public sealed class AuthoringQuestCreationService
{
    private readonly NarrativeAuthoringDocumentValidator _validator;

    public AuthoringQuestCreationService(
        NarrativeAuthoringDocumentValidator? validator = null)
    {
        _validator = validator ?? new NarrativeAuthoringDocumentValidator();
    }

    public NarrativeAuthoringDocument Create(
        AuthoringQuestCreationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.PluginBenchProjectId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.AuthoringKey);

        var questId = AuthoringQuestId.Create();
        var castMembers = new List<NarrativeCastMember>();
        var roles = new List<NarrativeRole>();
        var aliases = new List<NarrativeBindingSlot>();
        if (request.InitialParticipant is { } participant)
        {
            AddInitialParticipant(
                questId,
                participant,
                castMembers,
                roles,
                aliases);
        }

        var now = DateTimeOffset.UtcNow;
        var document = new NarrativeAuthoringDocument(
            $"quest-{questId.Value}",
            request.SourceAdapterId,
            request.BaselinePluginFilename,
            request.BaselinePluginPath,
            request.BaselineFingerprint,
            null,
            now,
            now,
            [],
            [],
            isDirty: true,
            workspaceState: new AuthoringWorkspaceState(
                null,
                new AuthoringPoint(0, 0),
                1,
                false,
                GraphInteractionMode.Edit),
            pluginBenchProjectId: request.PluginBenchProjectId,
            pluginBenchManifestPath: request.PluginBenchManifestPath,
            pluginBenchBaselineRelativePath:
                request.PluginBenchBaselineRelativePath,
            authoringQuestId: questId,
            origin: AuthoringQuestOrigin.NewQuest,
            castMembers: castMembers,
            roles: roles,
            bindingSlots: aliases,
            authoringKey: request.AuthoringKey,
            displayTitle: request.DisplayTitle);
        _validator.Validate(document);
        return document;
    }

    private static void AddInitialParticipant(
        AuthoringQuestId questId,
        InitialQuestParticipant participant,
        ICollection<NarrativeCastMember> castMembers,
        ICollection<NarrativeRole> roles,
        ICollection<NarrativeBindingSlot> aliases)
    {
        ArgumentNullException.ThrowIfNull(participant.ActorIdentity);
        ArgumentException.ThrowIfNullOrWhiteSpace(participant.DisplayName);
        var castId = NarrativeCastMemberId.Create();
        var roleId = NarrativeRoleId.Create();
        roles.Add(new NarrativeRole(
            roleId,
            questId,
            castId,
            participant.RoleKind));
        castMembers.Add(new NarrativeCastMember(
            castId,
            questId,
            participant.DisplayName,
            participant.ActorIdentity,
            [roleId]));

        if (!participant.RequiresAliasPlan)
        {
            return;
        }

        aliases.Add(new NarrativeBindingSlot(
            AuthoringAliasId.Create(),
            questId,
            string.IsNullOrWhiteSpace(participant.AliasName)
                ? participant.RoleKind.ToString()
                : participant.AliasName,
            NarrativeBindingTargetKind.Actor,
            participant.BindingIntent,
            AliasPurposes(participant.RoleKind),
            NarrativeBindingOwnership.DraftOwned,
            castId,
            roleId,
            participant.ActorIdentity));
    }

    private static IReadOnlyList<NarrativeAliasPurpose> AliasPurposes(
        NarrativeRoleKind roleKind) => roleKind switch
        {
            NarrativeRoleKind.QuestGiver
                or NarrativeRoleKind.PrimarySpeaker
                or NarrativeRoleKind.SupportingSpeaker =>
                [NarrativeAliasPurpose.DialogueSpeaker],
            NarrativeRoleKind.ObjectiveTarget =>
                [NarrativeAliasPurpose.ObjectiveTarget],
            NarrativeRoleKind.SceneActor =>
                [NarrativeAliasPurpose.SceneParticipant],
            _ => [NarrativeAliasPurpose.GeneralReference],
        };
}

public sealed class CreateQuestTransaction
{
    private readonly AuthoringProjectCatalog _catalog;
    private readonly NarrativeAuthoringDocumentValidator _validator;
    private readonly NarrativeAuthoringDocument _snapshot;
    private bool _isApplied;

    public CreateQuestTransaction(
        AuthoringProjectCatalog catalog,
        NarrativeAuthoringDocument createdQuest,
        NarrativeAuthoringDocumentValidator? validator = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        ArgumentNullException.ThrowIfNull(createdQuest);
        _validator = validator ?? new NarrativeAuthoringDocumentValidator();
        _snapshot = createdQuest.Clone();
        AuthoringQuestId = _snapshot.AuthoringQuestId;
        CastMemberIds = Array.AsReadOnly(_snapshot.CastMembers
            .Select(value => value.CastMemberId).ToArray());
        RoleIds = Array.AsReadOnly(_snapshot.Roles
            .Select(value => value.RoleId).ToArray());
        AliasIds = Array.AsReadOnly(_snapshot.BindingSlots
            .Select(value => value.AliasId).ToArray());
    }

    public AuthoringQuestId AuthoringQuestId { get; }

    public IReadOnlyList<NarrativeCastMemberId> CastMemberIds { get; }

    public IReadOnlyList<NarrativeRoleId> RoleIds { get; }

    public IReadOnlyList<AuthoringAliasId> AliasIds { get; }

    public bool IsApplied => _isApplied;

    public NarrativeAuthoringDocument Commit()
    {
        if (_isApplied)
        {
            throw new InvalidOperationException(
                "The Create Quest transaction is already applied.");
        }

        return Restore();
    }

    public bool Undo()
    {
        if (!_isApplied)
        {
            return false;
        }

        if (!_catalog.Remove(AuthoringQuestId, out _))
        {
            throw new InvalidOperationException(
                "The created quest is missing from the project catalog.");
        }

        _isApplied = false;
        return true;
    }

    public NarrativeAuthoringDocument Redo()
    {
        if (_isApplied)
        {
            throw new InvalidOperationException(
                "The Create Quest transaction is already applied.");
        }

        return Restore();
    }

    private NarrativeAuthoringDocument Restore()
    {
        var restored = _snapshot.Clone();
        _validator.Validate(restored);
        _catalog.Add(new AuthoringProjectCatalogEntry(restored));
        _isApplied = true;
        return _catalog.Find(AuthoringQuestId)!.Document;
    }
}

public sealed class AuthoringProjectSession
{
    private readonly List<CreateQuestTransaction> _history = [];
    private readonly AuthoringQuestCreationService _creationService;
    private int _historyIndex;

    public AuthoringProjectSession(
        string pluginBenchProjectId,
        IEnumerable<AuthoringProjectCatalogEntry>? existingEntries = null,
        AuthoringQuestCreationService? creationService = null)
    {
        Catalog = new AuthoringProjectCatalog(pluginBenchProjectId);
        _creationService = creationService ?? new AuthoringQuestCreationService();
        foreach (var entry in existingEntries ?? [])
        {
            Catalog.Add(entry);
        }
    }

    public AuthoringProjectCatalog Catalog { get; }

    public bool CanUndo => _historyIndex > 0;

    public bool CanRedo => _historyIndex < _history.Count;

    public int HistoryCount => _history.Count;

    public NarrativeAuthoringDocument CreateQuest(
        AuthoringQuestCreationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.Equals(
                request.PluginBenchProjectId,
                Catalog.PluginBenchProjectId,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "The creation request belongs to a different project.");
        }

        if (Catalog.ContainsAuthoringKey(request.AuthoringKey))
        {
            throw new InvalidOperationException(
                $"AuthoringKey '{request.AuthoringKey.Trim()}' already exists "
                + "in this PluginBench project.");
        }

        var created = _creationService.Create(request);
        var transaction = new CreateQuestTransaction(Catalog, created);
        var committed = transaction.Commit();
        if (_historyIndex < _history.Count)
        {
            _history.RemoveRange(
                _historyIndex,
                _history.Count - _historyIndex);
        }

        _history.Add(transaction);
        _historyIndex++;
        return committed;
    }

    public AuthoringQuestId? Undo()
    {
        if (!CanUndo)
        {
            return null;
        }

        var transaction = _history[_historyIndex - 1];
        transaction.Undo();
        _historyIndex--;
        return transaction.AuthoringQuestId;
    }

    public NarrativeAuthoringDocument? Redo()
    {
        if (!CanRedo)
        {
            return null;
        }

        var transaction = _history[_historyIndex];
        var restored = transaction.Redo();
        _historyIndex++;
        return restored;
    }
}
