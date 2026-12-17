# NWREF Actor Index

NWREF format version 2 adds read-only actor discovery without turning the cache
into a plugin database. Existing version 1 caches still resolve ordinary record
identities, but Actor Search identifies them as legacy and requests a rebuild.

## Actor identity

The index stores Skyrim `NPC_` actor bases separately from `ACHR` placed actor
references. A placed reference retains its actor-base FormKey only when the
plugin record explicitly provides that link. One base may therefore have zero,
one, or many confirmed references.

The search representation states are:

- `Player`: the adapter-owned canonical Player base and `PlayerRef` identity;
- `BaseOnly`: an actor base with no confirmed placement in loaded caches;
- `PlacedReference`: an explicit ACHR record with a resolved base link;
- `UniqueActorConfirmed`: an NPC whose source flags explicitly mark it unique;
- `ExternalIdentity`: actor metadata loaded from a declared master cache;
- `Unresolved`: an actor-like record with incomplete source linkage;
- `Unknown`: metadata that cannot support a stronger classification.

Names and Editor IDs never prove uniqueness. An NPC base never implies a placed
reference. Multiple references are all retained, and Workbench does not select
a primary reference.

## Indexed fields

Actor bases may include FormKey, source plugin, Editor ID, display/localization
state, sex, explicit unique/essential/protected flags, race, voice type,
template actor, and Player status. Placed references may include FormKey,
Editor ID, explicit actor-base FormKey, and persistence. Cell/worldspace parent
context is deferred because collecting it reliably would require a second deep
traversal beyond the current one-pass major-record scan.

Face data, appearance, inventory, packages, combat data, quests, topology,
scripts, and dialogue are not stored.

## Scope and search

For a loaded plugin, Actor Search considers only:

1. `<SelectedPlugin>.nwref`;
2. caches named for the plugin's declared masters;
3. canonical Player identities.

Other files in `reflib` are not parsed. Missing, corrupt, future-version, and
legacy master caches produce diagnostics while valid caches remain usable.
Caches are reused while their size and last-write timestamp are unchanged. The
in-memory index supports case-insensitive name, Editor ID, FormKey, plugin,
race, and voice searches plus source, representation, record-kind, uniqueness,
and confirmed-placement filters.

The picker returns `ActorBaseIdentity`, `PlacedReferenceIdentity`,
`PlayerIdentity`, or `UnresolvedIdentity`. It preserves both base and reference
identities when known and does not modify authoring state or claim export
readiness.

## Workflow

1. Build NWREF caches for `Skyrim.esm` and the required DLC masters.
2. Place them in Workbench's `reflib` folder.
3. Open a plugin or PluginBench project.
4. Select **Actor Search**.
5. Filter to a source such as `Dawnguard.esm`.
6. Inspect or select an actor base or a confirmed placed reference.

When a declared-master selection is used as a participant in **New Quest**,
Workbench explains that the actual source plugin must be read to recover quest
and dialogue relationships. The source-context loader handles one participant
at a time, supports progress and cancellation, and caches successful results
for the session. It never writes to the source master. Relationship coverage is
limited to evidence already mapped by the Skyrim topology adapter; arbitrary
Papyrus behavior and unresolved dynamic alias fills are not inferred.

The typed selection is intended for future Cast and Quest Alias workflows.
This milestone does not create quests, aliases, records, or plugin output, and
neither the Builder nor Workbench modifies source plugins.
