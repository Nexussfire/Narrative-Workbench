# Stage Narrative Summary

The Stage Narrative Summary is a read-only interpretation of the topology and
narrative projection already loaded for the selected quest. Its dedicated tab
appears after Script Map. Select a stage there or in the Narrative Graph toolbar
to build its summary on demand. The plugin is not reparsed and neither the
source projection nor an authoring draft is changed.

The Quest tab's stage grid is synchronized with both stage selectors. Selecting
a stage there updates the active graph filter and summary; double-clicking the
stage opens the Stage Summary tab. Selecting a stage in either dropdown also
selects and scrolls to the matching Quest-stage row.

## Structure

- **Enters** reports structured evidence that places the quest in the selected
  stage. When no transition is mapped, it says that the entry cause is not
  proven.
- **Active** reports exact-stage and stage-range condition gates. Dialogue that
  is only adjacent to gated content is listed separately as stage-independent
  related context.
- **Leaves / Outcomes** reports dialogue continuation, terminal paths, topic
  links, scene transitions, unresolved continuations, and explicit structured
  stage transitions. A graph edge is never treated as a stage change by itself.

Items retain local branch/topic/path context and the existing ordering evidence.
An unproven response order remains explicitly unproven; the summary does not
construct a global quest sequence.

## Associations And Confidence

Stage associations are explicit: `RequiresExactStage`, `RequiresStageRange`,
`EntersStage`, `LeavesStage`, `SetsStage`, `CompletesStage`,
`ActiveWhileStage`, `ReferencesStage`, `StageIndependent`, `Ambiguous`, and
`Unresolved`.

Confidence is retained as `Proven`, `StronglyDerived`, `Partial`, `Ambiguous`,
or `Unresolved`. Evidence is available on each item. Conditions use the Unified
Condition Library for their primary human-readable title and meaning; the raw
engine expression remains available through the Source Inspector.

Multiple stage predicates owned by the same condition gate are evaluated
together. For example, `GetStage >= 10` plus `GetStage < 30` is active only for
mapped stages inside that interval. CTDA OR flags are retained and presented as
ambiguous when they prevent a definitive stage-ownership claim.

## Dialogue Purpose

Purpose is classified only from structured source metadata and relationships:
quest opening, greeting, player-initiated topic, banter/miscellaneous, blocking
topic, return topic, scene dialogue, turn-in dialogue, completion dialogue,
ambient/conditional topic, or unknown/unclassified. Topic subtype/category,
branch flags/category, and explicit link or scene relationships are valid
evidence. Display text alone is not.

## Stage 0 And External Links

Stage 0 is a numeric/default quest state. The summary does not call it the quest
start without a structured start or transition source. Cross-quest stage checks
retain their external quest identity and are not presented as ownership by the
selected quest. Missing external records remain unresolved; no load-order or
conflict analysis is performed.

## Navigation

Double-clicking an item with graph evidence selects and centers that node and
opens Inspector Details. Summary navigation, scrolling, and collapsing do not
dirty an authoring draft. Selecting another stage resets the summary scroll and
reuses a cached summary for stages already visited during the loaded session.

## Current Limits

- Only selected-plugin topology is summarized; master-only and winning override
  relationships are not traversed.
- SetStage calls embedded in Papyrus are not interpreted.
- Objective and journal relationships appear only when structured topology data
  exists; current Skyrim extraction does not yet project all such data.
- Quest completion/failure, cross-quest actions, and script-caused transitions
  remain unknown when no structured metadata is available.
- The feature does not author stages, dialogue, scenes, scripts, or plugins.
