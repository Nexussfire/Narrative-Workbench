# Unified Condition Library

## Purpose

Authoring 3A uses one deterministic condition library for imported decoding,
condition editing, titles, summaries, detail rows, engine expressions,
validation, search, and `.nwdraft` persistence. Engine-neutral contracts live
in `NarrativeWorkbench.Authoring`; Skyrim definitions, decoding, identity
resolution, and formatting live in `NarrativeWorkbench.Bethesda.Skyrim`.

This library does not write CTDA records or plugins.

Reference-dependent parameters use the active game reference context.
`MissingReferenceContext` means the required declared-master NWREF cache is
missing or unusable; `IdentityNotFoundInValidCache` means a valid cache was
searched and did not contain that FormKey. Both differ from `UnknownFunction`,
which concerns the Condition Library definition itself.

Optional `FormKey.Null`, empty, and legacy `"Null"` fields normalize to
`Absent`. An absent explicit run-on reference does not block an ordinary
`Subject` condition from being decoded or explained.

## Supported Skyrim definitions

| Category | Designer name | Engine function |
| --- | --- | --- |
| Alias and Role | Speaker Matches Quest Alias | `GetIsAliasRef` |
| Identity and Actor | Actor Identity Check | `GetIsID` |
| Inventory | Item Count Requirement | `GetItemCount` |
| Quest Progress | Quest Stage Comparison | `GetStage` |
| Quest Progress | Quest Stage Completed | `GetStageDone` |
| Quest Progress | Quest Running | `GetQuestRunning` |
| Global and Variable | Quest Variable Comparison | `GetVMQuestVariable` |
| Faction | Faction Membership | `GetInFaction` |
| Relationship | Relationship Rank | `GetRelationshipRank` |
| Location | Distance Comparison | `GetDistance` |
| Location | Cell Membership | `GetInCell` |
| Location | Editor Location | `GetIsEditorLocation` |
| Location | In Current Location | `GetInCurrentLoc` |
| Location | Editor Location Alias | `GetIsEditorLocAlias` |
| Location | In Current Location Alias | `GetInCurrentLocAlias` |
| Global and Variable | Global Value Comparison | `GetGlobalValue` |

Definitions specify stable IDs, ordered typed parameters, allowed identity
record types, supported run-on targets, comparison operators, help text, search
keywords, and templates. The future-export field is metadata only.

Supported comparisons are Equal, Not Equal, Greater Than, Greater Than or
Equal, Less Than, and Less Than or Equal. Boolean definitions limit authoring
to Equal and Not Equal. Relationship ranks use Skyrim labels from Archnemesis
`-4` through Lover `4`; imported out-of-range values remain visible without an
invented label.

## Imported conditions

The adapter decodes preserved topology metadata into one of:

- `FullyRecognized`
- `PartiallyRecognized`
- `Unsupported`
- `InvalidSourceData`

Raw function, parameters, comparison, run-on data, expression, and source
identity remain attached to the instance. A source-backed condition can use
**Modify in Draft** only when fully recognized. Partial, unsupported,
ambiguous multi-condition, and invalid records remain read-only. Revert
restores the preserved source instance.

The Skyrim adapter also audits the complete typed CTDA surface exposed by its
pinned Mutagen dependency. A typed function without a verified authoring
definition is reported as structurally recognized and `DefinitionReadOnly`;
`UnknownFunction` is reserved for genuinely unknown or untyped source data.
Structural recognition alone never enables authoring.

Identity presentation uses the canonical Skyrim registry, current quest alias
resolution, and NWREF resolution. An unresolved value retains its raw identity,
expected record type, and source plugin where available.

## Condition gates

Conditions attach to Dialogue Entry, NPC Response, and Player Choice nodes with
the distinct `Gate` connection kind:

- Condition output: **Applies to**
- Dialogue input: **Conditions**

Gate pins cannot connect to Flow pins, and Flow connections cannot use Gate
pins. Duplicate attachments are rejected. Draft-created gate attachments may
be removed; imported connections remain protected. Gate connections use a
separate graph color.

Each target has one flat ordered condition group:

- `AllOf`: all conditions must pass
- `AnyOf`: at least one condition must pass

Nested Boolean trees are not supported. Imported grouping that cannot be
mapped safely remains partial rather than being flattened.

## Draft format

Draft format version 4 introduced definition IDs, typed parameter values, run-on
target, comparison, support state, raw imported source fields, source identity,
change state, Gate connection kinds, group operator, and condition order.
Derived titles and explanations are regenerated. Versions 1 through 3 remain
readable and legacy preset conditions migrate in memory. Current draft format
version 13 preserves these condition contracts.

## Adding a definition safely

1. Define a stable adapter-owned ID.
2. Define the ordered parameter schema and allowed identity types.
3. Add an exact decoder mapping for the engine function.
4. Add title, explanation, detail, and expression formatting.
5. Add definition-owned validation.
6. Add imported metadata fixture tests.
7. Add authored round-trip and Gate tests.
8. Do not mark the definition editable until every required source semantic is
   verified.

CTDA writing, plugin export, nested groups, alias creation, stage creation,
Scene authoring, and Script / Fragment authoring remain outside this milestone.
