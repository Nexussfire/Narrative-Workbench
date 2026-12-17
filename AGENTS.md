Narrative Workbench — Agent Instructions
Project Purpose

Narrative Workbench is a story-first desktop authoring and inspection environment for RPG quests, dialogue, conditions, scenes, journals, objectives, actor roles, branching narrative, and related authoring structures.

Its immediate backend target is Bethesda game plugins through explicit adapters, beginning with Skyrim Special Edition.

The long-term architecture remains engine-neutral. Bethesda support is an adapter, not the identity of the authoring model.

Primary Product Goal

Narrative Workbench exists to make quest and dialogue systems as easy to learn, understand, inspect, and create as reasonably possible without sacrificing semantic truth.

An author should not need to understand Bethesda's underlying QUST, DIAL, INFO, ALIAS, CTDA, SCEN, VMAD, FormKey, stage-index, or numeric-alias machinery merely to perform ordinary narrative work.

The application should allow an author to think primarily in terms of:

Who / What / Where / When / How / Outcome

while Narrative Workbench represents those intentions as:

Quest / Cast / Roles / Beats / Objectives /
Dialogue / Conditions / Actions / Consequences

and an engine adapter later determines how those concepts map to:

QUST / ALIAS / DIAL / INFO / CTDA /
SCEN / VMAD / world setup

These layers must remain distinct.

Engine terminology and exact source evidence remain available for inspection, diagnostics, advanced work, and adapter planning. They should not be prerequisites for ordinary narrative authoring.

Narrative Workbench must reduce implementation complexity without hiding uncertainty or inventing meaning.

Operating Contract
Source-of-Truth Hierarchy

When guidance conflicts, resolve it in this order:

Current explicit user request and acceptance criteria.
The active work plan for the bounded task.
Existing persisted authoring contracts and permanent identity invariants.
Source/draft ownership and immutable source-evidence rules.
The architectural and product invariants in this file.
Existing implementation details and presentation conventions.
Future plans and speculative direction.

Do not silently weaken a higher-ranked invariant to satisfy lower-ranked convenience.

The repository and tests are evidence.

The active work plan defines intended work.

This file defines architectural and product boundaries.

Do not confuse those roles.

Current Development Phase
Alpha Hardening and Product Coherence

Narrative Workbench is no longer in an early authoring-contract construction phase.

The current priority is to make existing functionality coherent, trustworthy, recoverable, understandable, and suitable for controlled alpha use before expanding major capability.

The default posture is:

Repair before expansion.

Current work should prioritize, in order:

prevention of data loss or silent authored-state loss;
correctness of authoritative source/draft state;
lifecycle, revision, concurrency, cancellation, and recovery safety;
semantic truthfulness and uncertainty preservation;
consistency between authoritative state, graph presentation, Inspectors, and navigation;
author learnability and reduction of unnecessary engine-facing complexity;
performance and scalability of existing functionality;
maintainability/presentation extraction where it reduces regression risk;
cosmetic polish.

A discovered defect is not permission to redesign its subsystem.

Prefer the smallest coherent repair that restores an existing product or architectural invariant.

Do not opportunistically implement unrelated findings encountered while performing bounded work.

Do not begin major new authoring milestones, export generation, Scene construction, browser frontend work, or other deferred expansion merely because nearby architecture could support it.

Core Design Principles
Story intent comes before engine records.
Engine-neutral authoring identity must not depend on Skyrim, Bethesda record identity, Mutagen record types, FormKeys, numeric alias IDs, stage numbers, VMAD, or generated plugins.
Imported source plugins and authored Narrative Workbench documents are different ownership domains.
Source plugins remain immutable during ordinary authoring.
Never write directly to a loaded source ESP, ESM, or ESL.
Guided, manual, graph, Inspector, and other authoring surfaces manipulate the same authoritative engine-neutral authoring model.
Advanced engine-specific complexity is exposed only where useful or necessary.
Simplification may hide implementation detail but must never misrepresent semantics.
Unknown, unresolved, ambiguous, partial, deferred, runtime-dependent, or unsupported states remain explicitly identifiable.
Every transformation should be inspectable and, where practical, reversible.
Permanent authoring identities survive editing, persistence, undo/redo, presentation changes, and later adapter mapping.
Prefer small, testable services and explicit ownership over large implicit state machines.
Avoid unnecessary dependencies and premature abstraction.
Do not implement speculative features outside the active work plan.
Later capabilities enrich existing authoring aggregates. They do not replace established identities or turn the authoring document into an adapter-specific model.
Visible working state must agree with authoritative working state.
Asynchronous operations may acknowledge only the exact revision and ownership context on which they operated.
Presentation optimization may reduce rendering cost but may not discard, merge, or invent semantic meaning.
Capability and confidence labels must state only what has actually been established.
User work and applicable presentation context must not disappear because a background operation completed.
Non-Negotiable Authoring Invariants
1. Export-Independent Validity

Every authored document must remain meaningful and internally valid without requiring:

a Skyrim export plan;
FormKeys;
numeric alias IDs;
Skyrim stage indices;
Bethesda records;
VMAD;
generated Papyrus;
a generated plugin.

Validation remains layered:

Authoring validation
    Is the narrative document internally coherent?

Adapter planning validation
    Can the selected engine represent the intention?

Export validation
    Is the proposed engine-specific record plan complete and writable?

Unsupported Skyrim export capability does not make an otherwise coherent Narrative Workbench document invalid.

It makes the adapter/export plan incomplete, deferred, unsupported, or blocked.

2. Permanent Authoring Identity

Authoring identities are generated once and remain immutable.

Examples include:

AuthoringQuestId;
NarrativeCastMemberId;
NarrativeRoleId;
AuthoringAliasId;
StoryBeatId;
ObjectiveId;
AuthoringNodeId / DialogueNodeId;
AvailabilityPredicateId / ConditionId;
DialogueEffectId;
ActionIntentId;
SceneIntentId;
OutcomeId;
ConversationId.

Names, labels, mappings, stage assignments, EditorIDs, layout, source resolution, and other presentation or adapter information may change without changing authoring identity.

Renaming must not silently replace identity.

Redo restores captured identities and must not regenerate them.

Cross-document references use immutable authoring identity rather than editable display keys.

3. Identity Enrichment

Engine mappings attach externally to authoring identities.

For example:

StoryBeatId
    ↔ SkyrimExportBinding(Stage 20)

AuthoringAliasId
    ↔ SkyrimExportBinding(Quest Alias 3)

DialogueNodeId
    ↔ SkyrimExportBinding(INFO FormKey)

An authoring identity never becomes an engine identity.

Mappings may be one-to-many and many authoring elements may share an exported container.

Adapter mappings therefore require explicit mapping roles rather than turning authoring identities into nullable FormKeys, stage indices, or equivalent engine identifiers.

4. No Fake Engine State

Do not fabricate engine-specific state merely to make an authoring structure appear complete.

Do not invent:

FormKeys;
numeric alias IDs;
Skyrim stage indices;
Skyrim EditorIDs;
QUST records;
ALIAS records;
DIAL records;
INFO records;
CTDA records;
SCEN records;
VMAD;
Papyrus fragments;
source identities.

Engine state is introduced only through an explicit adapter-planning or future export operation.

5. One Authoring Model

Different workflows are different views/editors over the same authoritative model.

Do not create separate:

wizard quest models;
graph quest models;
Inspector-owned authoring models;
WPF-local shadow authoring state;
Skyrim-first authoring models.

Equivalent narrative intent authored through different surfaces must produce the same underlying authoring contracts, validation semantics, persistence, identity, and editability.

6. Source and Draft Ownership

Narrative Workbench distinguishes:

Imported Source

Immutable information read from an existing plugin.

Source-Backed Draft

Authored Narrative Workbench state associated with imported source content.

The imported definition remains immutable.

Draft-New Content

Content originated entirely by Narrative Workbench.

It has authoring identity and ownership without fabricated engine identity.

Generated Engine Content

Future output created only by an explicit export operation.

Generated identity remains traceable to the authoring elements and export-plan operations that caused it.

Deleting or replacing an export mapping must not delete the authored narrative element.

Working-State and Lifecycle Invariants
1. Visible Working State Follows Authoritative Working State

When an author changes a draft, ordinary working presentation must display the current authoritative draft value.

Imported/source values may remain separately available as source evidence.

They must not masquerade as the current working value after a draft overlay exists.

This applies to:

dialogue text;
speaker selections;
conditions;
terminal/continuation state;
progression;
graph labels;
Inspector fields;
badges and capability state;
other authored properties.

A graph and its Inspector must not disagree about what the author is currently editing.

2. Exact-Revision Async Acknowledgement

Every asynchronous operation must capture sufficient identity to know what it operated on.

Where applicable this includes:

workspace/project identity
document identity
authoring-session identity
quest identity
node identity
document revision/version
analysis generation
operation generation
captured text/snapshot

An operation performed against revision N may acknowledge only revision N.

If revision N+1 exists when the operation completes, the older result must not:

mark N+1 clean;
mark N+1 verified;
replace N+1 with N;
publish stale diagnostics as current;
restore stale selection;
certify stale source resolution;
overwrite newer recovery state;
apply stale navigation;
mutate a replacement workspace or quest.

Save, verify, analyze, compile, resolve, enrich, recover, index, and navigation operations all follow this principle.

Cancellation must terminate or neutralize the complete operation where practical, including owned external processes.

3. Preserve User Work Across Lifecycle Changes

Workspace refresh, project replacement, configuration changes, background enrichment, source resolution, view extraction, and similar lifecycle operations must not silently destroy dirty work.

Before destructive replacement, either:

preserve applicable working state; or
explicitly resolve Save / Discard / Cancel according to existing UX contracts.

Recovery is a safety mechanism, not permission to discard live dirty state.

Pending recovery writes must not race explicit Save, Delete, Discard Recovery, or workspace destruction.

4. Preserve Applicable User Place

Background enrichment or presentation reconstruction should preserve applicable state by authoritative identity where possible:

selection;
focused narrative element;
viewport;
manual positions;
expanded presentation;
relevant Inspector context;
search/navigation target.

Presentation state may be transient.

Its loss should not be an incidental side effect of unrelated background work.

Semantic Confidence and Evidence
Unknown Is a First-Class Result

Absence of proof is not proof of absence.

Examples:

Continuation not proven
    ≠ Continuation: No

Speaker unresolved
    ≠ no speaker

Missing stage/operator evidence
    ≠ proven stage relationship

Unresolved Papyrus receiver
    ≠ convenient unrelated global callable

Preserve distinctions such as:

Resolved;
Ambiguous;
Unresolved;
Pending;
Unsupported;
Read-only;
Runtime-dependent;
Unknown;
Incomplete;
Invalid.

Do not collapse these merely for cleaner presentation.

Capability Labels Must Be Precise

Labels such as:

Authorable;
Resolved;
Verified;
Supported;
Complete;
Protected;
Read-only;

must correspond to explicit capability or evidence.

If a structure is labelled Authorable, the advertised authoring path must actually be completable, or the remaining limitation must be clearly stated.

Avoid naked Resolved when only one particular dimension has been resolved.

Prefer qualified meanings such as:

Source resolved
Speaker resolved
Continuation proven
Compiler verified

where ambiguity would otherwise mislead.

Presentation and Scalability Invariants
Logical Meaning Is Authoritative Over Realization

Viewport realization, virtualization, clustering, stacking, overview rendering, simplified edges, culling, and other presentation optimizations operate over the logical graph.

They do not redefine it.

Large valid inputs remain valid inputs.

A 500+ choice menu is not permission to delete, merge, truncate, or fabricate semantic relationships.

Optimize presentation rather than semantic content.

Presentation Simplification Cannot Invent Semantics

Aggregation may share:

origins;
lanes;
visual bundles;
routing segments;
presentation anchors.

It must not synthesize a semantic destination or relationship that exists nowhere in the logical graph.

Averaging unrelated destination coordinates must not produce a visible edge implying a fictional convergence.

Selected/focused relationships should retain enough truthful presentation to understand where they actually lead.

Hidden or Virtualized Identity Must Remain Navigable

If an authoritative element is represented inside a stack, virtualized menu, collapsed group, or other non-realized presentation:

search and navigation still target its permanent identity;
the owning visible presentation is realized;
the relevant stack/group is exposed where appropriate;
the containing list scrolls to the requested item;
the requested identity is visibly identified.

Do not center blindly on obsolete or hidden presentation coordinates when the actual visible representation exists elsewhere.

UX Direction

Narrative Workbench is story-first without being misleading.

The preferred experience is progressive complexity:

Narrative meaning
    ↓
Narrative structure
    ↓
Conditions / evidence / implementation detail when needed
    ↓
Exact engine/source representation for advanced inspection

Ordinary author-facing terminology should prefer concepts such as:

Speaker;
Player Choice;
Response;
Conversation;
Available When;
Continues To;
Ends Conversation;
Happens Before / During / After;
Required / Optional / Alternative;
Outcome.

Bethesda terminology such as INFO, DIAL, CTDA, alias IDs, FormKeys, and VMAD remains available where useful, but ordinary authors should not need to learn those concepts before they can tell a story.

A simple view may omit implementation detail.

It must not invent certainty.

Candidate ordering, alternatives, progression, continuation, convergence, reoffers, loops, and termination should be visually distinguishable when they mean different things.

Source evidence must remain reachable rather than being hidden exclusively behind inaccessible presentation such as non-hit-testable tooltips.

The product question for ordinary authoring is:

Can someone unfamiliar with the Creation Kit understand what this quest or conversation does, change it safely, and understand what to do next?

If technically correct presentation unnecessarily prevents that, it is a legitimate product defect.

Narrative Graph Contract

Narrative Graph is a truthful narrative projection and authoring surface.

It is not a prettier rendering of Bethesda records and is not a runtime simulator.

Key rules:

Dialogue Entry represents topic/context anchoring, not guaranteed execution.
One source INFO retains one authoritative response identity.
Multiple response lines remain ordered content of that response where appropriate.
Conditions gate the applicable INFO/authoring structure.
Player choices, continuations, candidate ordering, convergence, loops, reoffers, and terminal state remain semantically distinct.
PreviousDialog or equivalent evidence does not become execution flow merely because it helps ordering.
Missing continuation does not automatically prove terminal behavior.
Source-backed ambiguity remains explicit.
Working graph text follows authoritative draft overlays.
Source text remains separately inspectable.
Graph and Inspector use the same authoring authority.
Logical nodes/connections survive viewport culling.
Hidden stacked choices retain permanent identity.
Manual/restored positions are not silently rewritten by background enrichment or presentation reconstruction.
Realization and extreme-zoom simplification must never invent topology.
Inspector presentation of large collections must respect the same scalability expectations as the graph surface.
Scribe Contract

Scribe is Narrative Workbench's integrated Papyrus editing and language-intelligence environment.

It is not a Papyrus runtime simulator.

Keep these confidence layers distinct:

Parse / syntax understanding
Semantic intelligence
Observed/source-derived API knowledge
Compiler verification
Runtime behavior

One does not automatically prove the next.

Rules:

PluginBench-contained source ownership remains explicit.
Dirty documents survive non-destructive refreshes.
Destructive replacement resolves dirty state explicitly.
Save acknowledges only the exact text/version written.
Compiler verification certifies only the exact version compiled.
Analysis, completion, hover, signature help, and diagnostics reject stale document/workspace generations.
Recovery operations are serialized with explicit user operations.
Declared script identity matters; filenames alone are not semantic proof.
Ambiguous callable resolution remains ambiguous.
Owner/class access and instance access remain distinct.
Imports, inheritance, states, scopes, parameters, and receiver types must not be flattened into false certainty.
Curated snippets, observed usage examples, Library documentation, semantic analysis, and compiler results retain separate provenance/confidence.

Do not describe Scribe as comprehensively semantically verified until the implemented validation actually supports that claim.

Script Map Contract

Script Map inspects VMAD attachment, script ownership, fragment relationships, and Papyrus source evidence.

It does not claim to simulate script execution.

Rules:

Source Record, Attached Script, and Fragment identities remain distinct.
Connections represent attachment/ownership evidence, not inferred runtime execution.
Source availability and draft-modified state are orthogonal facts.
Opening/editing source follows PluginBench/source protection.
Editable source identity must be verified against declared Scriptname, not filename alone.
Source analysis must reject stale text/version results.
Script/call resolution must not manufacture a match from an unresolved receiver.
Shared scripts retain attachment-specific provenance where required.
Background source resolution must be generation/ownership safe.
Unsaved source text must not disappear on close without an explicit resolution path.

Where practical, shared Papyrus language intelligence should have one semantic implementation rather than divergent weaker copies.

Papyrus Library Contract

Papyrus Library is a knowledge and reference system.

It may combine:

structurally extracted signatures;
source-derived facts;
authored explanations;
observed usage;
attributed external documentation;
runtime/version metadata.

Provenance and confidence remain explicit.

Observed usage is not automatically authoritative language or runtime semantics.

Name similarity is not semantic proof.

Library knowledge may inform Scribe and Script Map, but must not cause uncertain analysis to become falsely resolved.

Skyrim Interpretation Rules

Imported Skyrim data distinguishes what is proven from what is inferred.

Where applicable preserve:

source identity;
ownership;
source order;
relationship type;
condition grouping;
comparison/operator representation;
dialogue continuation evidence;
speaker evidence;
alias evidence;
VMAD attachment presence;
script/fragment identity;
support/completeness state;
exact diagnostics.

Do not infer dialogue sequence where source topology does not prove it.

Do not fabricate speaker aliases.

Do not treat a condition as unreadable merely because it is not authorable.

Do not interpret arbitrary Papyrus behavior from VMAD attachment presence.

VMAD may be structurally described without claiming semantic understanding.

Scenes may be interpreted for narrative guidance while still requiring Creation Kit completion for spatial/package/world setup.

Structural recognition, decoding, authorability, preview evaluation, and runtime truth are different capability dimensions.

Storage and PluginBench State

Persistent project/install state must not depend irrecoverably on one absolute cache or storage path.

Moving or changing storage locations must preserve known state where possible and support appropriate:

relocate/rebase;
scan/relink;
verification;
recovery from existing files.

Do not force redundant re-download or reconstruction merely because a replaceable cache path changed.

Avoid large replaceable cache defaults in Documents.

Large replaceable data should use an explicitly chosen appropriate storage location.

PluginBench remains the safe project/workspace boundary for source protection and authored work where required by the current architecture.

Solution and Layer Responsibilities

Agents must inspect the current solution before assuming project boundaries.

Do not recreate obsolete prototype structures.

At minimum:

NarrativeWorkbench.Core

Engine-neutral imported/domain concepts and interfaces.

Must not depend on WPF, Nodify, Mutagen, Skyrim, Bethesda record types, or filesystem UI APIs.

NarrativeWorkbench.Authoring

Engine-neutral authored narrative state, validation, sessions, commands, transactions, persistence behavior, and permanent authoring identity.

Must not depend on WPF or Bethesda record types.

NarrativeWorkbench.PluginSdk

Adapter/capability contracts.

Do not overbuild plugin infrastructure without active requirements.

NarrativeWorkbench.PluginBench

Safe project/workspace ownership, protected baselines, fingerprints, draft catalog, and authoring eligibility.

NarrativeWorkbench.ReferenceFormat / NWREF

Reference/identity context.

NWREF is not narrative topology, winning-override truth, or an alternate authoring system.

Absence must remain absence.

Do not fabricate missing identities.

NarrativeWorkbench.Bethesda.Skyrim

Skyrim-specific interpretation, projection, capability analysis, CTDA handling, VMAD evidence, and future export planning.

Bethesda-specific types stay here or in explicitly Bethesda-specific supporting layers.

NarrativeWorkbench.App.Wpf

Desktop presentation, shell coordination, navigation, feature views, Inspectors, commands, and user interaction.

WPF does not own domain truth merely because an operation originates in a control.

Feature views may own presentation behavior and local interaction.

They must not create shadow authoring/session/mode authority.

MainWindow may coordinate shell concerns but should not regain feature presentation merely because extraction is inconvenient.

WPF Composition and Extraction Rules

Current WPF decomposition is behavior-preserving architecture work.

Extraction is not permission to redesign domain behavior.

When extracting a feature:

move existing presentation behavior intact;
keep authoritative domain/session/workspace state in its established owner;
use explicit presentation state and request channels where appropriate;
do not introduce feature-local copies of committed mode, authoring state, source/draft ownership, or graph truth;
preserve lifecycle guards;
preserve focus/navigation behavior;
preserve virtualization/realization behavior;
build and test before proceeding to the next extraction.

One extraction → verify → checkpoint → next.

Do not turn every WPF event into a command merely for architectural purity.

Do not create a message-bus framework to replace a handful of typed feature requests.

Presentation extraction should make ownership clearer, not more abstract.

Technology and Dependency Direction

Use the repository's current project configuration as authoritative.

Current baseline includes C#, .NET 10, WPF, Nodify where currently used, Mutagen for Bethesda record access, Spriggit where appropriate, xUnit, System.Text.Json, and existing project dependencies.

Do not introduce another UI framework, browser frontend, database, scripting framework, or architectural dependency unless the active work plan requires it.

Do not revive Avalonia work unless explicitly requested.

Before changing project references:

inspect the solution;
inspect existing references;
preserve engine-neutral boundaries;
avoid circular dependencies;
justify the new dependency.

At minimum:

Core never references App.Wpf or Bethesda.Skyrim.
Authoring does not depend on WPF.
PluginSdk does not reference App.Wpf.
Skyrim-specific types do not enter Core or Authoring contracts.
UI code does not become authoritative domain state.
Coding and Safety Rules
Enable nullable reference types.
Treat compiler warnings seriously.
Prefer immutable records/value objects where appropriate.
Prefer explicit ownership, identity, revision, and generation.
Avoid global mutable state.
Use asynchronous APIs for filesystem/long-running operations where practical.
Include cancellation for expensive or externally owned operations.
Do not swallow exceptions.
Preserve useful diagnostic reasons.
Prefer deterministic serialization.
Prefer installation-independent tests.
Never overwrite source plugin files.
Never write into Skyrim Data during ordinary authoring.
Never silently infer load order.
Never fabricate source identity to make validation pass.
Never silently resolve ambiguous imported relationships.
Never convert missing reference context into valid identity.
Never regenerate permanent IDs during redo, hydration, projection, or repair.
Never change .nwdraft merely to solve a presentation problem.
Never add a new persisted contract without identifying why existing contracts cannot represent the required authoring meaning.
Never perform unrelated cleanup during a bounded correctness repair unless required for that repair.
Deferred Boundaries

Unless explicitly activated by a new work plan, do not begin:

ESP/ESM/ESL output generation;
automatic FormKey allocation;
Skyrim stage-index allocation;
numeric quest-alias allocation;
QUST/ALIAS/DIAL/INFO/CTDA/SCEN generation;
arbitrary VMAD/Papyrus generation;
Creation Kit Scene construction;
load-order/winning-override reconstruction;
arbitrary Papyrus runtime simulation;
AI-generated dialogue or automatic story generation;
browser frontend work;
Avalonia parity work;
speculative major authoring-model redesign.

Future Skyrim export remains staged conceptually as:

Narrative document
    ↓
Capability analysis
    ↓
Validated export plan
    ↓
User inspection
    ↓
Future explicit generation

Only explicit adapter/export work may introduce engine allocation.

Agent Working Rules

Before making changes:

Read this file.
Read the current bounded work plan or user request.
Inspect the current repository rather than assuming an older architecture.
Identify the authoritative owner of the affected state.
Identify relevant source/draft, identity, revision, generation, and lifecycle boundaries.
Determine whether the task is a repair, extraction, or new capability.
Report architectural contradictions before coding through them.
Preserve source-plugin immutability and permanent authoring identity.
Make the smallest coherent change satisfying the task.
Add focused regression tests.
Build and run focused tests.
Run the full solution test suite before declaring completion.
Report what changed, what was verified, and what remains deliberately deferred.
During Alpha Hardening

When a nearby defect is discovered:

do not automatically fix it;
determine whether it blocks the current repair;
if it does not block the repair, report it separately;
do not turn the current task into a subsystem rewrite.

When an implementation contradicts an invariant in this file:

Stop and report the contradiction rather than silently redesigning the architecture.

When a test fails:

investigate whether the failure is caused by the current change;
do not dismiss it because it appears unrelated;
do not claim a fully green suite when a test failed;
distinguish confirmed regressions from unrelated/flaky/environmental failures.

When a task is complete:

Do not continue implementing merely because additional improvements are apparent.

Alpha-Hardening Acceptance Standard

A repair is complete when:

problem reproduced or code-traced
    ↓
authoritative owner identified
    ↓
smallest coherent repair implemented
    ↓
relevant uncertainty preserved
    ↓
no permanent identity regenerated
    ↓
source/draft ownership preserved
    ↓
focused regression tests pass
    ↓
full solution tests pass
    ↓
manual verification identified where automation cannot prove behavior

The goal is not merely:

“the code works.”

The goal is:

“the author can trust what Narrative Workbench shows, understand what it means, change it safely, and recover their work.”