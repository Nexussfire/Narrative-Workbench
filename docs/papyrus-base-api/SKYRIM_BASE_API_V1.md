# Skyrim Base API Knowledge Library v1

Symbols: 942
Engine base-script owners: 43
Functions: 745
Native functions: 679
PSC wrapper functions: 66
Events: 197
Curated enrichments: 30

This deterministic library preserves the complete callable surface of catalog scripts that declare at least one native Skyrim function. Structural declarations are exact; unknown semantics remain explicit.

## Coverage

| Field | Useful coverage | Unknown | Conflict |
|---|---:|---:|---:|
| caveats | 0.7% | 935 | 0 |
| declaration | 100.0% | 0 | 0 |
| description | 3.2% | 912 | 0 |
| examples | 0.4% | 938 | 0 |
| executionSemantics | 0.7% | 935 | 0 |
| latentStatus | 1.1% | 932 | 0 |
| narrativeRelevance | 1.4% | 929 | 0 |
| observedArgumentShapes | 0.0% | 942 | 0 |
| observedControlFlowContext | 0.0% | 942 | 0 |
| observedReceiverTypes | 0.0% | 942 | 0 |
| observedSourceCallUse | 0.0% | 942 | 0 |
| observedSourceDeclaration | 0.0% | 942 | 0 |
| observedStructuralUse | 0.0% | 942 | 0 |
| ownerTypeResolution | 100.0% | 0 | 0 |
| parameterMeaning | 42.4% | 543 | 0 |
| persistenceStateImpact | 1.0% | 933 | 0 |
| provenance | 100.0% | 0 | 0 |
| queryMutation | 3.2% | 912 | 0 |
| relationships | 1.1% | 932 | 0 |
| returnMeaning | 3.2% | 912 | 0 |
| sideEffects | 1.0% | 933 | 0 |
| valueDomains | 40.0% | 565 | 0 |

## Evidence Boundary

- All 942 entries are Base API declarations from the fingerprinted catalog.
- The former 30-symbol corpus supplies curated enrichment only where identities match exactly.
- No prose or runtime behavior is generated for uncurated APIs.
- NWMap observations are applied through a separate overlay.

## Remaining Gaps

- Documentation-derived descriptions and parameter meaning remain incomplete.
- Calls and declarations do not prove runtime scheduling, side effects, or narrative meaning.
- Gameplay-script callables outside engine base scripts are not included.
- All-catalog expansion requires overload-safe catalog indexing.
