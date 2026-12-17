# Typed Dialogue Relationships

Narrative Workbench preserves Skyrim dialogue relationships as typed,
read-only source evidence and uses the same grammar for imported and draft
connections. This keeps a visible source link from becoming a different kind of
link when it enters Edit Mode.

## Entry roles

A dialogue entry may have multiple evidence-backed facets:

- **BranchRoot** is a branch starting topic. It emits `Start` flow and does not
  accept ordinary continuation flow.
- **ContinuationEntry** is an explicit topic-link destination. It accepts
  `ContinueIntoTopic`.
- **SceneEntry** is a topic referenced by mapped scene evidence. It accepts
  `SceneIntoTopic`.
- **SharedEntry** identifies shared-info source structure. It remains read-only
  when editing would affect reused source content.
- **Unknown** remains conservative and gains no continuation input.

Roles come from DLBR starting topics, INFO/topic links, scene references, and
shared-topic metadata. Visual placement and dialogue text are never used as
evidence.

## Relationship grammar

The engine-neutral authoring layer owns five relationship kinds:

- `Flow`: local narrative flow.
- `Gate`: `Condition.AppliesTo` to a node's `Conditions` input.
- `ReturnOrLink`: a response or choice into a proven continuation topic.
- `Scene`: a scene transition into a proven scene entry.
- `Unresolved`: preserved source evidence that cannot be authored.

`AuthoringGraphGrammar` validates imported mappings, Edit Mode creation, and
connection drops. It rejects self-links, duplicate links, terminal output,
ordinary flow into entries, relationship/pin mismatches, and authored
`Unresolved` links. Import mismatches remain available as diagnostics and do not
prevent the quest from opening.

```text
Branch Root
  -> NPC Response
  -> Player Choice
  --Return/Link--> Continuation Entry
  -> NPC Response
  -> Terminal
```

## Conditions

Condition nodes expose only the truth-neutral `AppliesTo` output. The earlier
Pass/Fail presentation was removed because Workbench does not have source
evidence for those branches.

```text
Condition Group --Gate--> NPC Response
```

Imported INFO conditions retain source order, each member's OR marker, raw
expression, and support state. Fully recognized unambiguous groups may be
edited. Partial, unsupported, invalid, or mixed-boundary groups remain readable
and locked rather than being flattened to one editable condition.

Condition support is reported in three independent dimensions:

- **Decode support** states whether the function, typed parameters, run-on,
  comparison, identities, and boolean marker were structurally decoded.
- **Explanation support** states whether Workbench can provide a supported
  human-readable explanation. Raw function and expression evidence can remain
  readable even when semantic explanation is partial.
- **Authoring support** states whether the current editor can reproduce the
  condition without changing known source meaning.

Each imported member records the function name, recognition state, parameter
types, decode checks, identity resolution, grouping preservation, editability,
and stable blocking reason codes. Group status aggregates those member results.
`UnknownFunction`, `UnsupportedRunOn`, `UnresolvedIdentity`,
`BooleanGrouping`, `ParameterTyping`, `ComparisonDecode`,
`MissingRequiredData`, `DefinitionReadOnly`, and `DecodeFailure` describe why
authoring is blocked. A blocked authoring state does not imply that the raw
condition is unreadable.

## Speaker and flow evidence

Speaker ownership is accepted only from unique evidence: an explicit INFO
speaker, a unique supported identity condition, or a mapped source alias.
Ambiguous and unresolved candidates remain explicit. A readable NPC label does
not fabricate an alias.

The INFO `Goodbye` flag and the presence of continuation links are stored as
independent facts. A response can therefore both end a conversation and expose
a source continuation without either fact being discarded.

Shared, scene-owned, externally owned, and unknown omitted INFO records are
counted in load diagnostics. Master records and winning overrides are still not
traversed by the explicit-plugin reader.

## Persistence and limits

`.nwdraft` v8 introduced entry roles, typed links, semantic pin IDs, imported
condition groups and their capability assessments, speaker evidence, source
pattern, Goodbye/continuation facts, and import-audit diagnostics. Earlier
drafts migrate in memory; legacy dialogue entries default conservatively to
`BranchRoot`, and pre-v8 condition evidence is marked as a legacy assessment.
Current `.nwdraft` v13 preserves those contracts, Quest Intent data, and stable
engine-neutral conversation ownership without replacing existing node IDs.

These contracts are planning and draft data. Narrative Workbench does not yet
write QUST, DIAL, INFO, CTDA, SCEN, or ALIAS records, and none of these patterns
should be treated as export-ready.
