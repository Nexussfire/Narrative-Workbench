# NWREF v2

## Purpose

`.nwref` is a lightweight, versioned identity cache for one Bethesda plugin.
Version 2 retains Layer 1 source identities and adds a compact Skyrim actor
search index. Version 1 files remain readable for ordinary identity resolution,
but Workbench reports that they require a rebuild before actor search can use
them.

Quest topology, dialogue flow, conditions, fragments, scripts, packages,
inventory, models, face data, and complete record serialization are not stored.
Future Layer 2 topology remains outside NWREF.

## Supported input

NarrativeWorkbench.ReferenceBuilder currently supports Skyrim Special Edition:

- `.esm`
- `.esp`
- `.esl`

The user explicitly selects one input file and one output location. The builder
does not inspect a game installation, active load order, or required masters.
The scanner, fingerprinting, atomic output, and verification pipeline live in
the frontend-neutral `NarrativeWorkbench.ReferenceBuilder` class library. The
WPF and Avalonia Builder frontends both call this service.

## File envelope

An `.nwref` file is a GZip stream containing compact UTF-8 JSON. The JSON is not
pretty printed. The custom extension identifies its purpose; it does not imply
a proprietary compression algorithm.

The v2 header contains:

- format version;
- adapter identifier (`bethesda.skyrimse`);
- source filename and ModKey;
- source byte size and last-modified UTC timestamp;
- source SHA-256 hash;
- cache creation UTC timestamp;
- total identity count;
- counts grouped by Mutagen record-class type.
- total actor-metadata count and counts grouped by actor record kind;
- declared master filenames.

Each identity contains:

- adapter-neutral string FormKey/source identity;
- source plugin name;
- record type;
- optional editor ID and display name;
- localization state (`Absent`, `Resolved`, or `Unresolved`);
- deleted state.

Actor entries preserve `NPC_` actor bases and `ACHR` placed references as
separate identities. They may contain Editor ID, display/localization state,
explicit unique/essential/protected flags, sex, race, voice type, template
identity, explicit actor-base linkage, and persistence. They contain neither
full gameplay data nor Mutagen objects.

Identity and actor records are stored in ordinal source-identity order. Collections are detached
from Mutagen and exposed read-only. The reader rejects unsupported versions,
invalid counts, duplicate identities, non-deterministic ordering, invalid
hashes, malformed JSON, and corrupt or truncated GZip streams.

## Source fingerprint and invalidation

The builder streams the source through SHA-256 and records its size and
last-modified UTC timestamp. A cache is stale when the source bytes change.
Consumers should treat a SHA-256 mismatch as definitive invalidation; size or
timestamp differences are fast preliminary invalidation signals.

## Build safety

The source plugin is opened read-only through Mutagen and is never modified.
Output is written to a uniquely named temporary file in the selected output
directory. The builder reopens that file through `NwrefReader` and verifies the
version, source filename, source hash, total count, deterministic ordering, and
identity uniqueness. Only a successfully verified file is moved over the final
`.nwref` path. Failure or cancellation removes the temporary file and leaves an
existing output untouched.

The GUI proposes `<PluginFilename>.nwref` in the user's Documents directory.
The user can choose another output location and receives a warning before an
existing cache is replaced.

## Current enumeration

Mutagen 0.54.2 provides `ISkyrimModGetter.EnumerateMajorRecords()`. The builder
uses that generated recursive enumeration over the selected plugin overlay,
covering every major record group exposed by the Skyrim abstraction, including
nested cell and world records. Records whose FormKey origin does not match the
selected plugin are omitted with a diagnostic. No hand-maintained record-type
allowlist is used, so newly exposed Mutagen record groups are not silently
excluded.

Display names are read only through Mutagen's `ITranslatedNamedGetter` or
`INamedGetter` aspects. A present translated field without resolved text is
stored as `Unresolved`, not as an ordinary absent name.

The same traversal maps `INpcGetter` and `IPlacedNpcGetter` metadata. Explicit
ACHR-to-NPC links are retained without inferring uniqueness, fabricating a
placement, or choosing a primary placement. Cell/worldspace ownership is
currently omitted because the flattened enumeration does not expose parent
context without another deep traversal.

## Workbench reference library

Narrative Workbench creates and discovers:

```text
<AppContext.BaseDirectory>/reflib
```

It never uses the current working directory to locate this folder. Advanced
launch configurations can override it with `NARRATIVE_WORKBENCH_REFLIB`; there
is no settings UI yet. Cache filenames must be the source plugin filename plus
`.nwref`, for example `Skyrim.esm.nwref`.

On plugin load, Workbench reads the selected plugin header first and loads only
the selected-plugin cache, when present, and caches named by its declared
masters. Unrelated `reflib` files are not parsed. Missing caches downgrade the
plugin to Partial Context but do not block inspection. Master plugins remain
read-only and are not opened or projected merely because a cache exists. See
[REFERENCE_CONTEXT.md](REFERENCE_CONTEXT.md).

The Reference Library dialog reports each cache as:

- `Valid`: source size/timestamp match, or a requested hash check matches;
- `SourceUnavailable`: the source is not in the selected Data directory;
- `SourceChanged`: size or SHA-256 differs;
- `Corrupt`: GZip or JSON could not be read;
- `UnsupportedVersion`: the cache uses a future format;
- `Duplicate`: another cache claims the same plugin or identity;
- `Incomplete`: required metadata, counts, ordering, or naming is invalid.

`Valid` and `SourceUnavailable` caches can supply display identities. All other
states are excluded from lookup. If size matches but the last-modified
timestamp differs, Workbench calculates SHA-256 before declaring the source
changed. It does not hash every source during ordinary loading.

Identity resolution preserves three layers:

```text
Human:    Brynjolf
Technical: Npc / NPC_Brynjolf / 0001B07D:Skyrim.esm
Raw:      0001B07D:Skyrim.esm
```

External topology references, selected graph-node sources, and known condition
FormKey parameters use these labels. Unresolved parameters remain explicit,
such as `GetIsID([Unresolved 0001B07D:Skyrim.esm]) == true`. Condition
inspectors retain the raw function, comparison operator/value, run-on data, and
source identifiers.

Refresh rechecks the scoped requirements and source validity. An unchanged cache
is not deserialized again in the same `ReferenceLibrary` session. NWREF still
requires full decompression and JSON materialization on its first load; the
dialog reports load time and an approximate managed-memory delta.

## Limitations

- Only Skyrim Special Edition plugin structure is supported.
- NWREF v2 is a lightweight identity/actor index and cannot reconstruct a plugin.
- Masters are not loaded or resolved, and inherited or winning records are not
  added to the cache.
- Localized names may remain unresolved because the builder intentionally does
  not discover a Data directory or string resources.
- Display names are available only for record types exposing Mutagen's standard
  naming aspects.
- Record type values are stable Mutagen Skyrim record-class names, not raw
  Bethesda interfaces or serialized objects.
- There is no committed Bethesda binary fixture. Real-plugin parsing is a
  manual integration test using a legally obtained user-selected plugin.
- No general CLI is included yet. The GUI accepts internal `--source` and
  `--output` preselection arguments from Workbench; `ReferenceBuildService` and
  its scanner contract remain reusable by a future CLI.
- Layer 2 topology is still extracted only when an actual plugin is explicitly
  selected. It is not stored in or synthesized from NWREF.

## Manual integration test

The main Workbench toolbar includes **NWREF Builder**, which launches the
standalone utility without adding a project reference or merging the two
applications. Custom deployments may set
`NARRATIVE_WORKBENCH_REFERENCE_BUILDER` to the builder executable.

```powershell
dotnet run --project src/NarrativeWorkbench.ReferenceBuilder.Wpf/NarrativeWorkbench.ReferenceBuilder.Wpf.csproj
```

The cross-platform Avalonia frontend runs with:

```powershell
dotnet run --project src/NarrativeWorkbench.ReferenceBuilder.Avalonia/NarrativeWorkbench.ReferenceBuilder.Avalonia.csproj
```

Choose a legal plugin, save to a non-game directory, build, and confirm the
success log reports the source/output sizes, identity count, elapsed time, and
compression ratio. Rebuilding to an existing output must prompt before
replacement. Cancelling during a large scan must leave no final cache unless a
previous cache already existed.
