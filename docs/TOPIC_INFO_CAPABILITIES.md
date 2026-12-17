# Topic Info Capability Matrix

Topic Info is a Skyrim adapter-owned, read-only projection of selected-plugin
INFO records. This matrix prevents source readability from being mistaken for
current authoring or export support.

| Source evidence | Readable | Explainable | Authorable now | Export-plannable now | Current boundary |
| --- | --- | --- | --- | --- | --- |
| Source identity, DIAL, quest, branch, Scene ownership | Yes | Yes | No | No | Imported ownership remains immutable. |
| DIAL-local position and `PreviousDialog` | Yes | Yes, when endpoints are present | Partly, through existing authored flow | No | No global order is inferred. |
| Topic Text | Yes | Yes | Partly, as authored dialogue labels | No | Remains distinct from INFO Prompt. |
| INFO Prompt | Yes | Yes | Partly, through player-choice text | No | Source prompt is never rewritten. |
| Ordered response lines | Yes | Yes | Yes, through authored speech nodes | No | Source line metadata is read-only. |
| Response sound and idle identities | Yes | Identity only | No | No | Skyrim presentation/export setting. |
| Response flags, notes, edits | Yes | Structural only | No | No | Bethesda-specific source metadata. |
| INFO behavior flags | Yes | Flag meaning only | Partly | No | `SayOnce` can inform occurrence; `Goodbye` can inform terminal intent. Raw flags remain adapter-owned. |
| Reset hours | Yes | Structural timing evidence | No | No | A future approved repeat/reset intent may map to it. |
| Favor level | Yes | Structural only | No | No | No narrative semantics are inferred. |
| LinkTo continuations | Yes | Yes, as unordered endpoints | Yes, through authored flow | No | Multiple links have no invented priority. |
| WalkAway topic | Yes | Yes, as a distinct source reference | No | No | Not treated as ordinary continuation order. |
| Shared ResponseData | Yes | Yes, as reuse evidence | No | No | Shared source ownership is not copied into drafts. |
| Conditions and grouping | Yes | When the condition library supports them | Supported flat groups only | No | Decode, explanation, and authoring support remain separate. |
| Explicit or condition-based speaker evidence | Yes | Conservatively | Yes, through cast/role/alias plans | No | Ambiguous evidence remains ambiguous. |
| Goodbye | Yes | Yes | Yes, as terminal intent | No | Source flag and authored intent remain distinct. |
| Random / RandomEnd / InvisibleContinue / WalkAway | Yes | Structural flag meaning | No | No | A future selection-policy concept requires separate approval. |
| Subtitle, LIP, post-processing, movement, audio override | Yes | Structural only | No | No | Skyrim adapter/export settings, not engine-neutral narrative contracts. |
| Major flags, deleted state, raw/uninterpreted data | Yes | Limited | No | No | Preserved without guessed semantics. |
| VMAD attached scripts and properties | Yes | Structural identity/value only | No | No | Arbitrary script behavior is not interpreted. |
| INFO OnBegin/OnEnd fragments | Yes | Slot and identity only | No | No | No Papyrus generation or execution semantics. |

## Priority after source completeness

1. Complete 3B4 outcomes and consequences in engine-neutral authoring.
2. Add a non-writing Skyrim capability planner for QUST, ALIAS, DIAL, INFO,
   CTDA, objectives, and stages.
3. Classify each authored action as native-record, deterministic-fragment,
   Creation Kit completion, custom Papyrus, or unsupported, with a reason.
4. Only then introduce a small allowlist of deterministic VMAD fragment
   templates with stable action-to-slot mappings and independent validation.

Papyrus is therefore not the next default authoring mechanism. VMAD becomes
appropriate only after the planner proves that a supported narrative action
cannot be represented by native records and has an approved deterministic
fragment mapping.

## Persistence

This source-completeness work does not add an engine-neutral authoring concept.
It does not change the `.nwdraft` v12 schema. A later schema increment requires
an approved persisted narrative concept, not another readable Skyrim field.
