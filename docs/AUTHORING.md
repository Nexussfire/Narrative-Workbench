# Narrative Workbench Authoring

## Quest Intent (3B2)

Draft-new PluginBench quests support an export-independent Quest Intent
outline: premise and goals, cast alignment and roles, stable story beats,
explicit progression, objective and journal intent, narrative requirements,
required bindings, and possible outcomes. See [QUEST_INTENT.md](QUEST_INTENT.md).

Story beats are not Skyrim stage numbers. All 3B2 identities survive rename,
reorder, undo/redo, and `.nwdraft` save/reopen without creating engine records.

## Current scope

The current authoring layer provides a safe dialogue-creation vertical slice
inside a
Workbench draft. Imported Skyrim topology and narrative projections remain
immutable. Every edit is applied to an engine-neutral
`NarrativeAuthoringDocument`; ESP, ESM, and ESL files are never written.

## 3B1 new quest entry

Narrative Workbench can originate an empty, engine-neutral quest in a verified
PluginBench project. Its identity is split deliberately:

- `AuthoringQuestId` is an immutable GUID used by Workbench references.
- `AuthoringKey` is a trimmed, human-readable key unique within the project.
- Actor Search is the explicit actor picker for new content. Its current
  selection is retained in the main toolbar and can be changed from the New
  Quest dialog; Plugin Persistent NPCs remains a read-only participation index
  populated independently of whether its collapsible panel is open.
- A selected actor may be included as the initial cast member with a role and,
  where required, a compatible alias plan. Unresolved identities cannot be
  used as authored participants.
  Comparison is ordinal and case-insensitive.
- `DisplayTitle` is optional and need not be unique.
- a future Skyrim EditorID is adapter/export-plan data and is not present.

Creation optionally adds a selected actor as a distinct cast member, gives that
cast member an initial narrative role, and creates a draft alias plan only when
requested for a role that needs a binding. Actor identity, cast identity, role
identity, and alias identity remain separate.

Creation is one project transaction. Cancellation and validation failure add
nothing. Undo removes the complete aggregate; redo restores the captured
aggregate with the original `AuthoringQuestId`, `NarrativeCastMemberId`,
`NarrativeRoleId`, and `AuthoringAliasId`. Redo never reruns ID generation.
Project transaction history is not persisted across application restart.

Legacy v8 draft-new documents that predate `AuthoringKey` migrate in memory to
the deterministic key `DraftQuest_<first eight quest-ID characters>`. Duplicate
migrated keys are diagnosed by the project catalog. A current v13 draft-new
document missing its key is corrupt and is not repaired silently.

A new quest initially has no dialogue, conditions, scenes, VMAD, Skyrim stage
indices, or Bethesda records. Quest Intent may subsequently add engine-neutral
story beats, objectives, journal intentions, requirements, bindings, and
outcome placeholders; none of these fabricate engine records.

Supported draft-created nodes are:

- Dialogue Entry
- NPC Response
- Player Choice
- Condition
- Terminal

Quest Stage, Scene, and arbitrary Script / Fragment node creation are visible
but disabled. Existing source-backed Papyrus text may be revised through the
Script Map when a valid PluginBench project is active. Unresolved is
diagnostic-only.

## Open Draft

Use **File > Open Draft** or `Ctrl+O`. Workbench validates the `.nwdraft`,
locates its saved source plugin, loads the exact source quest, rebuilds the
immutable projection, and attaches the saved authoring document by stable
projection identity. Selection, positions, viewport, minimap, mode, source
links, and the draft path are restored.

When the saved source path is unavailable, Workbench asks the user to locate
the exact plugin filename. A different plugin or quest is rejected. If the
source fingerprint changed, the user may cancel, inspect the draft read-only,
or explicitly attempt identity-based attachment. Missing source projection
nodes remain marked as orphaned source links; draft-created content is retained.
No automatic rebasing is attempted.

Supported legacy drafts are migrated in memory to format version 13.
Unsupported future versions and corrupt or truncated files are rejected with
contextual errors.

## Script source edits

The Script Map is a Skyrim-owned VMAD attachment view rather than a narrative
execution graph. It maps script and fragment ownership but does not infer
Papyrus calls or behavior. Double-clicking a source-backed script or fragment
opens the matching `.psc`; fragment selection navigates to its named function
when possible.

Source lookup currently requires loose, unpackaged `.psc` files. Workbench
does not inspect or extract plugin-associated `.bsa` archives. If an archive
contains the matching `.psc`, it must currently be extracted separately and
selected explicitly. If the archive contains only compiled `.pex` bytecode,
extraction does not provide editable source; Workbench does not decompile it.

Opening a resolved `.psc` starts read-only syntax and catalog analysis without
blocking initial source display. The source window exposes declarations, calls,
fragment matches, resolution state, diagnostics, and exact source navigation.
For a PluginBench script edit, analysis uses the displayed draft text and labels
it as draft evidence. Analysis is session-only and never changes the draft
schema or source file. See [PAPYRUS_SOURCE_ANALYSIS.md](PAPYRUS_SOURCE_ANALYSIS.md).

Directly opened plugins permit source viewing only. A valid PluginBench
project and Edit Mode are required to save changed text. Script edits remain
inside `.nwdraft` format 13 with the source path, encoding, and original SHA-256.
The source `.psc` is never overwritten. Source-hash drift disables further
editing until it can be reconciled safely.

## Creation and editing

Enter Edit Mode and select a tool from the creation palette. Click empty graph
space to place one node; placement then returns to Select. `Escape` cancels
placement or a pending connection.

New nodes have Workbench-owned IDs, a `NEW` badge, no source projection ID,
stable default pins, deterministic default titles, and persisted positions.
NPC Response and Player Choice expose dialogue text. Supported nodes also
expose a title override and author note; Terminal exposes Unspecified, End
Dialogue, and Return / Exit kinds.

In a valid PluginBench project, imported NPC Response and Player Choice nodes
are immediately editable in Edit Mode. Dialogue text, title override, and
author note changes remain Workbench-draft data; the source projection identity,
original values, immutable PluginBench baseline, and original plugin are
retained. **Revert Draft Changes** restores the imported values without
relocking the dialogue node. Fully recognized imported conditions may use
**Modify in Draft**. Partial, unsupported, and ambiguous imported conditions
remain read-only. Source connections and engine metadata remain protected.

## Inspector workflow

The Narrative Graph Inspector uses **Details**, **Draft**, and **Source** tabs.
Details presents narrative meaning and complete dialogue. Draft presents only
fields supported by the active Workbench authoring document. Source retains
exact imported identities, expressions, raw context, scripts, and diagnostics.

The fixed header keeps ownership, semantic support, validation severity, and
applicable Modify/Revert/Delete actions visible while the body scrolls. New and
modified draft nodes open Draft by default; unchanged source nodes open
Details. **Modify in Draft** opens Draft automatically. Original and draft
values appear together only after a source-backed field changes.

Field validation appears next to condition parameters. Selecting a validation
issue navigates to its Draft field; source diagnostics navigate to Source where
the existing diagnostic identifies a graph node. See
[INSPECTOR.md](INSPECTOR.md) for complete behavior and keyboard shortcuts.

## Conditions

Condition authoring uses the definition-driven Unified Condition Library.
There is no free-form function name or raw parameter blob. The Inspector
supports category browsing, function/name/keyword search, ordered typed fields,
run-on target, comparison, live explanation, exact engine expression, support
state, and validation. See [CONDITIONS.md](CONDITIONS.md). Condition data
remains structured and draft-only; no CTDA record is generated.

## Connections

Nodify connectors are interactive only in Edit Mode. The centralized
`AuthoringGraphGrammar` enforces output-to-input direction, semantic pin
compatibility, no duplicate links, no self-links, no Terminal output, and no
Dialogue Entry input.

Pin grammar:

- Dialogue Entry: Start output, Conditions gate input
- NPC Response: Flow and Conditions inputs, Continue output
- Player Choice: Presented By and Conditions inputs, Selected Path output
- Condition: protected imported Flow pins plus an Applies To gate output
- Terminal: Flow input

New condition attachments use the distinct Gate connection kind and cannot use
Flow pins. Each target has one ordered flat `AllOf` or `AnyOf` group; nested
groups are not supported.

Draft-created connections can be removed from the selected node inspector.
Draft-created nodes can be deleted and take their draft connections with them.
Imported nodes and connections cannot be deleted.

Use the red **Delete Draft Node** action or press `Delete` while Narrative Graph
is in Edit Mode. Deletion remains undoable with `Ctrl+Z`. The **Confirm
deletion** checkbox controls the warning prompt and is remembered in local UI
settings. Confirmation remains enabled by default for new and legacy settings.

## Undo, redo, and validation

Undo and Redo are per authoring session. Toolbar commands and `Ctrl+Z` /
`Ctrl+Y` cover creation, deletion, field edits, source modification/revert,
connections, conditions, and movement. Text boxes retain local shortcut
precedence. Saving establishes a new clean marker; undoing to it clears dirty
state.

Validation returns structured severity, code, message, affected element ID,
and optional fix hint. Errors include blank dialogue, unreachable new nodes,
missing continuation, incomplete conditions, invalid/missing pins, missing
connection nodes, and entry nodes without outgoing flow. Warnings include
multiple entries, unused explicit fail paths, direct Choice-to-Terminal paths,
or source drift. Saving with errors requires explicit confirmation; warnings
do not block saving. Plugin export remains unavailable regardless of validation.

## NWDRAFT v13

`.nwdraft` is deterministic UTF-8 JSON written with `System.Text.Json`.
Version 12 persists:

- source adapter, plugin path/name/fingerprint, and quest identity
- source-backed and Workbench-owned nodes and connections
- dialogue text, title overrides, author notes, and original imported values
- structured condition presets and parameters
- terminal kind, pins, positions, source links, and change states
- validation records and workspace state
- optional PluginBench project ID, manifest path, and relative baseline path
- permanent quest, cast, role, and authoring-alias identities
- `AuthoringKey`, display title, origin, and import-audit evidence
- Quest Intent metadata, story beats and relationships, objectives, journal
  intentions, narrative requirements, required bindings, and outcomes

Writing uses a same-directory temporary file. The temporary and final documents
are reopened and verified before success is reported. Draft path validation
prevents targeting the source plugin.

Supported legacy versions migrate in memory. Pre-PluginBench drafts remain readable but
open read-only until their source is deliberately imported; Workbench never
silently rewrites a legacy draft or associates it with a project.

Typed dialogue entry roles, relationship kinds, condition-group preservation,
speaker evidence, and separate condition capability dimensions are described in
[Typed Dialogue Relationships](TYPED_DIALOGUE_RELATIONSHIPS.md). Those v8
contracts remain preserved by v11 while older simple graphs migrate
conservatively.

Version 11 added the engine-neutral Narrative Flow foundation. Conversation,
availability-predicate, dialogue-effect, action-intent, scene-intent, and reset-
trigger identities persist independently of any Skyrim export. Existing
`AuthoringNodeId` values remain unchanged. Version 10 migration creates a
conversation only for a source-backed branch root with immutable source
evidence; other nodes remain explicitly ungrouped rather than being guessed.
See [NARRATIVE_FLOW.md](NARRATIVE_FLOW.md).

## End-to-end workflow

### Blank plugin first quest

A valid PluginBench project does not need an existing QUST record before
authoring can begin. With a blank baseline, choose the main-toolbar **Edit**
button first. This establishes the verified PluginBench workspace even though
there is no selected quest or Narrative Graph. The graph-tab mode buttons are
secondary controls over the same workspace mode. Then choose **New Quest**, provide an
`AuthoringKey`, and optionally use **Actor Search** to select an actor from the
current plugin or a declared-master NWREF cache. The new quest immediately
becomes the active Quest Intent and Narrative Graph context.

The selected actor remains immutable source evidence. For a declared-master
participant, Workbench first offers an explicit source-context review. Accepting
the review opens that one source plugin from the selected Data directory,
inspects its quests asynchronously, and shows the matching read-only dialogue
projections. NWREF supplies the identity and source-plugin name; it does not
contain or reconstruct those quest trees. Cancelling or failing this review
creates no quest transaction.

The main toolbar shows **Actor Search (Selected)** while an actor selection is
retained. **Load Source Context** beside that selection opens the same review
without beginning New Quest; after successful review it becomes **View Source
Context** for the current loaded-plugin session.

Workbench then creates a new
`NarrativeCastMemberId`, `NarrativeRoleId`, and optional `AuthoringAliasId`
whose binding intent references that source identity. It does not copy the
actor, import the actor's source quests into the draft, or decide future Skyrim
master and override behavior. Missing reference context remains explicit.

### Existing quest dialogue workflow

1. Open a plugin and select a quest.
2. Enter Edit Mode.
3. Place a Player Choice and enter its text.
4. Place an NPC Response and enter its text.
5. Connect the choice to the response.
6. Place a Terminal and connect the response to it.
7. Run Validate.
8. Save the verified `.nwdraft`.
9. Close Workbench.
10. Reopen with **File > Open Draft**.

## Safety and limitations

- Original plugins, PluginBench baselines, and the Skyrim Data directory are
  never modified by authoring operations.
- Plugin export, FormKey allocation, Papyrus generation, and CTDA generation
  are not implemented.
- Quest Stage, Scene, arbitrary Script / Fragment creation, Papyrus
  compilation, VMAD mutation, and script export are deferred.
- BSA source discovery and extraction are deferred. Only loose `.psc` source
  files can currently be viewed or edited.
- Source-backed connection deletion and complex rebasing are deferred.
- The condition preset list is intentionally narrower than the read-only
  Narrative Dictionary.
- Command history is in memory and does not persist across restarts.
Version 12 persisted explicit conversation order. Version 13 adds permanent
dialogue-menu identity, ordered choice membership, reoffer policy, and explicit
menu return/transition relationships without replacing existing choice IDs.
Manual Narrative Flow editing
is available from the WPF Narrative Graph in Edit Mode through
`Conversations...`. Conversation metadata, ordered node membership, flat
`AllOf`/`AnyOf` availability, satisfaction declarations, typed dialogue
effects, action intents, and Scene intents are stored in the engine-neutral
draft. Node creation and membership are committed together, and undo/redo
restore captured identities.

Authoring 3B3C adds **Guided Flow...** beside the manual conversation tools.
It uses WHO / WHERE / WHEN-IF / HOW / PROGRESSION questions to prepare ordinary
authoring conversations and graph nodes. The final review commits once, Cancel
leaves the document and history unchanged, and undo/redo restore the prepared
permanent IDs. Existing cast is reused; Actor Search identities may become
draft-owned cast/binding intent only after the existing reference-context
safety checks. Guided results are immediately editable in the manual Narrative
Flow editor, Narrative Graph, and Inspector.

The guide stores no wizard document. `.nwdraft` v13 persists only the resulting
authoritative menus, nodes, relationships, and policies. Optional
action and Scene fields remain narrative intent: they do not create scripts,
VMAD, SCEN records, world setup, or export state.

Source-backed nodes remain immutable evidence. Ordinary, provably owned source
anchors may receive draft additions; shared, scene-owned, external, unresolved,
unknown, or orphaned source structures are not claimed by authored
conversations. Scene intents remain planning data and require later Creation
Kit completion where world or package setup is involved.
