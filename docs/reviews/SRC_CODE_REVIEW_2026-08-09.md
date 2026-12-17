# Source Code Review - 2026-08-09

## Remediation Update - 2026-08-09

The requested H1-H2 and M1-M10 corrections were implemented and verified after
this review. The solution now restores cleanly, builds with warnings treated as
errors, and passes 451 tests.

- **H1 resolved:** connection validation uses a complete document clone and a
  new-quest-with-connections regression test covers the former crash.
- **H2 resolved:** discovering an existing PluginBench project reloads the
  selected quest from its verified baseline. A path invariant prevents Edit
  Mode from using the original plugin even if a future UI path bypasses normal
  activation.
- **M1 resolved:** draft verification compares the complete canonical serialized
  document instead of a partial property checklist.
- **M2-M3 resolved:** authoring-session mutations require Edit mode; adding a
  role updates its cast-member index atomically, and validation detects malformed
  bidirectional role ownership.
- **M4, M6, and M10 resolved:** cleanup no longer masks primary failures,
  rollback retains both exception contexts, draft diagnostics are replaced per
  refresh, and startup reference failures remain visible.
- **M5 resolved:** initial Skyrim loading now maps the lightweight quest list,
  basic details, and actor identities. Quest topology, projection, script map,
  and audit-backed details load off the UI thread on selection and are cached.
  Expanding NPC Connections explicitly requests the all-quest topology pass.
- **M7-M9 resolved:** invalid UTF-8 Papyrus source is reported without character
  replacement; NWREF header/identity/actor source ownership and reopened identity
  sequences are validated; refresh generations prevent stale concurrent loads
  from replacing newer reference-library state.

Residual operational notes:

- The first selected quest initializes the plugin-wide dialogue audit and
  relationship-count index once. Per-quest topology, narrative projection, and
  script-map construction are lazy thereafter.
- Non-UTF-8 Papyrus files are now blocked with an explicit diagnostic. A future
  source editor may offer a deliberate encoding selection/conversion workflow;
  Workbench does not guess an encoding.
- Best-effort cleanup can leave a temporary file when the operating system
  denies deletion, but it no longer replaces the primary error. PluginBench
  import reports cleanup failures together with the original failure.

## Scope

Review of production projects under `src/` only. No production code was changed.
The review covered 12 projects, 168 C# source files (approximately 34,700
lines), 24 WPF/Avalonia markup files, project references, persistence and
atomic-write paths, authoring invariants, PluginBench safety, Skyrim import and
projection work, NWREF handling, graph layout, and both desktop frontends.

Verification performed:

- `dotnet build NarrativeWorkbench.sln --no-restore -warnaserror`: passed with
  0 warnings and 0 errors.
- `dotnet test NarrativeWorkbench.sln --no-build`: 442 passed, 0 failed,
  0 skipped.
- `dotnet list NarrativeWorkbench.sln package --vulnerable --include-transitive`:
  no known vulnerable packages from the configured NuGet sources.
- Installed SDKs: 3.1, 5.0, and 9.0.316. .NET 10 is not installed.

## High Priority

### H1 - New-quest validation can throw when the quest has a connection

`AuthoringValidationService.WithoutConnection` reconstructs a document but
stops its constructor arguments at `conditionGroups` and therefore silently
falls back to `AuthoringQuestOrigin.SourceBacked`
(`src/NarrativeWorkbench.Authoring/AuthoringValidationService.cs:718`). A
draft-owned new quest has no `SourceQuestIdentity`; the constructor requires one
for the accidentally selected source-backed origin
(`src/NarrativeWorkbench.Authoring/NarrativeAuthoringDocument.cs:48`).

Validation calls this reconstruction once per connection. A new quest with any
connection can therefore throw `ArgumentException` instead of returning
validation issues. The reconstruction also drops scripts, authoring quest ID,
cast, roles, aliases/binding slots, and import audit. Existing tests cover new
quests without connections, leaving this path uncovered.

**Recommendation:** replace the partial constructor copy with a clone/remove
operation or pass every document-owned field explicitly. Add a regression test
for validating a `NewQuest` document containing a connection and authored
alias/cast state. Treat this as a blocker for 3B1.

### H2 - Edit Mode can attach an existing PluginBench project without opening its baseline

When Edit Mode is requested for a directly opened plugin,
`EnterEditModeAsync` finds an existing PluginBench project and assigns it to
`_currentPluginBenchProject`, but it does not call the normal project activation
path or reload `existingProject.BaselinePath`
(`src/NarrativeWorkbench.App.Wpf/MainWindow.xaml.cs:2124`). The current graph
and `_currentPluginPath` can remain based on the original Data-directory file.

The gate then sees a valid project and permits authoring. Draft fingerprints and
source projections may consequently describe the original instead of the
immutable PluginBench baseline, especially when the original has drifted since
import. There is no plugin-writing API today, so this does not currently modify
the source, but it breaks the baseline association invariant.

**Recommendation:** finding an existing project should activate and load the
verified baseline before entering Edit Mode, preserving the selected quest when
possible. Add tests where the original changed but the baseline remains valid.

## Medium Priority

### M1 - Draft post-write verification checks only a subset of persisted state

`NarrativeAuthoringDraftStore.VerifyEquivalent` compares counts, IDs, selected
node fields, scripts, cast, roles, and aliases
(`src/NarrativeWorkbench.Authoring/NarrativeAuthoringDraftStore.cs:163`). It
does not compare connection endpoints/pins/kinds, most node source metadata,
terminal and path state, condition groups, validation state, workspace data,
import audit, or the complete condition representation.

A future serializer regression could lose meaningful data while both the
temporary-file and final-file verification still pass.

**Recommendation:** define one complete semantic equality routine for the draft
contract and use it in round-trip tests and post-write verification. Prefer
comparing normalized serialized DTOs rather than maintaining another partial
property list.

### M2 - The authoring session does not enforce View/Edit mode as a domain invariant

All mutation methods ultimately call `AuthoringSession.Execute`, which performs
no mode check (`src/NarrativeWorkbench.Authoring/AuthoringSession.cs:402`). WPF
commands normally gate editing, but any caller can mutate the session while it
reports View mode.

**Recommendation:** enforce Edit mode in the session mutation boundary, with
explicit internal/system paths for import, draft attachment, and migration.
Test each public mutation category in View mode.

### M3 - Cast-to-role ownership is only validated in one direction

Validation ensures a cast member's `RoleIds` exist and that every role points to
an existing cast member (`src/NarrativeWorkbench.Authoring/AuthoringValidationService.cs:321`).
It does not require a role to appear in the referenced cast member's `RoleIds`.
`AddCastMember` and `AddRole` are independent, and no cast replacement API is
available (`src/NarrativeWorkbench.Authoring/NarrativeAuthoringDocument.cs:262`).

This permits two contradictory answers to “which roles does this cast member
have,” which will complicate 3B1 alias and speaker ownership.

**Recommendation:** choose one canonical direction or enforce bidirectional
consistency transactionally. Add validation and construction tests before the
NPC discovery milestone.

### M4 - Cleanup failures can hide the primary persistence/import failure

Atomic-write paths delete temporary and backup files directly from `finally` or
rollback blocks. Examples include
`NarrativeAuthoringDraftStore.cs:133`, `PluginBenchFileServices.cs`,
`PluginBenchServices.cs`, `ReferenceBuildService.cs:176`, and
`ShellLayoutSettingsStore.cs`. A locked file or denied delete can replace the
original serialization, verification, cancellation, or import exception.

**Recommendation:** preserve the primary exception, perform best-effort cleanup,
and report cleanup failure separately. Rollback failure should be explicit and
retain both exception contexts.

### M5 - Plugin loading eagerly builds every expensive quest projection

After opening the Mutagen plugin, the reader builds the complete dialogue audit,
relationship counts, topology, narrative projection, and script map for every
quest (`src/NarrativeWorkbench.Bethesda.Skyrim/MutagenSkyrimQuestReader.cs:92`).
Topology/projection helpers have no cancellation token; cancellation is checked
only between quests.

This front-loads memory and CPU for quests the user may never select and reduces
cancellation responsiveness on dialogue-heavy plugins.

**Recommendation:** retain a read-only loaded-session/cache boundary and map
details per selected quest once, or split lightweight quest enumeration from
on-demand topology/projection construction. Keep deterministic caching so quest
switching does not reparse records.

### M6 - Draft-catalog diagnostics accumulate duplicates

Every draft catalog refresh appends its diagnostics to `_referenceDiagnostics`
(`src/NarrativeWorkbench.App.Wpf/MainWindow.xaml.cs:1076`). Repeated saves and
refreshes can reproduce the same messages indefinitely.

**Recommendation:** track diagnostics by source/category and replace the draft
catalog slice, or deduplicate by severity/code/source/message.

### M7 - Papyrus source decoding assumes UTF-8 even without a BOM

`SkyrimPapyrusSourceResolver` uses a BOM-aware `StreamReader` whose fallback is
UTF-8 (`src/NarrativeWorkbench.Bethesda.Skyrim/SkyrimPapyrusSourceResolver.cs:177`).
Legacy `.psc` files encoded as Windows-1252/ANSI can be decoded with replacement
characters while being reported as UTF-8.

**Recommendation:** use strict UTF-8 decoding, then an explicit documented
legacy fallback or user-selected encoding. Preserve the detected encoding in
the editable source contract. Continue treating BSA-only source as unavailable.

### M8 - NWREF verification and validation have cross-field gaps

The builder's reopen verification compares header metadata, actor records, and
declared masters, but not the generated identity sequence
(`src/NarrativeWorkbench.ReferenceBuilder/ReferenceBuildService.cs:183`).
`NwrefValidator` requires nonblank per-record plugin names but does not require
them to agree with the header or matching actor entry
(`src/NarrativeWorkbench.ReferenceFormat/NwrefValidator.cs:43`).

**Recommendation:** compare `actual.Identities` with the expected deterministic
sequence and validate plugin identity consistency across header, identity, and
actor records. Add malformed generated-fixture tests.

### M9 - Concurrent reference-library refreshes can publish stale results

`ReferenceLibrary.RefreshAsync` allows overlapping loads; whichever operation
finishes last assigns `Current`, even if it began first with older inputs
(`src/NarrativeWorkbench.ReferenceFormat/ReferenceLibrary.cs:47` and `:157`).

**Recommendation:** serialize refreshes or use a monotonically increasing
request generation so only the newest request may publish `Current`.

### M10 - Initial reference-library failure is silently discarded

`MainWindow_Loaded` catches every exception, clears the context, and updates the
status without retaining a diagnostic (`src/NarrativeWorkbench.App.Wpf/MainWindow.xaml.cs:103`).
This makes startup cache/path faults difficult to distinguish from an empty
library.

**Recommendation:** keep startup nonfatal, but add a contextual diagnostic and
log the exception type/message.

### M11 - .NET 9 is near the end of its support window

All projects target `net9.0`/`net9.0-windows`. .NET 9 remains supported in its
maintenance phase through November 10, 2026, while .NET 10 LTS is supported
through November 2028. This machine does not currently have a .NET 10 SDK.

**Recommendation:** install .NET 10, retarget the complete solution together,
and run platform/UI smoke checks. Do this before .NET 9 support ends, but do not
mix the retarget with 3B1 behavior changes. Source:
https://dotnet.microsoft.com/en-us/platform/support/policy

## Lower-Priority Cleanup

### L1 - Avalonia depends on transitive project references

`NarrativeWorkbench.App.Avalonia` directly uses Authoring, PluginBench, and
ReferenceFormat types but references them only through the Skyrim adapter.
Declare direct project references for direct compile-time dependencies or move
the used contracts behind a deliberate frontend-neutral facade.

### L2 - The WPF graph file retains a second, inactive layout engine

`NarrativeGraphLayout` delegates active layout to `NarrativeWorkbench.GraphLayout`,
but approximately 460 lines of the prior flow/compact/SCC implementation remain
private and unused (`src/NarrativeWorkbench.App.Wpf/NarrativeGraphViewData.cs:3451`).
Remove it after shared-layout parity tests cover the intended behavior.

### L3 - PluginSdk is an empty architectural promise

`NarrativeWorkbench.PluginSdk` has no source contracts, while frontends still
reference the concrete Skyrim adapter. This is not a current runtime defect,
but it does not yet provide the adapter separation implied by the project name.
Define only the contracts the host genuinely needs when multi-game adapter work
begins; until then, avoid adding placeholder abstractions.

### L4 - PluginBench project lookup will scale with every stored project

`FindForPluginAsync` scans manifests recursively and opens projects to compare
fingerprints. Entering Edit mode will become increasingly expensive as the
workspace grows. A small manifest index keyed by adapter, original path, and
hash would avoid repeated full validation while still reopening the chosen
project through the authoritative validator.

### L5 - Layout movement and semantic modification share one change flag

Moving an unchanged source node sets its `ChangeState` to `Modified`
(`src/NarrativeWorkbench.Authoring/AuthoringContracts.cs:464`). Tests currently
codify this behavior, so it is intentional, but automatic relayout can make a
large source graph appear semantically modified. Before export exists, separate
layout-dirty state from authored-record changes so an exporter never mistakes a
position change for a Bethesda override.

### L6 - Several read-only contracts retain caller-owned collections

Some positional result records expose `IReadOnlyList`/dictionary interfaces
without defensive copies. Most current producers pass arrays, so practical risk
is low, but public contracts should either clone once or document ownership.

## Positive Findings

- Core remains engine-neutral; no Mutagen, WPF, Avalonia, Nodify, FormKey, or
  Bethesda record types were found in `NarrativeWorkbench.Core`.
- Plugin and NWREF workflows consistently avoid writing to selected source
  plugins. PluginBench separates Source, Drafts, and Output paths.
- No sync-over-async (`.Result`/`.Wait`), forced garbage collections, thread
  sleeps, current-working-directory dependencies, or warning suppressions were
  found in production source.
- Broad exception handling is generally confined to UI/application boundaries
  and usually preserves contextual messages. The startup exception in M10 is
  the notable exception.
- Nullable reference types and implicit usings are enabled throughout, and the
  warnings-as-errors build is clean.
- Test coverage is substantial for the adapter and both frontends, though H1
  and H2 show that cross-feature integration tests remain important.

## Recommended Correction Order

1. Fix H1 and add the new-quest-with-connections validation regression test.
2. Fix H2 and prove Edit Mode always uses the verified PluginBench baseline.
3. Make draft verification complete (M1) before expanding the v6 authoring
   schema further.
4. Resolve cast/role consistency and enforce session Edit mode (M2-M3) before
   3B1 creates new cast/alias state.
5. Address diagnostic/exception integrity (M4, M6, M10).
6. Separate lightweight plugin listing from expensive projections (M5).
7. Harden Papyrus and NWREF data boundaries (M7-M9).
8. Schedule the .NET 10 retarget and lower-priority cleanup as contained work,
   not as part of the authoring milestone.
