# INFO and Scene Interpretation

Narrative Workbench builds one read-only dialogue audit while opening the
explicitly selected Skyrim plugin. The audit accounts for every INFO contained
in that plugin, including override identities whose FormKey originates in a
master. It does not construct a load order or traverse inherited master
records.

## INFO evidence

Each INFO retains independent evidence for:

- the containing DIAL record and its source-list position;
- quest, branch, Scene, shared, external, or absent ownership;
- explicit previous-INFO evidence;
- DIAL Topic Text, INFO Prompt, and spoken response text as separate fields;
- full INFO behavior flags, reset hours, favor level, major-record state, and
  deleted state;
- ordered response lines with localization, sound identity, response flags,
  notes, edits, and speaker/listener idle identities;
- every outgoing topic link as an unordered continuation set;
- WalkAway topics and shared ResponseData references as distinct proven
  relationships rather than ordinary flow order;
- explicit speaker identity or conservative condition-based speaker evidence;
- raw ordered condition grouping and Unified Condition Library support;
- the Goodbye flag separately from structural terminal shape;
- audio-output override identity and unresolved-reference state;
- VMAD script names, flags, typed property values, referenced identities,
  OnBegin/OnEnd fragment slots, filenames, and fragment identities without
  interpreting code;
- raw DATA and uninterpreted subrecord presence without claiming semantics;
- quest-local graph inclusion or the exact reason for exclusion;
- independent completeness for ownership, ordering, prompt, responses,
  speaker, conditions, continuations, shared data, referenced identities, and
  VMAD, plus record-addressable diagnostics.

Source-list position and previous-INFO links are separate facts. Outgoing topic
links are never presented as a priority order. Absence of a mapped continuation
is structural evidence only and does not prove completeness when masters and
winning overrides are outside the selected-plugin scope.

The **Dialogue Audit** tab contains a **Topic Info** source workspace and a
Scenes workspace. Topic Info keeps category/subtype, ownership, text,
behavior, flow, responses, conditions, referenced identities, raw evidence,
VMAD structure, and dimensional completeness grouped separately. It can
navigate to matching evidence in Narrative Graph, Topology, and Script Map.
An audit-only INFO remains selectable even when it has no quest-local graph
node. Selecting a diagnostic whose source context is an INFO or Scene identity
opens that source record in the audit.

Narrative Graph uses an INFO Prompt for a linked player-choice label when that
specific prompt exists. Otherwise it uses the linked DIAL Topic Text, then an
explicit fallback. The source Inspector retains both values and identifies the
label source, so presentation does not collapse these fields.

Explicit INFO `LinkTo` topic sets are projected as read-only dialogue-menu
candidates. Membership is preserved, while link ordinal is deterministic
display order rather than proven player-facing priority. Conditional INFO
alternatives remain response alternatives and are not fabricated as menu
choices. See [Dialogue Menus](DIALOGUE_MENUS.md).

See [Topic Info capabilities](TOPIC_INFO_CAPABILITIES.md) for the current
read/explain/author/export-planning boundary.

## Scene contract

Scenes are read-only relationship containers and navigation endpoints. The
adapter exposes:

- Scene and owning quest identity;
- flags and participating quest-alias IDs;
- phases in source order;
- phase start and completion condition counts;
- actions in source order, including action type and phase range;
- actor/headtrack alias use;
- dialogue-topic and package references;
- known quest-stage condition evidence;
- VMAD, script, and fragment presence;
- package/location evidence requiring spatial setup review.

Narrative Workbench does not create or edit Scene records. Package behavior,
markers, worldspace placement, navmesh-dependent behavior, and final Scene
setup must be completed and validated in Creation Kit. An `Unknown` spatial
setup state means Workbench did not prove a dependency; it does not certify
that no Creation Kit setup is required.

## Completeness boundary

The audit describes records physically contained in the selected plugin. It
does not claim winning-override completeness, master-owned topology, package
execution semantics, Papyrus behavior, or global narrative order. Unknown and
ambiguous evidence remains visible rather than being converted into an inferred
relationship.
