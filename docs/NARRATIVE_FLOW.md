# Narrative Flow Authoring (Authoring 3B3A-3B3C)

Authoring 3B3A establishes durable engine-neutral identities and ownership.
Authoring 3B3B adds manual conversation and graph editing. Authoring 3B3C adds a
guided, story-first editor over those same contracts. Neither creates Bethesda
records.

The quest owns conversations. A conversation owns ordered membership references
to existing authoring nodes, but it never replaces their `AuthoringNodeId`.
Availability predicates, dialogue effects, and action intents identify both
their owning quest and conversation. Scene intents belong to a quest and may
optionally reference a conversation. Narrative reset triggers belong to a
quest.

Dialogue placement, narrative necessity, occurrence, and availability remain
separate concepts. Availability uses flat `AllOf` or `AnyOf` groups and typed
references to existing authoring identities. Imported nested condition logic
remains immutable source evidence and is not flattened.

`DialogueEffect` describes a supported declarative relationship between
authoring identities. `ActionIntent` is reserved for requested behavior that
cannot be represented by such an effect. Neither contract implies CTDA, VMAD,
Papyrus, stage indices, aliases, or generated records.

`.nwdraft` version 13 persists all 3B3A identities, explicit conversation
order deterministically. Version 11 drafts migrate by retaining their existing
deterministic conversation sequence. Version 10
drafts preserve every dialogue-node ID. Migration establishes conversation
identity only for a source-backed branch root with a stable source anchor;
ambiguous membership remains ungrouped. Undo and redo restore captured flow
aggregates with their original IDs.

A new quest with no dialogue has a valid empty Narrative Graph.

## Contextual guidance

The WPF manual Narrative Flow editor includes a collapsible first-use guide, readable
labels for authoring choices, short descriptions, and state-aware next-step
guidance. The guide is expanded by default and remembers its collapsed state as
a local UI preference. It explains the existing manual workflow but does not
generate conversations, dialogue, conditions, actions, or scenes.

Placement and occurrence use independent context controls. Story-beat placement
and once-per-beat occurrence therefore retain separate stable `StoryBeatId`
values, while custom placement and narrative-reset descriptions can coexist.
These identities remain authoring-owned and are not Skyrim stages.

Availability, necessity, satisfaction, and progression effects are presented as
separate decisions. Action and Scene intents are explicitly optional planning
placeholders; no CTDA, SCEN, VMAD, Papyrus, or other Bethesda implementation is
created by the editor. Identity selection beyond the existing Story Beat list
remain authoring-owned rather than Skyrim identities.

## Guided workflow

In Edit Mode, choose **Guided Flow...** from the Narrative Graph toolbar. The
guide asks only for the parts needed by the selected choices:

1. choose existing quest cast or add a resolved Actor Search identity;
2. choose the primary NPC-response speaker;
3. describe placement, necessity, and occurrence independently;
4. write an opening NPC response and optional player-choice branches;
5. optionally add one availability rule, ending satisfaction, a supported
   progression effect, action intent, or Scene intent;
6. review the proposed graph and commit it once.

The review prepares permanent IDs before commit. Finish applies the complete
aggregate as one session history entry; Cancel creates nothing. Undo removes
the complete addition, and Redo restores the exact conversation, cast, role,
alias, node, connection, predicate, effect, action, and Scene-intent IDs.

Actor Search contributes immutable source identity only. A selected external
actor still follows the existing explicit master/source-context review. The
guide creates draft-owned cast, role, and alias intent and never copies or
claims the actor's source quest or dialogue ownership.

After commit, **Conversations...**, Narrative Graph, Inspector, validation, and
ordinary node editing operate on the result without knowing it came from the
guide. The guide has no persisted wizard model. Version 13 adds authored
dialogue menus and choice lifecycle while preserving existing node identities.

Dialogue menus, ordered choice membership, reoffer behavior, graph return and
transition relationships, and session-only preview are documented in
[DIALOGUE_MENUS.md](DIALOGUE_MENUS.md).

## Graph connection presentation

Edit Mode displays semantic connection pins. Ordinary narrative-flow pins share
the dialogue color, condition attachment pins share the warning color, Scene
entry pins use the Scene color, and proven return/topic destinations use a
separate return-link color. Connections created by Workbench terminate at their
exact persisted input and output pin identities. Imported relationships use a
compatible semantic pin where the source projection proves one and otherwise
remain attached to the node boundary.

The Narrative Graph toolbar and application View menu can switch between
standard and enhanced connection rendering. Enhanced connections use curved,
outlined paths and directional markers; standard connections remain available
for a quieter view. Dense semantic overview automatically uses lightweight
standard rendering regardless of the preference. This visual setting does not
change graph relationships or draft serialization.

## Manual workflow

Enter Edit Mode for a verified PluginBench project and open `Conversations...`
from the Narrative Graph toolbar. Conversations can be created, edited,
reordered, and removed. The editor exposes placement, necessity, occurrence,
flat availability, explicit satisfaction, supported declarative effects, and
minimal action and Scene intents. Dialogue nodes are placed and connected on
the graph; conversation membership and local order remain part of the same
authoritative document.

Removing a conversation does not destroy its dialogue nodes. They become
explicit ungrouped nodes that can be recovered or assigned elsewhere. Imported
source topology and evidence are never rewritten.
