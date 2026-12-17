# WPF Author-Facing Vocabulary Inventory

This inventory covers the WPF Narrative Flow, Guided Narrative Flow, Quest
Intent, Quest Progress, Actor Search, and relevant Narrative Graph Inspector
surfaces. Authoring contracts retain their technical names; presentation is
owned by `NarrativeFlowDisplayText`.

## Raw Type Or Object Leaks

- `ConversationSatisfaction { ... }` was rendered by the Narrative Flow list
  through the record-generated `ToString()`. It now uses a readable kind and
  target summary.
- `NarrativeFlowChoice<T>`, `ParticipantOption`, `ChoiceOption`,
  `AvailabilityOption`, and `ProgressionOption` are safe where XAML explicitly
  binds `Label` or `DisplayLabel`. `NarrativeFlowChoice<T>.ToString()` now also
  returns its label as a defensive fallback.
- `GuidedParticipantSelection` remains a transaction/request contract and is
  not displayed directly.

## Raw Enum Names

Previously exposed directly:

- Quest Intent: `NarrativeAlignment`, `NarrativeRoleKind`, and
  `OutcomeDirection`.
- Quest Progress: `NarrativeProgressState`, `StoryBeatRelationshipKind`, and
  `ObjectiveImportance`.
- Actor Search: `SkyrimActorSourceScope`, `SkyrimActorRepresentation`,
  `NwrefActorRecordKind`, and `NwrefActorUniquenessState`.
- Narrative Graph Inspector: `AuthoringTerminalKind`,
  `ConditionRunOnTargetKind`, `AuthoringComparisonOperator`, and
  `ConditionLogicOperator`.

Examples included `RepeatableWhileAvailable`, `CustomOrUndecided`,
`UniqueActorConfirmed`, `PartialSuccess`, `BranchesTo`, `CombatTarget`, and
`GreaterThanOrEqual`. These surfaces now request labels from the central
presentation catalog.

## Architecture-Facing Labels

The following labels described internal structure more than author intent:

- `Dialogue membership and local order` is now `Conversation dialogue`.
- `Availability (optional flat group)` is now
  `When this conversation is available (optional)`.
- `Satisfaction (optional)` is now
  `What completes this conversation (optional)`.
- `Progression effect (optional)` is now `What happens afterward (optional)`.

Technical terms remain in supporting explanations when they clarify ownership
or limitations, but are not the primary question presented to an author.

## Good Human-Facing Labels Already In Use

The 3B3B.2 catalog already translated these concepts well and they remain the
canonical wording:

- `Before a story beat`, `During a story beat`, `After a story beat`;
- `Persistent / ambient`, `Custom / undecided`;
- `Required`, `Gate`, `Optional`, `Alternative`, `Reactive`;
- `Once per story beat`, `Repeatable while available`;
- `All conditions`, `Any condition`;
- readable predicate, satisfaction, progression, target, and terminal labels.

Guided Flow also already uses useful author questions such as `Who`, `What is
this exchange?`, `Where does it belong?`, `How necessary is it?`, and `How
often may it happen?`.

## Tooltips And HelpText Worth Reusing

- Availability is separate from necessity and does not itself advance story.
- Satisfaction records what fulfills a conversation's narrative purpose.
- Progression effects express narrative-state changes without choosing CTDA,
  VMAD, or Papyrus.
- Terminal behavior is author intent, not fabricated Bethesda continuation.
- Action intent does not generate a script or VMAD.
- Scene intent still requires Creation Kit spatial, package, marker, and phase
  setup.
- Story Beat identities are authored identities, not Skyrim stage numbers.
- Actor Search contributes source identity without copying source ownership.

Each canonical choice now supplies a label, short description, and reusable
long help text. When no separate long explanation is required, the description
is reused.

## Duplicate Or Inconsistent Wording

- `Repeatable while available` and the proposed shorter `Repeat while
  available` described the same occurrence. The existing 3B3B.2 wording is
  retained because it reads as a state alongside the other occurrence values.
- `Importance` is used for objective priority while `Necessity` is used for a
  conversation's role in progression. They are distinct and should not be
  substituted for one another.
- `Satisfaction`, `completion`, and `progression` were sometimes adjacent
  without explaining their boundaries. Primary section labels now ask what
  completes the conversation and what happens afterward.
- `Alias`, `role`, and actor identity remain distinct. Human labels may say
  `quest role` where that is the intended author concept; source/adapter detail
  may still say `quest alias` when it describes actual Skyrim evidence.

## Canonical Presentation Boundary

`NarrativeFlowDisplayText` is the WPF presentation catalog. Controls should use:

- `NarrativeFlowChoice<T>.Label` for visible option text;
- `Description` below the selected control;
- `LongHelpText` for tooltips and `AutomationProperties.HelpText`;
- `NarrativeFlowDisplayText.Label(value)` for read-only enum cells and details;
- `NarrativeFlowDisplayText.Summary(value)` for compound domain rows.

New author-facing enum values must be added explicitly. Falling back to a raw
enum or record representation is not an acceptable final presentation.
