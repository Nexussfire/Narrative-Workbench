# Reference Context

## Purpose

Narrative Workbench needs NWREF indexes for reliable interpretation of records
referenced from a selected plugin. The indexes resolve actors, quests, globals,
locations, factions, items, scenes, and other external identities without
eagerly loading or projecting every master plugin.

NWREF context does not replace the selected plugin. Workbench continues to read
that plugin through the Skyrim adapter and never modifies the plugin, its
declared masters, or files in the game Data directory.

## Setup

The Skyrim profile records the selected Data directory under the user's local
application-data folder. The reference library defaults to:

```text
<ApplicationDirectory>/reflib
```

`NARRATIVE_WORKBENCH_REFLIB` may override that path. Workbench checks which
protected Skyrim masters are actually present in the selected Data directory,
then checks their matching `<PluginFilename>.nwref` files. A compact status in
the main window opens the Reference Library details.

Use **Build Selected** for a missing or stale entry. Workbench launches the
standalone NWREF Builder with the source and output paths preselected. The
Builder still requires explicit confirmation and writes atomically.

## Plugin Context

When a plugin is opened, Workbench reads its header before mapping quests. It
loads only the selected-plugin cache, when present, and caches named by the
plugin's declared masters. Unrelated files in `reflib` are not parsed.

Overall states include:

- `Ready`: every required declared-master cache is current and complete;
- `PartialContext`: legacy indexes or source-unavailable caches provide reduced
  capability;
- `MissingRequiredCache`: a declared master has no cache;
- `StaleCache`: the source fingerprint changed;
- `UnsupportedCacheVersion` or `CorruptCache`: the cache is excluded;
- `SourceUnavailable`: the Data folder cannot currently verify source files.

Partial Context mode remains useful. Plugin inspection, graph navigation, and
draft work that does not depend on missing identities remain available. The UI
does not claim full resolution or authoring support where context is absent.

## Resolution States

Identity resolution distinguishes:

- `Resolved`: a canonical identity, selected-plugin actor, or NWREF entry was
  found;
- `Absent`: the source field contains no identity;
- `MissingReferenceContext`: the required cache is missing, stale, corrupt, or
  unsupported;
- `UnresolvedIdentity`: a valid, usable cache exists but does not contain the
  identity;
- `InvalidIdentity`: the serialized identity is malformed;
- `UnsupportedIdentityKind`: the identity resolves, but the consuming feature
  cannot use its record type;
- `ExternalContextUnavailable`: a legacy resolver cannot report enough context.

Missing context is not an unknown condition function. A genuine identity miss
is not the same as a missing cache.

## Null FormKeys

Optional Skyrim FormKey fields use `FormKey.Null` as an absence sentinel. The
adapter normalizes nullable wrappers, `FormKey.Null`, legacy string `"Null"`,
and empty legacy identity fields to `Absent`. They are never looked up as an
identity or shown as a graph target.

Example:

```text
GetGlobalValue(BYOHHouse1Room08) >= 1
```

- Source identity: `00B0CD:HearthFires.esm`
- Resolution cache: `HearthFires.esm.nwref`
- Run-on: `Subject`
- Explicit run-on reference: `Absent`

The condition does not reference an identity named `Null`.

## Refresh

Reference refresh revalidates the scoped cache set and rebuilds dictionary
indexes once. Workbench re-resolves identity metadata and condition projections
for the loaded plugin, preserves the selected quest, and does not mark drafts
dirty. The GZip JSON format still requires full decompression on the first read;
unchanged files are reused from the session cache by file timestamp and size.

## Current Limits

- NWREF remains a Layer 1 identity and actor index. It does not contain master
  quest topology.
- The Builder accepts one source plugin per window; there is no batch build
  orchestration yet.
- Compressed JSON does not support a true header-only read. Scoped selection
  prevents unrelated caches from being decompressed.
- Source-backed conditions with missing required identities remain read-only.
- Plugin export and Bethesda record writing are not implemented.
