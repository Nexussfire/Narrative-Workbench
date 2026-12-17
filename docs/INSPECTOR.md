# Inspector

The Narrative Graph Inspector separates narrative meaning, Workbench draft
fields, and imported engine data into three tabs. Its header and actions remain
visible while one body region scrolls.

## Details

**Details** answers what the selected node is and what it means. It prioritizes
complete dialogue text, the human-readable explanation, speaker or alias
context when known, conditions, outgoing flow, support state, and concise
validation.

View Mode defaults to Details. Read-only values are selectable text rather than
disabled form controls.

## Draft

**Draft** contains only fields supported by the current authoring document.
Dialogue text appears first for NPC Response and Player Choice nodes. Condition
fields continue to come from the Unified Condition Library and are ordered as
definition, required parameters, run-on target, comparison, live meaning, and
validation.

An unchanged source condition that can be converted shows **Modify in Draft**.
Partial, unsupported, invalid, and not-yet-authored node kinds show a lock
reason instead of disabled controls. New and modified draft nodes default to
Draft in Edit Mode.

Imported source values are displayed beside draft values only after that field
changes. **Revert Draft Changes** restores the imported values and returns to
Details. Deleting a draft node or draft connection requires confirmation.

## Source

**Source** retains the projection identifier, plugin/FormKey identities, exact
engine expression, original condition data, raw parameters and context,
scripts/fragments, unresolved references, diagnostics, and known projection
limitations. Lower-priority sections are collapsed by default. Unsupported or
invalid source diagnostics expand automatically.

Source text is selectable and copyable. The tab does not expose plugin-writing
operations.

## Header states

Ownership and semantic support are independent:

- `SOURCE`: imported data without a Workbench-owned change;
- `DRAFT NEW`: a new Workbench node;
- `DRAFT MODIFIED`: imported or new content changed in the draft;
- `SOURCE LOCKED`: source data that cannot be modified safely;
- `Fully supported`, `Partially supported`, `Unsupported`, or
  `Invalid source data`: the semantic/decode state.

The header also shows the highest authoring validation severity and relevant
Modify, Revert, or Delete actions. Edit Mode repeats that edits affect only the
Workbench draft and never the source plugin.

## Navigation and scrolling

The Inspector has one scrolling body below its fixed header and tab strip.
Selecting another graph node resets the body to the top. Switching tabs for the
same node retains that tab's current-session scroll offset. Inspector state is
presentation-only and is not serialized into `.nwdraft`.

Selecting a field validation issue opens Draft and targets the condition field.
Selecting a diagnostic with a graph-node identity opens Source and expands the
diagnostics section.

With focus outside a text editor:

- `Ctrl+1`: Details
- `Ctrl+2`: Draft
- `Ctrl+3`: Source

The Inspector defaults to 420 device-independent pixels wide and remains
adjustable with the splitter. Its width is retained across launches in
`%LOCALAPPDATA%/Narrative Workbench/ui-layout.json`. Set
`NARRATIVE_WORKBENCH_UI_SETTINGS` to override that file for isolated testing or
deployment. This narrow layout setting is separate from authoring state.

## Current authoring limits

Dialogue Entry, Quest Stage Reference, Scene Transition, Script/Fragment, and
Unresolved source nodes remain inspection-only where current authoring services
do not support them. The Draft tab explains the lock instead of presenting an
inactive editor. This refactor does not add quest, alias, stage, scene, script,
Papyrus, CTDA, or plugin export behavior.
