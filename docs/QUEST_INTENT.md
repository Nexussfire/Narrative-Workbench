# Quest Intent (Authoring 3B2)

Quest Intent is Narrative Workbench's engine-neutral outline for a draft-new
quest. It remains meaningful without a Skyrim export plan or generated plugin.

## Model

- `QuestIntentMetadata` records premise, purpose, primary goal, synopsis,
  player motivation, and author notes.
- Cast members retain actor identity separately from narrative alignment,
  narrative roles, binding requirements, and optional alias plans.
- `StoryBeatId` identifies a narrative event permanently. A story beat is not a
  Skyrim quest stage and has no numeric stage index.
- Story-beat progression is explicit through `Precedes`, `BranchesTo`,
  `AlternativeTo`, `OptionalFrom`, and `ConvergesAt` relationships. Display
  order does not imply progression.
- Objective, journal, narrative-requirement, required-binding, and possible-
  outcome entities all retain stable authoring IDs.

## Progress State

- `Planned`: part of the intended outline.
- `Optional`: skippable without invalidating the main outline.
- `Terminal`: intended narrative endpoint.
- `Deprecated`: identity retained, but no longer intended for the outline.

These values are authoring classifications. They do not indicate whether a
Skyrim quest is running or complete.

## WPF Workflow

Open a draft-new quest in a verified PluginBench project and select **Quest
Intent**. Enter Edit Mode to edit the overview, cast alignment and roles, and
possible outcome placeholders. Story beats, progression relationships,
objectives, journal intentions, and narrative requirements are edited in the
dedicated **Quest Progress** tab. Both views manipulate the same authoring
document and save through the existing `.nwdraft` workflow.

Imported Skyrim stages are not converted into StoryBeats. Source-backed quest
intent editing remains deferred until a later milestone can preserve imported
evidence without inventing author intent.

## No Engine State

3B2 does not allocate Skyrim stage indices, numeric alias IDs, EditorIDs, or
FormKeys. It creates no QUST, DIAL, INFO, CTDA, SCEN, VMAD, or Papyrus content.
Dialogue availability and flow begin in 3B3; rewards, consequences, and quest
chaining begin in 3B4.
