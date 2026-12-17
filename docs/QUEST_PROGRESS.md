# Quest Progress

Quest Progress separates imported Skyrim progress records from Workbench-owned
narrative planning. It does not create an export mapping between them.

## Source Evidence

The **SOURCE** view preserves each selected-plugin quest stage and its ordered
journal entries. Journal text, localization state, entry conditions,
complete/fail flags, next-quest references, and script/fragment presence remain
separate rather than being combined into one stage string.

Skyrim quest objectives are shown separately with their index, localized
display text, `OR with previous` state, targets, target aliases, target flags,
and conditions. Source identities can be opened in Topology for their proven
containment, gating, alias-use, reference, and fragment relationships.

Skyrim does not store a universal objective-to-stage relationship. Such a link
is not inferred from matching numbers or record proximity. It is shown only
when future script/action analysis provides direct evidence.

## Draft Planning

The **DRAFT** view is the primary editor for Workbench Story Beats, Objective
Intents, Journal Intents, and narrative entry/completion requirements. These
elements keep their permanent authoring identities and remain valid without a
Skyrim export.

A Story Beat is not a Skyrim stage. An Objective Intent is not a Skyrim quest
objective record. A future export plan may relate them through explicit mapping
roles, but no stage number, objective index, FormKey, alias number, or fragment
identity is allocated here.

Quest Intent remains responsible for the quest overview, cast, and possible
outcome planning. Stage Summary remains a narrative graph context view rather
than a source-record inspector.

## Safety

Quest Progress is read-only for imported source evidence. It does not alter the
selected plugin, PluginBench baseline, or any master. Draft changes continue to
use the existing `.nwdraft` schema and authoring validation.
