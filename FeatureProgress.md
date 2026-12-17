8_22_2026_5:10PM MDT Epic Nexus Studios 
Engineered with GPT 5.6 Codex Sol, Luna


Narrative Workbench — App Features Checklist
Status key:
- Available and implemented
- [~] Available with explicit limits or inspection-only behavior
- Deferred or unavailable
This inventory is based on the current solution, README, feature documentation, and test projects. No code or files were changed.

Application and workspace
- WPF desktop application
- [~] Avalonia application frontend with separate implementation/parity scope
- Explicit Skyrim .esp, .esm, and .esl selection
- Explicit Data-directory selection
- Read-only Mutagen plugin loading
- Quest Explorer with filtering and selection
- Quest, stage, topology, dialogue, script, and source-identity search
- Global search with Ctrl+F
- Diagnostics pane and diagnostic window
- Resizable explorer, workspace, inspector, and diagnostics areas
- Persisted UI layout preferences
- Dark semantic theme and category colors
- Reusable vector icons
- Master View/Edit workspace controls
- [~] Guarded View/Edit transitions and loading-state control synchronization remain an active stabilization area

PluginBench and project safety
- PluginBench project creation from selected plugins
- Immutable copied source baseline
- SHA-256 baseline and source fingerprint verification
- Project manifest and declared-master tracking
- Drafts and Output directories
- Publishing/deployment intent metadata
- Project eligibility checks for authoring
- Source drift detection
- Read-only Inspection Mode for directly opened plugins
- Authoring restricted to verified PluginBench projects
- Official master/reference-only handling
- Atomic manifest and project writes
- Source plugins, masters, and baselines remain unmodified

Skyrim source inspection
- Quest metadata and source identity
- Quest stages and stage log entries
- Quest aliases
- Quest objectives
- Quest flags, priority, event type, localization, and VMAD presence
- Dialogue branches and topics
- INFO records and response ordering through PreviousDialog
- Topic links through LinkTo
- Scene references and scene participation
- INFO, alias, scene, and quest conditions
- Attached scripts and structural VMAD fragments
- Source ownership and containment relationships
- Unresolved and externally linked records remain visible
- Localization state and missing-text diagnostics

Topology and narrative graph
- Read-only Bethesda topology snapshot detached from Mutagen objects
- Topology tree and relationship grid
- Incoming/outgoing relationship inspection
- Narrative Graph projection
- Dialogue Entry nodes
- NPC Response nodes
- Player Choice nodes
- Condition-gate nodes
- Terminal nodes
- Scene-transition nodes
- Unresolved source nodes
- Entry and terminal path markers
- Graph selection and centering
- Fit Graph, Center Selected, Reset Zoom, Focus Entry, and Focus Terminal
- Keyboard navigation shortcuts
- Flow and Compact layouts
- Deterministic layout and saved node positions
- Minimap support
- Semantic zoom for dense graphs
- Legend-based focus filters
- Standard and enhanced connection rendering
- View-mode source connections
- [~] Imported source topology remains conservative where order, ownership, continuation, or speaker evidence is incomplete

Dialogue Audit and Topic Info
- Dialogue Audit workspace
- Topic Info listing for imported INFO records, including overrides
- DIAL and INFO ownership evidence
- Topic text and INFO prompt shown separately
- Ordered response lines
- Response sound and idle metadata
- Behavior and recurrence flags
- Shared-response and WalkAway references
- Speaker evidence and condition evidence
- Graph inclusion and completeness state
- Navigation from Topic Info to Narrative Graph
- Navigation from Topic Info to Topology
- Navigation from Topic Info to Script Map

Quest Progress and Quest Intent
- Source Quest Progress view
- Imported stages and journal entries
- Objective inspection with targets, aliases, flags, and conditions
- Separate Workbench Story Beats
- Objective Intents
- Journal Intents
- Narrative requirements
- Cast alignment and narrative roles
- Required bindings and alias intent
- Possible outcome placeholders
- Permanent authoring identities
- Clear separation between Story Beats and Skyrim stage numbers
- [~] No automatic objective-to-stage or Papyrus-driven progress inference

Manual authoring
- Engine-neutral NarrativeAuthoringDocument
- Draft-new quests
- Source-backed draft overlays
- Dialogue Entry creation
- NPC Response creation
- Player Choice creation
- Condition creation
- Terminal creation
- Dialogue text editing
- Title overrides
- Author notes
- Terminal kinds including End Dialogue and Return/Exit
- Draft node deletion
- Draft connection creation/removal
- Source identity and original values preserved
- Source-backed Revert Draft Changes
- [~] Shared, ambiguous, unsupported, or protected source structures remain read-only

Narrative Flow and Guided Flow
- Manual conversation editor
- Guided Narrative Flow editor
- Shared authoring contracts between guided and manual workflows
- Participant and speaker selection
- Conversation title
- Story-beat placement
- Custom placement description
- Necessity choices
- Occurrence choices
- Narrative reset trigger
- Flat AllOf and AnyOf availability groups
- Satisfaction declarations
- Declarative progression effects
- Action intents
- Scene intents
- Review-before-commit workflow
- Transactional cancellation
- Contextual guidance and first-use help
- Human-facing vocabulary and explanations
- Guided content immediately editable through Graph, Inspector, and Flow editors
- Permanent-ID-preserving undo/redo

Dialogue Menus and Player Choices
- Dialogue Menu authoring
- Permanent menu identity
- Ordered choice membership
- Choice text editing
- Reoffer policies
- Narrative reset trigger references
- Menu return and transition relationships
- Compound Choice Stack graph presentation
- Expanded underlying choice-node view
- Choice ordering through graph or Inspector
- Choice response paths
- Terminal choice paths
- Session-only choice preview
- [~] Preview does not evaluate CTDA, Papyrus, runtime variables, scenes, or scheduling

Conditions
- Unified definition-driven Condition Library
- Typed condition parameters
- Condition category browsing and search
- Comparison operators
- Run-on target handling
- Condition explanations and graph titles
- Exact engine-expression display
- Structured validation
- Supported Skyrim condition definitions
- CTDA/source provenance distinction from Papyrus
- Resolved, unresolved, absent, partial, unsupported, and invalid states
- Safe formatting for Mutagen link/reference wrappers
- GetDistance CTDA support
- Raw/canonical source identity preservation
- Condition Gate connections
- Ordered flat condition groups
- [~] Nested Boolean authoring and broad arbitrary-function authoring are unavailable
- CTDA record generation

Inspector and editing support
- Details, Draft, and Source inspector tabs
- Ownership and semantic-support badges
- Validation severity and fix hints
- Source diagnostics with exact evidence
- Draft-only editable fields
- Modify in Draft for fully recognized conditions
- Source-backed NPC Response and Player Choice overlays
- NPC Response speaker evidence states
- NPC speaker palette coloring for uniquely resolved speakers
- [~] Ambiguous/unresolved/partial speakers retain diagnostic styling
- [~] Node-level edit readiness and selection behavior have had known WPF regression work

NPC and reference evidence
- Plugin Persistent NPC index
- NPC Connections evidence
- NPC-to-quest association analysis
- Speaker resolution using quest/dialogue evidence
- NWREF fallback for actor, alias, and placed-reference context
- Speaker evidence provenance
- Speaker Resolved, Ambiguous, and Unresolved states
- Actor Search
- Actor base versus placed-reference distinction
- Unique-only and placed-only filters
- Actor metadata such as race, voice, editor ID, and placement count
- Explicit participant source-context review
- Draft-owned cast and role creation from resolved source identity
- Master/reference-backed participant safety checks
- Asynchronous, cancellable participant source review

NWREF Reference Library
- NWREF v2 identity cache
- GZip JSON format
- Source fingerprinting
- Cache validity and stale-source detection
- Corrupt, unsupported, duplicate, incomplete, and source-unavailable states
- Scoped loading of selected plugin and declared masters
- Canonical Player identity handling
- Actor index
- Reference Library status UI
- Standalone WPF NWREF Builder
- Standalone Avalonia NWREF Builder
- Atomic verified cache creation
- [~] NWREF does not contain quest topology, dialogue flow, conditions, or winning overrides

Script Map and Papyrus
- Script Map for VMAD attachments
- Quest, INFO, scene, phase, and alias script relationships
- Script and fragment ownership mapping
- Loose .psc source discovery
- Read-only Papyrus source viewer
- Declaration and call listing
- Fragment-function navigation
- Source-span navigation
- Catalog and inheritance resolution
- Local, inherited, catalog-resolved, ambiguous, unresolved, and unavailable states
- Papyrus syntax analysis
- Papyrus Knowledge Library
- Definition synthesis and evidence labels
- SKSE symbol labeling
- Code Source catalog selection and loose-source scanning
- NWMap structural VMAD observations
- NWMap loose-source call observations
- NWMap lexical control-flow observations
- [~] Papyrus evidence is structural/lexical; runtime behavior is not inferred
- [~] BSA-contained source requires external extraction
- [~] Compiled .pex files are not decompiled

Persistence and recovery
- .nwdraft version 13
- Deterministic UTF-8 JSON draft persistence
- Atomic temporary-file save
- Save/reopen validation
- Legacy draft migration in memory
- Source path and fingerprint retention
- Draft workspace state restoration
- Source-drift decisions
- Orphan preservation for missing source nodes
- Identity-preserving undo/redo
- Dirty-state tracking
- Save/discard/cancel prompts
- [~] Command history is session-only and is not persisted across restarts

Explicitly unavailable or deferred
- Skyrim plugin export
- Patch-plugin generation or writing
- QUST, ALIAS, DIAL, INFO, CTDA, SCEN, or VMAD generation
- Papyrus generation, compilation, or export
- VMAD mutation
- Creation Kit scene construction
- Stage-number or numeric-alias allocation
- FormKey allocation for authored content
- Active load-order discovery
- Winning-override conflict resolution
- General game-installation discovery
- BSA archive scanning/extraction
- .pex decompilation
- Automatic narrative-intent inference
- AI-generated dialogue or story generation
- Nested authored Boolean condition trees
- Broad arbitrary Papyrus interpretation
- Full source-backed rebase/merge workflow
- Full source-plugin dialogue extension/export workflow
- Completed 3B4 outcomes and consequences
- Rewards, relationship effects, inventory/world-state effects, cleanup, and quest chaining
- Spriggit integration
- Generalized multi-engine dialogue export