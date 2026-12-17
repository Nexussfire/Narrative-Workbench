# Papyrus Documentation Harvester

The Papyrus documentation harvester enriches Narrative Workbench's existing
v3 Knowledge Library. It is not a second Papyrus declaration database.

## Authority and reconciliation

`skyrim_functions.json` remains authoritative for local symbol identity,
owner, kind, signature, parameter types, and return type. CK Wiki material is
documentation evidence. Matching wiki syntax corroborates a local declaration;
a mismatch preserves the exact local declaration and the documented syntax as
separate evidence with a diagnostic. Strictly parseable wiki-only declarations
may enter as `ExternalLibrary` entries with `Documented`, never `Exact`,
declaration evidence.

Runtime source classification is conservative. Every detected SKSE entry is
explicitly labeled **Skyrim Script Extender (SKSE)** and retains the page text
or category evidence that established that classification. Other extenders are
named explicitly. Missing or conflicting extender evidence produces
`UnknownOrUnverified`; it never proves that a symbol is vanilla.

## Acquisition

The harvester uses the public MediaWiki API with `maxlag=5`, a descriptive
User-Agent, one outstanding request, and at most one request per second. It:

- validates the site's reported CC BY-SA 4.0 rights information;
- reads the bounded `Category:Papyrus` index;
- batch-checks exact `Member - Owner` titles for every local symbol;
- follows MediaWiki normalization and redirects;
- downloads only validated candidate pages;
- caches successful API responses and retrieval metadata atomically;
- honors `Retry-After` and bounded transient retries;
- never bypasses CAPTCHAs, Cloudflare, access controls, robots restrictions, or
  rate limits.

The default cache is:

```text
<LocalApplicationData>/Narrative Workbench/PapyrusDocumentationCache/ck-uesp
```

Run:

```powershell
dotnet run --project .\tools\NarrativeWorkbench.PapyrusKnowledge.Builder -- `
  harvest-documentation `
  .\docs\papyrus-knowledge\skyrimse-papyrus-knowledge-v3-base.json.gz `
  .\docs\papyrus-knowledge\skyrimse-papyrus-knowledge-v3.json.gz `
  --user-agent "NarrativeWorkbench-PapyrusHarvester/1.0 (project contact)"
```

Use `--cache <directory>` to override operational storage and `--refresh` to
deliberately revalidate successful responses. An interrupted run resumes from
the cache.

## Output and attribution

The merged compact JSON is deterministically GZip-compressed. Adjacent JSON,
Markdown, and unmatched-symbol reports distinguish local exact, external
documented, missing, ambiguous, mismatched, and runtime-unverified results.
Provenance retains page title, URL, revision, retrieval UTC, content SHA-256,
and license metadata.

Documentation material is attributed to the **Creation Kit Wiki / UESP** and is
stored under the site's reported **Creative Commons Attribution-ShareAlike 4.0
International (CC BY-SA 4.0)** license:

- Source: https://ck.uesp.net/
- License: https://creativecommons.org/licenses/by-sa/4.0/

Narrative Workbench does not infer execution order, side effects, persistence,
or narrative meaning from documentation presence or usage frequency.
