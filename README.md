# Narrative Workbench

Narrative Workbench is an early-alpha Windows desktop application for inspecting
and authoring engine-neutral RPG quest and dialogue content. Its current engine
adapter targets Skyrim Special Edition plugins through Mutagen.

The supported alpha application is the WPF frontend. The solution also contains
Avalonia experiments and reference-builder frontends, but WPF is the acceptance
target for authoring and Narrative Graph work.

Narrative Workbench is not currently a plugin editor or plugin exporter. It can
read Skyrim plugin evidence and create Workbench-owned drafts, but it cannot
write an ESP, ESL, or ESM.

## Alpha status

This repository represents active development rather than a stable release.
Current priorities are:

- trustworthy source interpretation;
- safe PluginBench authoring;
- clear dialogue and quest visualization;
- stable View/Edit transitions;
- usable dense-graph navigation;
- Papyrus source intelligence through Scribe;
- explicit diagnostics for unresolved, partial, and unsupported evidence.

The current solution test baseline is **843 passing tests**. Automated tests do
not replace manual validation against legally obtained Skyrim plugins, large
dialogue quests, localized content, display scaling, and interrupted workflows.

## What Narrative Workbench can do

### Inspect Skyrim quest content

- Open an explicitly selected `.esm`, `.esp`, or `.esl` without modifying it.
- Inspect quests, aliases, stages, journal entries, objectives, dialogue
  branches, topics, INFO records, conditions, scenes, VMAD attachments, and
  source relationships present in the selected plugin.
- Preserve source identities, source order, ownership, localization status, and
  incomplete or external references.
- Search quests and inspect topology, dialogue, progress, scripts, conditions,
  actors, and diagnostics.
- Distinguish proven source relationships from inferred, ambiguous, partial,
  unresolved, unsupported, or unavailable evidence.

Narrative Workbench does not silently construct a load order or claim winning
override context. Masters may be available to Mutagen for parsing, but the
normal inspection projection is scoped conservatively to the selected plugin
and explicitly loaded reference context.

### Understand dialogue in Narrative Graph

Narrative Graph projects source and authored dialogue into a narrative-facing
view containing:

- Dialogue Entry nodes for DIAL/topic context;
- one authoritative NPC Response node per INFO, with ordered response lines;
- Dialogue Menu and Player Choice relationships;
- condition gates attached to the content they gate;
- proven continuations, convergence, returns, reoffers, loops, and terminals;
- scene transitions and unresolved evidence where applicable;
- speaker identity, resolution evidence, and provenance.

`PreviousDialog` is treated as sibling-INFO candidate-order evidence. It affects
placement when valid but does not imply that every candidate executes. A
terminal is shown only when terminal behavior is proven; absence of a mapped
continuation remains unknown rather than becoming an invented ending.

Flow and Compact layouts use dialogue hierarchy, conversation evidence, stage
evidence, strongly connected components, and proven relationships to organize
dense quests. Cluster evidence influences placement but is transient: it does
not create authoring identities, duplicate nodes, or persist presentation
containers.

Large graphs use several performance protections:

- full logical node and connection identity is retained independently of WPF
  realization;
- detailed node templates are realized around the viewport with overscan;
- semantic zoom uses Detailed, Overview, and Extreme connection tiers;
- Extreme zoom retains a lightweight primary conversational flow skeleton;
- large Dialogue Menus virtualize visible choice rows;
- oversized choice stacks use stable route buckets without merging logical
  choices or connections;
- Fit Graph and the minimap use complete logical bounds.

Choice Stacks are enabled by default. Stacked choices remain authoritative and
selectable through their menu rows without consuming invisible layout geometry.
They can be expanded into ordinary graph nodes when closer structural inspection
is useful.

### Preview limited dialogue state

Narrative Preview can evaluate a limited set of recognized condition evidence
against an explicitly configured, transient Preview State. Results remain
explicitly classified as True, False, Unknown, Unsupported, or
Runtime-dependent.

Preview does not execute Papyrus, simulate the Skyrim runtime, advance scenes,
or persist hypothetical state. A preview result is guidance, not proof of game
execution.

### Author safely in PluginBench

Directly opened plugins remain read-only. Authoring is enabled only for an
eligible PluginBench project created through an explicit import or new-project
workflow.

PluginBench stores projects under:

```text
<Documents>/Narrative Workbench/SkyrimSE/PluginBench/
```

The root can be overridden with `NARRATIVE_WORKBENCH_DATA_ROOT`.

A project separates:

```text
Source/       immutable copied and fingerprinted baseline
Drafts/       Workbench authoring documents and Scribe workspace
Output/       reserved for future output; currently unused
project.json  project identity and verified source metadata
```

Import copies the selected source through read-only input, verifies its SHA-256
fingerprint, and marks the baseline read-only. Neither the original plugin nor
the PluginBench baseline is an authoring target.

Within an eligible project, WPF Edit Mode supports the current engine-neutral
authoring surface, including:

- draft-new quests with permanent authoring identity and editable AuthoringKey;
- source-backed draft overlays;
- dialogue entries, NPC responses, dialogue menus, player choices, condition
  gates, and terminals;
- dialogue text, notes, supported lifecycle settings, choice ordering, reoffer
  behavior, availability, and reset intent;
- supported condition definitions and typed parameters;
- draft-owned connections and graph placement;
- manual Narrative Flow conversations;
- Guided Narrative Flow over the same authoring contracts;
- Quest Intent, cast, roles, story beats, objective intent, journal intent,
  requirements, scene intent, action intent, and possible outcomes where the
  current UI exposes them;
- identity-preserving undo and redo;
- source-backed modification and revert where ownership is proven and the
  authoring capability is supported.

Shared, ambiguous, external, malformed, unsupported, or incompletely owned
source structures remain readable but may be locked from editing. The Inspector
reports why rather than silently discarding them.

### Persist Workbench drafts

Authoring changes are stored in `.nwdraft` schema version 13. Drafts use
deterministic UTF-8 JSON and atomic replacement. They retain permanent authoring
IDs, source association and fingerprints, source-backed overlays, draft-new
content, graph positions, viewport state, minimap preference, and relevant
workspace state.

Older supported drafts migrate in memory. Missing or changed source context is
reported explicitly; draft-new content and orphaned source links are preserved
rather than silently reassigned.

Command history is session-only. Undo/redo history is not persisted across an
application restart.

See [Authoring](docs/AUTHORING.md) and
[PluginBench](docs/PLUGINBENCH.md) for the detailed safety model.

### Inspect and author supported conditions

The Skyrim adapter owns CTDA interpretation. Conditions preserve their original
function, grouping, comparison, run-on form, parameters, identity, and raw source
evidence.

The authoring library is deliberately conservative:

- recognized and verified definitions can be explained and, where fully
  resolved, modified in a draft;
- typed Skyrim CTDAs without a verified authoring definition remain readable
  and source-preserved;
- unresolved required identities remain blocked for that specific reason;
- genuinely unknown data remains distinct from recognized-but-read-only data;
- Mutagen wrapper or CLR type names are not intended to become normal
  author-facing condition text.

One non-authorable member continues to lock its complete flat Boolean group so
editing cannot accidentally alter the meaning of a partially understood group.
Nested authored Boolean condition trees and arbitrary CTDA authoring are not
available.

See [Conditions](docs/CONDITIONS.md).

### Resolve actors and speaker evidence

NPC Connections and the Plugin Persistent NPC index provide local quest context.
NWREF provides broader record, actor, alias, and placed-reference identity
context. Speaker resolution preserves the evidence path and reports Resolved,
Ambiguous, Unresolved, or Pending rather than selecting a recognizable actor by
name.

Deterministic INFO, CTDA, alias-fill, and placed-reference evidence takes
precedence over contextual candidate lists. Multiple evidence paths that resolve
to the same canonical actor identity are collapsed; ambiguity is retained only
when distinct plausible identities remain.

### Use NWREF reference context

The standalone NWREF Builder creates fingerprinted `.nwref` identity caches
from user-selected plugins. Workbench can use valid caches for labels, source
identity, actor search, placed references, and selected cross-plugin resolution.

NWREF distinguishes missing, stale, corrupt, unsupported, duplicate,
source-unavailable, unresolved, and absent states. It does not contain full quest
topology, dialogue flow, conditions, or winning-override information.

See [NWREF](docs/NWREF.md), [Actor Index](docs/NWREF_ACTOR_INDEX.md), and
[Reference Context](docs/REFERENCE_CONTEXT.md).

### Inspect Papyrus and VMAD evidence

Script Map displays structural VMAD attachment relationships for quests, INFOs,
aliases, scenes, phases, scripts, and fragments. Resolved loose `.psc` sources
can be opened in the read-only source viewer with lossless tokenization,
declarations, calls, fragment matching, diagnostics, and source-span navigation.

Papyrus analysis distinguishes local, inherited, catalog-resolved, ambiguous,
unresolved, extender-dependent, and catalog-unavailable evidence. It does not
claim runtime execution order from lexical source structure.

Only loose `.psc` discovery is supported. BSA-contained sources must be legally
extracted by the user outside Workbench. Compiled `.pex` files are not
decompiled.

See [Papyrus Source Analysis](docs/PAPYRUS_SOURCE_ANALYSIS.md) and
[NWMap](docs/NWMAP.md).

### Write scratch Papyrus in Scribe

Scribe is a WPF PluginBench workspace for new Skyrim Special Edition `.psc`
scripts. It provides:

- AvalonEdit syntax highlighting and configurable editor typography;
- manual atomic saves plus separate crash-recovery content;
- script creation, rename, delete, open, Save, and Save All;
- declared `Scriptname` and filename synchronization with collision checks;
- tolerant parsing and versioned diagnostics;
- lexical, state, script, import, inheritance, receiver, array, and callable
  intelligence where evidence is available;
- completion, signature help, curated snippets, hover/documentation evidence,
  and observed non-authoritative examples;
- owner-aware callable diagnostics and safe qualification actions when exact
  catalog evidence proves a global owner;
- explicit partial, ambiguous, extender-dependent, and unavailable intelligence
  states;
- optional user-triggered verification through a user-configured Creation Kit
  `PapyrusCompiler.exe`.

Scribe files are stored under the active PluginBench project's
`Drafts/Scribe/` workspace and are not part of `.nwdraft`. Compiler verification
stages the current in-memory text inside PluginBench, captures diagnostics, and
removes generated `.pex` and staging artifacts. It never writes to Skyrim's Data
directory.

Scribe is not a complete replacement for the Creation Kit compiler. Internal
analysis is advisory; explicit compiler verification remains the compatibility
authority when configured.

## What Narrative Workbench cannot do yet

| Capability | Current status |
|---|---|
| Write or publish an ESP, ESL, or ESM | Not implemented |
| Generate or mutate QUST, ALIAS, DIAL, INFO, CTDA, SCEN, or VMAD records | Not implemented |
| Allocate FormKeys, stage indices, or numeric Skyrim alias IDs | Not implemented |
| Deploy content into Skyrim's Data directory | Not permitted by normal workflows |
| Build an active load order or resolve winning overrides | Not implemented |
| Discover every game installation automatically | Not implemented |
| Rebase arbitrary source-plugin changes into an existing draft | Limited; source drift remains explicit |
| Interpret or execute arbitrary Papyrus behavior | Not implemented |
| Decompile `.pex` bytecode | Not implemented |
| Search or extract BSA archives | Not implemented |
| Build complete Creation Kit scenes, packages, or world setup | Not implemented |
| Infer narrative intent from record proximity, EditorID similarity, or recognizable NPC names | Deliberately prohibited |
| Author arbitrary or incompletely verified CTDA functions | Deliberately read-only |
| Persist undo/redo command history across restarts | Not implemented |
| Guarantee Avalonia parity with the WPF authoring application | Not an alpha target |

An unavailable Skyrim representation does not invalidate an otherwise coherent
engine-neutral authoring document. Authoring validity, adapter capability, and
future export validation remain separate layers.

## First alpha workflow

### Read-only inspection

1. Run the WPF application.
2. Select a Skyrim Special Edition plugin you are legally permitted to inspect.
3. Select the matching game Data directory so masters and localized strings can
   be resolved where available.
4. Load the plugin.
5. Select a quest and inspect Quest, Progress, Topology, Dialogue Audit,
   Narrative Graph, Script Map, and Stage Summary.

This path does not enable Edit Mode and does not write to the selected plugin.

### Protected authoring

1. Use **File > Import Plugin to PluginBench** or the supported new-project
   workflow.
2. Wait for baseline copying and fingerprint verification to finish.
3. Open the resulting PluginBench project.
4. Select a quest and enter Edit Mode once.
5. Modify supported draft fields or create draft-owned content.
6. Save the `.nwdraft`, close it, and reopen it to validate persistence.

All authoring changes remain Workbench-owned. The `Output` directory is reserved
but unused.

## Build from source

### Requirements

- Windows for the supported WPF application;
- .NET 10 SDK `10.0.302` or a compatible later feature band;
- legally obtained Skyrim Special Edition plugins for manual inspection;
- optional loose Papyrus source and Creation Kit compiler inputs supplied by the
  user.

Linux and macOS manual verification of the Avalonia applications is incomplete.

### Restore

```powershell
dotnet restore NarrativeWorkbench.sln
```

### Build

```powershell
dotnet build NarrativeWorkbench.sln --no-restore
```

### Test

```powershell
dotnet test NarrativeWorkbench.sln --no-build
```

### Run the supported WPF application

```powershell
dotnet run --project src/NarrativeWorkbench.App.Wpf/NarrativeWorkbench.App.Wpf.csproj
```

### Run the WPF NWREF Builder

Normally use **NWREF Builder** from the main Workbench UI. During development:

```powershell
dotnet run --project src/NarrativeWorkbench.ReferenceBuilder.Wpf/NarrativeWorkbench.ReferenceBuilder.Wpf.csproj
```

Set `NARRATIVE_WORKBENCH_REFERENCE_BUILDER` to an explicit builder executable
when using a custom deployment layout.

## Alpha feedback

Useful reports include:

- exact reproduction steps and the operation that was running;
- Windows version and display scaling;
- source inspection versus PluginBench authoring;
- approximate quest, graph-node, connection, or choice counts;
- expected and actual behavior;
- relevant Workbench diagnostics and a screenshot;
- whether the problem persists after closing and reopening the project.

Do not attach Bethesda masters, game assets, or third-party plugins that you do
not have permission to redistribute. Remove personal filesystem paths and
private dialogue or Papyrus content before posting diagnostics publicly.

High-value manual alpha scenarios include:

- first launch with no saved settings;
- View/Edit transitions across several quests;
- save, close, reopen, source drift, and missing-source recovery;
- localized plugins with and without matching string files;
- unresolved masters and reference context;
- large quests with 50 to 500+ dialogue participants;
- oversized Dialogue Menus with hundreds of choices;
- Scribe recovery, rename, completion, and optional compiler verification;
- 125%, 150%, and 200% Windows display scaling.

## Known limitations

- Only Skyrim Special Edition plugin structure is currently supported.
- Projection is conservative and does not provide full winning-override or
  inherited-master topology.
- Cross-plugin identities may be labeled through NWREF without providing the
  referenced plugin's complete topology.
- Localized text requires the matching string resources.
- Some Skyrim conditions are readable but intentionally not authorable until
  their parameter and semantic definitions are independently verified.
- Scene information is useful for narrative inspection but does not replace
  Creation Kit spatial, package, and world setup.
- Large NWREF caches currently require GZip decompression and JSON
  materialization during a session and may consume substantial memory.
- Loose Papyrus source is supported; BSA discovery and `.pex` decompilation are
  not.
- The test suite does not contain redistributed Bethesda binary fixtures, so
  real-plugin parsing remains a manual integration concern.
- Only the dark WPF theme is currently implemented.
- Source-backed connection deletion and complex rebasing remain limited.
- Final Skyrim export planning, record construction, validation, and publishing
  are separate future milestones.

## Architecture and safety invariants

- Engine-neutral authoring identities are permanent and export-independent.
- Skyrim, Bethesda, Mutagen, FormKey, CTDA, VMAD, and plugin-record concepts
  remain adapter-owned.
- Source plugins and PluginBench baselines are immutable.
- Authoring changes persist only in Workbench-owned storage.
- Guided and graph editing use the same authoring contracts.
- Undo/redo restores captured IDs and never recreates identities.
- Unknown, partial, unresolved, unsupported, and runtime-dependent evidence
  remains explicit.
- No workflow fabricates engine state merely to make authoring appear complete.

See [AGENTS.md](AGENTS.md) for the full architecture and contribution rules.

## Documentation map

- [Authoring and draft persistence](docs/AUTHORING.md)
- [PluginBench protected workspaces](docs/PLUGINBENCH.md)
- [Narrative Flow](docs/NARRATIVE_FLOW.md)
- [Dialogue interpretation](docs/DIALOGUE_INTERPRETATION.md)
- [Dialogue menus and preview](docs/DIALOGUE_MENUS.md)
- [Typed dialogue relationships](docs/TYPED_DIALOGUE_RELATIONSHIPS.md)
- [Topic/INFO capability boundaries](docs/TOPIC_INFO_CAPABILITIES.md)
- [Conditions](docs/CONDITIONS.md)
- [Inspector](docs/INSPECTOR.md)
- [Quest Intent](docs/QUEST_INTENT.md)
- [Quest Progress](docs/QUEST_PROGRESS.md)
- [Stage Narrative Summary](docs/STAGE_NARRATIVE_SUMMARY.md)
- [Papyrus source analysis](docs/PAPYRUS_SOURCE_ANALYSIS.md)
- [Papyrus documentation harvester](docs/PAPYRUS_DOCUMENTATION_HARVESTER.md)
- [NWREF](docs/NWREF.md)
- [NWREF actor index](docs/NWREF_ACTOR_INDEX.md)
- [Reference context](docs/REFERENCE_CONTEXT.md)
- [NWMap](docs/NWMAP.md)

## Licensing status

Repository licensing is being separated by component. Mutagen-integrated code
must satisfy the applicable GPLv3 requirements. Nodify is distributed under its
MIT license, and other third-party dependencies and data retain their respective
terms. Project-owned code that is not governed by those obligations will be
covered by the separate license selected for the repository.

The eventual `LICENSE` and third-party notice files are authoritative. Do not
interpret this summary as a complete license grant or third-party attribution
inventory.
