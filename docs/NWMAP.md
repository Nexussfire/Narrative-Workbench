# Skyrim NWMap Structural and Source Observations

NWMap is a local, versioned cache of Papyrus evidence associated with one
fingerprint-matched Skyrim plugin. Version 2 combines independently
fingerprinted VMAD and loose-PSC observations without changing the meaning of
the original structural observations.

Evidence classes are:

- `ObservedStructural`: VMAD attachments, properties, object bindings, and
  fragments.
- `ObservedSourceCall`: calls, receivers, ordered arguments, and catalog
  resolution visible in loose source.
- `ObservedSourceControlFlow`: script/callable ownership, source statements,
  callable declarations, and lexical `If`, `ElseIf`, `Else`, and `While`
  containment. Catalog-correlated declarations remain distinct from calls.

Source evidence preserves relative paths, file hashes, source spans, and exact
local expressions. It does not store complete PSC files.
It does not contain documentation, semantic conclusions, Knowledge Entries,
or a Papyrus Knowledge Library fingerprint.

## Evidence boundaries

- NWREF resolves record identities without copying labels into NWMap.
- `skyrim_functions.json` resolves script and property declarations.
- Mutagen supplies the selected plugin's VMAD structure.
- Version 1 maps remain readable as structural-only evidence.
- VMAD does not expose calls hidden in compiled PEX function bodies.
- Loose PSC proves lexical call and control-flow placement, not actual runtime
  execution, branch selection, side effects, or narrative outcome.
- Attachment, inheritance, and property binding do not prove an API call,
  execution order, side effect, or narrative outcome.

`Observed` is a separate Papyrus Knowledge evidence state. A separate overlay
combines NWMap observations with a Knowledge Library without modifying either.
Coverage gaps distinguish evidence requiring loose PSC, compiled PEX, or
behavior that static inspection cannot prove.

## Stable identity

Structural observation IDs are stable only for the same source-plugin SHA-256
and scanner semantics version. Source observation IDs also include the source
file hash, script identity, source ordinal, and source offset. The corpus
fingerprint is derived from sorted normalized relative paths and file hashes;
timestamps and absolute paths are excluded.

## Commands

```powershell
dotnet run --project .\tools\NarrativeWorkbench.PapyrusKnowledge.Builder -- build-map `
  "<Data>\Skyrim.esm" `
  ".\reflib\Skyrim.esm.nwref" `
  ".\src\papyrus\skyrim_functions.json" `
  "<Data>\Scripts\Source\Scripts\Source\Scripts" `
  ".\artifacts\nwmap\Skyrim.esm.nwmap"

dotnet run --project .\tools\NarrativeWorkbench.PapyrusKnowledge.Builder -- build-overlay `
  ".\artifacts\nwmap\Skyrim.esm.nwmap" `
  ".\docs\papyrus-knowledge\skyrimse-papyrus-knowledge-v3-base.json.gz" `
  ".\docs\papyrus-base-api\skyrim-base-api-nwmap-overlay-v1.json"
```

The full `.nwmap` is game-derived local evidence and is not committed. Source
identities, expressions, argument values, and fragment names remain local. The
repository retains only non-identifying aggregate and coverage-delta reports.

## Skyrim.esm Base API result

Scanner semantics v1 examined 869,687 records and 16,133 VMAD owners. It
preserved 134,603 observations and 159,313 relationships in 10.4 seconds.
Catalog resolution was 82,789 of 83,436 structural symbols; identity resolution
was 42,644 of 42,885 object bindings.

The original v1 result below remains the structural baseline. A v2 scan adds
source evidence and reports source-file, syntax, call, receiver, argument,
control-flow, and VMAD/source-link completeness independently.

The Knowledge overlay may mark observed calls, example call shapes, observed
argument subsets, resolved receiver types, and lexical control-flow context.
It never promotes parameter meaning, runtime execution semantics, side effects,
persistence effects, or narrative relevance from occurrence frequency.

The scanner-semantics-v3 acceptance scan accounted for all 14,301 supplied PSC
files. It produced 134,603 structural observations, 259,982 source observations,
and 539,703 relationships in 17.0 seconds. Of the source files, 13,780 parsed
completely, 517 were retained with syntax diagnostics, and four failed strict
UTF-8 decoding and were retained as explicit failed-file observations. The
compressed local map is approximately 130 MB.

Of 27,576 callable declarations, 27,478 correlated exactly to catalog callable
kind and parameter types. The remaining 96 catalog-absent declarations and two
signature mismatches remain unresolved with contextual diagnostics.

The Base API library contains 942 symbols from 43 engine base-script owners:
679 native functions, 66 official PSC wrappers, and 197 events. All 942 have
catalog-resolved PSC declaration evidence. Calls are observed for 536 symbols;
the other 406 are unused by this corpus, not unresolved. The overlay contains
66,818 matched call occurrences, 944 declaration occurrences, and zero
ambiguous or unresolved Base API correlations.

The former 30-symbol corpus remains as curated enrichment inside this broad
library. Runtime-semantic fields receive no promotion from occurrence
frequency. All-catalog expansion remains separate because the catalog contains
one same-name overload pair in a non-base DLC script.
