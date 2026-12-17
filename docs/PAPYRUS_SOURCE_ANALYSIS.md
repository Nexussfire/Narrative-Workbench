# Papyrus Source Analysis

Narrative Workbench provides an on-demand, read-only Skyrim Special Edition
Papyrus source analysis layer. It runs only after a user opens resolved loose
`.psc` source from Script Map. Plugin and quest loading do not parse scripts.

## Evidence Model

The independent `NarrativeWorkbench.Bethesda.Papyrus` library retains the
original source text and a lossless token stream, including whitespace,
comments, strings, punctuation, source offsets, and line/column spans. Its
recursive-descent and Pratt parser produces immutable partial syntax evidence
and contextual diagnostics when source is malformed or unsupported.

The Skyrim adapter combines that syntax with VMAD attachment names and the
optional Skyrim catalog. It reports:

- script and base type declarations;
- properties, parameters, locals, functions, events, and states;
- calls in source order;
- local, inherited, catalog-resolved, ambiguous, unresolved, or
  catalog-unavailable references;
- exact function/event matches for named VMAD fragment evidence;
- syntax, catalog, and resolution completeness diagnostics.

Selecting declaration or call evidence in Script Source moves the editor caret
to the retained source span. Script Map's Inspector retains the latest analysis
for that script during the current session. Results and syntax trees are not
persisted in `.nwdraft`.

Source order is not runtime execution order. A parsed call does not prove that
the call runs, that a branch is taken, or that a narrative outcome occurs.
Arbitrary Papyrus behavior is not projected into Narrative Graph.

## External Catalog

The default catalog location is:

```text
<AppDirectory>/PapyrusCatalogs/skyrim_functions.json
```

`AppDirectory` comes from `AppContext.BaseDirectory`, never the current working
directory. Override the location through the analysis service or this variable:

```text
NARRATIVEWORKBENCH_PAPYRUS_CATALOG
```

The WPF **Code Source** menu provides the normal configuration workflow:

- **Set Papyrus Libraries location / files...** selects and validates the
  external catalog before retaining its path.
- **Scan Directory...** recursively inventories loose `.psc` files and retains
  that directory as an additional source lookup root.
- **Other Code Source Types** is a provider-neutral placeholder. Papyrus does
  not define the host application's future code-source model.

Code-source paths and the last scan count are stored atomically under the
Workbench local application-data directory in `code-sources.json`. The location
may be overridden for controlled environments with
`NARRATIVE_WORKBENCH_CODE_SOURCE_SETTINGS`. Scanning reads file names only; it
does not parse, copy, edit, or package the discovered scripts.

Source lookup uses explicit precedence. The most recently scanned directory is
checked first, followed by earlier configured directories, the current
PluginBench `ScriptSources` directory, and finally the conventional source
folders beneath the selected Data directory. Once a tier contains a matching
script, lower-priority tiers are not mixed into ambiguity detection. Multiple
matching files inside the winning root remain explicitly ambiguous.

The current script-keyed JSON catalog remains an external data file. The 74 MB
development catalog under `src/Papyrus` is not copied or embedded. Workbench
opens a catalog read-only, validates its schema, and creates one immutable index
per normalized path/size/modified-time fingerprint. It does not repair or
rewrite missing, corrupt, or incompatible files. Syntax analysis remains
available when the catalog cannot be loaded; semantic references are then
explicitly marked catalog unavailable.

## Source And Draft Safety

Loose source is decoded through the existing strict UTF-8 source resolver.
Direct plugin inspection remains read-only. When a verified PluginBench script
draft exists, the displayed draft text is analyzed and labeled as draft
evidence. Parser diagnostics do not block the existing draft-save operation.
Neither analysis nor draft saving overwrites the original `.psc`, plugin, or
PluginBench baseline.

## Current Limits

- Skyrim Special Edition is the only active Papyrus dialect profile.
- Only loose `.psc` source is parsed.
- BSA archives are not searched or extracted.
- `.pex` bytecode is not decompiled.
- Papyrus code and VMAD are not generated or mutated.
- Script Map receives source evidence, not inferred runtime-flow edges.
- Spriggit is not used by this layer; Mutagen continues to provide VMAD
  attachment evidence only.

The C++ material under `src/VisualScriptingAssets_C++` remains research input.
It is not compiled, referenced, or used as a native dependency.

## Skyrim Papyrus Knowledge Library

The versioned v3 library lives under `docs/papyrus-knowledge`. It contains the
complete local catalog surface: 14,301 scripts, 21,315 functions, 5,212 events,
and 43,507 properties, for 70,034 exact local symbols. The former 30-symbol
corpus remains curated enrichment over the same stable identities.
Generate the exact local base artifact with:

```powershell
dotnet run --project .\tools\NarrativeWorkbench.PapyrusKnowledge.Builder -- build-library `
  .\src\Papyrus\skyrim_functions.json `
  .\docs\papyrus-knowledge
```

The builder never rewrites `skyrim_functions.json`. It preserves overloads and
uses exact catalog declarations as authoritative identity evidence. Structural,
observed, documented, derived, curated, unknown, and conflicting evidence remain
distinct. Uncurated semantic fields stay explicitly unknown.

After documentation enrichment, deterministic definition synthesis combines the
v3 library with the local scanner-semantics-v3 NWMap:

```powershell
dotnet run --project .\tools\NarrativeWorkbench.PapyrusKnowledge.Builder -- synthesize-definitions `
  .\docs\papyrus-knowledge\skyrimse-papyrus-knowledge-v3.json.gz `
  .\artifacts\nwmap\Skyrim.esm.nwmap `
  .\docs\papyrus-knowledge\skyrimse-papyrus-knowledge-v3.json.gz
```

The command stages, reopens, and validates the output before atomic replacement.
It emits adjacent deterministic JSON and Markdown coverage reports. Synthesized
definitions are concise evidence templates, not name-derived prose. They preserve
documented or curated descriptions, describe only proven PSC lexical structure
and observed usage, and never claim runtime execution or narrative outcome.
Generated QF, TIF, SF, PF, and PRKF fragment members remain exact declarations
but are marked `ExcludedFragment` and receive no synthesized definition.

The WPF application bundles the enriched v3 `.json.gz` under
`PapyrusKnowledge/` beside the executable. After the first successful plugin
load, **Code Source > Papyrus Library...** opens a read-only, session-cached
browser. It defaults to functions and can explicitly include events and
properties. Search covers names, owners, signatures, parameters, runtime
source, declaration evidence, documentation, synthesized definitions, and
relationships. Completeness can be filtered as Full, Partial, Structural Only,
Conflict, or Excluded Fragment. The compressed
JSON is streamed into compact immutable entries; the 299 MiB decompressed JSON
buffer and full build-time object graph are not retained.

**Code Source > Set Papyrus Knowledge Library...** may override the bundled
artifact. Changing that path invalidates the runtime once; ordinary plugin
switching does not reload it. Missing, corrupt, unsupported, or incorrectly
labeled Script Extender libraries remain contextual browser failures. Every
SKSE result is explicitly labeled `Skyrim Script Extender (SKSE)`.

The browser is evidence inspection only. It does not insert code, generate
Papyrus, or classify Bethesda-shipped helper functions as native calls. The
Script Map Inspector resolves exact analyzed call identities through the same
session runtime and shows definition evidence beside calls in source order.
Ambiguous and unresolved calls receive no inferred definition, and source
analysis remains usable when the Knowledge Library is unavailable.

CK Wiki documentation enrichment is a separate, cached operation documented in
`PAPYRUS_DOCUMENTATION_HARVESTER.md`. Local declarations are never replaced by
wiki syntax. Every detected SKSE entry is visibly labeled `Skyrim Script
Extender (SKSE)`; absent extender evidence does not establish vanilla status.
