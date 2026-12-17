# PluginBench Protected Project Workspaces

## Purpose

PluginBench gives Narrative Workbench an explicit, protected project boundary.
Directly opened Bethesda plugins remain read-only inspection sources. Authoring
is enabled only after an eligible plugin is deliberately imported into a
Workbench-owned project.

No ESP, ESL, or ESM writer is present. PluginBench creates a verified baseline,
draft storage, metadata, and an empty location reserved for future output.

## Default directory structure

The default data root is:

```text
<Documents>/Narrative Workbench/
```

It may be overridden with `NARRATIVE_WORKBENCH_DATA_ROOT`. Skyrim Special
Edition projects use:

```text
<DataRoot>/
  SkyrimSE/
    PluginBench/
      <SanitizedProjectName>-<ProjectIdPrefix>/
        Source/
          MyQuestMod.esp
        Drafts/
        Output/
        project.json
```

The project ID is a generated GUID. The folder suffix prevents collisions
between projects with the same display name. Internal manifest paths are
relative, path traversal is rejected, and PluginBench cannot be configured
inside a selected game `Data` directory.

## Immutable Source baseline

`Source/<PluginFilename>` is baseline evidence, not a mutable working plugin.
Import copies the original through read-only input, calculates SHA-256 for both
files, and promotes the project only when the bytes match. The baseline receives
the Windows read-only attribute.

Workbench never:

- writes or saves a plugin over the baseline;
- replaces the baseline from the original;
- replaces the original from the baseline;
- uses the baseline as a draft or future output target;
- silently repairs external baseline changes.

`Drafts/` is the default location for project `.nwdraft` files. `Output/`
remains empty and is reserved for future generated plugins, which must use a
distinct filename. Plugin export is not implemented.

When a valid project is open, supported existing NPC Response and Player Choice
text can be revised directly in Edit Mode. These revisions are stored in the
project draft and retain the original source identities; neither `Source/` nor
the original plugin is modified. Existing conditions and source connections
remain read-only until Workbench can map their ownership unambiguously.

## Import eligibility

The Skyrim adapter, rather than the engine-neutral project library, decides
eligibility from Mutagen header metadata and an official-file registry.

Importable:

- ordinary ESP plugins;
- ESL/light plugins, with light metadata retained;
- third-party or user-authored ESM plugins not identified as official masters.

Reference-only official Skyrim masters:

- `Skyrim.esm`
- `Update.esm`
- `Dawnguard.esm`
- `HearthFires.esm`
- `Dragonborn.esm`

Matching is case-insensitive. An ESM is not considered official merely because
it has an `.esm` extension. A master with no declared masters and an unknown
filename fails closed because a renamed official root master cannot be
distinguished reliably. Unknown adapters and uncertain metadata also fail closed.
Protected masters remain available for read-only inspection and NWREF identity
resolution.

## Import workflow

Use **File > Import Plugin to PluginBench**:

1. Select an ESP, ESL, or ESM.
2. Workbench reads ModKey, header flags, master/light state, and declared
   masters without enumerating records.
3. The Skyrim import policy evaluates eligibility.
4. Workbench proposes a project name.
5. A unique staging project is created.
6. The plugin is copied into `Source/` and SHA-256 verified.
7. `project.json` is written through a temporary file and reopened.
8. The complete staging directory is promoted and reopened.
9. The verified baseline opens in Narrative Workbench.

The original path is never renamed, moved, deleted, or opened for writing.
Failed and canceled imports remove incomplete staging data.

## Manifest

`project.json` is deterministic, versioned JSON containing:

- manifest version, generated project ID, display name, and adapter ID;
- creation and last-opened UTC timestamps;
- original absolute path, filename, ModKey, size, timestamp, and SHA-256;
- relative baseline path, size, timestamp, and SHA-256;
- extension/type, header flags, master state, and light state;
- declared masters and eligibility result/reason;
- relative `Drafts` and `Output` paths.
- publishing/deployment intent, including planned output masters, required
  dependencies, relative-order constraints, optional group hints,
  compatibility notes, incompatibilities, evidence, reason, and status.

Raw Mutagen objects are never serialized. Unsupported versions, corrupt
documents, missing required fields, escaping internal paths, and path collisions
are rejected.

Manifest format v2 adds publishing intent. Version 1 manifests remain readable
and migrate in memory: their declared masters become proven required
dependencies and the initial planned output-master list. Opening an old project
does not silently rewrite `project.json`.

## Publishing and deployment intent

PluginBench records future publishing requirements without performing
deployment. Dependencies read from the source header are marked proven. Future
authored references and adapter requirements can add required dependencies;
user-authored before/after rules, group hints, compatibility notes, and
incompatibilities must retain evidence and a reason.

Validation reports self-dependencies, dependencies absent from the planned
output-master list, contradictory before/after constraints, missing reasons,
invalid or unresolved intent status, protected official output targets, and
inconsistent Skyrim light metadata. Full ESL FormID-capacity validation remains
deferred until generated records exist.

This is not a load-order resolver. Workbench does not read the installed load
order, choose winning overrides, infer compatibility from record overlap,
invent LOOT groups, or emit LOOT metadata. xEdit/LOOT remain the appropriate
tools for conflict analysis and deployment. Invalid planning metadata remains
readable so it can be diagnosed rather than making a project inaccessible.

## Inspection and authoring modes

**Open Plugin / Load** is Inspection Mode:

- any supported plugin may be inspected read-only;
- no copy occurs automatically;
- Edit Mode offers import for eligible files;
- official masters remain reference-only.

**Open PluginBench Project** validates `project.json`, resolves internal paths,
verifies the baseline hash, and loads the baseline. A valid eligible baseline
enables Edit Mode. A changed baseline may be acknowledged for inspection only;
Edit Mode remains disabled.

## Source status and drift

Original source and baseline status are independent.

Original source:

- `Unchanged`
- `Changed`
- `Missing`
- `Unavailable`

PluginBench baseline:

- `Valid`
- `ChangedExternally`
- `Missing`
- `Corrupt`

Original timestamp and size are checked before hashing when possible. Original
drift never updates the baseline. Baseline drift never triggers repair and
blocks authoring. Project details show both paths, fingerprints, and statuses.

Reimport and rebasing are deferred. A changed original can be imported as a new
project; existing projects containing drafts are never overwritten.

Automated tests use generated byte files and abstract metadata readers; no
Bethesda game assets are committed. The Mutagen header reader is therefore
covered by normal compilation and requires a manual integration pass with a
legally owned plugin.

## Draft association

Current `.nwdraft` format version 13 stores the PluginBench project ID, manifest
path, project-relative baseline path, permanent authoring identities, 3B1 quest
key/title data, the 3B2 Quest Intent aggregate, and the 3B3A Narrative Flow
foundation. Project drafts default to
`Drafts/`.
When reopened, Workbench locates and validates the project first, then attaches
the draft to its baseline.

Version 1 and 2 drafts remain readable. They open through their legacy source
path in read-only mode with guidance to import the source into PluginBench.
Workbench does not silently rewrite or attach old drafts to a project.

## Draft-new quests

**New Quest** is available only after the project baseline has been verified and
the import policy permits authoring. A draft-new quest belongs to the
PluginBench project rather than to a fabricated source record. Its
`AuthoringQuestId` and nested cast, role, and alias IDs survive save/reopen and
identity-preserving undo/redo.

`AuthoringKey` uniqueness is enforced across the project using ordinal,
case-insensitive comparison. It is not a Bethesda EditorID. No QUST, ALIAS,
DIAL, INFO, CTDA, stage number, FormKey, VMAD, or plugin output is generated by
3B1.

## Example

1. Open the Skyrim `Data` folder.
2. Select `MyQuestMod.esp`.
3. Choose **Import Plugin to PluginBench**.
4. Workbench copies it to
   `SkyrimSE/PluginBench/MyQuestMod-<id>/Source/`.
5. Drafts save to
   `SkyrimSE/PluginBench/MyQuestMod-<id>/Drafts/`.
6. Future generated plugins will go to
   `SkyrimSE/PluginBench/MyQuestMod-<id>/Output/`.
7. The original Data-folder plugin remains untouched.
