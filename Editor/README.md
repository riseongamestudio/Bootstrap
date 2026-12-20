# Profile configuration

Dev opens Project Settings > RiseOn > Bootstrap, creates settings to save. Profiles select the profile being edited; The step list from the generator is read-only. Dev adjusts schedule by Undo/deferred save on Bootstrap asset. Edit and create standard assets if they do not exist; Open a page that only reads and does not write the file. Scene profiles hold the scene GUID and profile; Bind active scene does not change the currently open scene. Build bake GUID to index in the first scene; source scene/settings are not recorded. Issues lead to error fields; Apply profile keys to generate API.

Dev renames keys using Preview renames then Refactor callers and apply keys. CodeRename edits the previewed symbol and code/mapping in one transaction; Outdated previews are blocked. Revert last keys and callers only recover the most recent Apply when all files are intact after Apply; Undo individual settings. Delete profiles with blocked binding/caller.

The package author wrote IBootStepEditor to draw his own business; Draw must use the Undo/deferred save of that asset pack. The calendar is not recorded in the owner pack. Editor simulation Normal/Failure/Slow is a local test configuration; report records the emulator source.

## Headless AI CLI

Unity 6000.7.0f1 and `ODIN_INSPECTOR_4_1` are required. Discover the typed actions with `unity command riseon actions --pack bootstrap`.

| Action | Input | Behavior |
| --- | --- | --- |
| `bootstrap.settings.create` | `{}` | Uses the production Create Settings method. Keeps an existing project-owned Resources settings asset. Rejects duplicate owners, occupied canonical paths and package-owned settings. |
| `bootstrap.profiles.apply` | `{}` | Applies profile keys already authored in settings using the production transaction. Supports initial generation, additions and artifact repair. Missing persisted settings, invalid names, existing member renames and removals fail before writing. |

Run `unity command riseon run --action bootstrap.settings.create --input '{}' --mode preview` first. Preserve the complete returned plan, then pass it as `--input` with `--mode apply`, its `revision` as `--expected-revision` and a stable `--request-id`. Use the same protocol for `bootstrap.profiles.apply`. Both actions are headless mutations; neither opens windows nor asks modal questions. Core's typed parser rejects undeclared input members.

The preview lists changed profile source/asmdef/mapping, the local `Library/RiseOn/Bootstrap/Revert.json` checkpoint and missing Unity metadata for imported files/folders. Generated profile artifacts have exact before/after byte hashes. Unity-generated assets/metadata and the checkpoint leave the predicted after-hash empty; Apply fills the actual hash. Preview does not create settings or generated files.

Project revisions include unsaved Bootstrap authoring. Apply also checks the previewed authoring and local checkpoint, so a stale plan cannot authorize later edits. Fresh repeated requests return `noOp` without rewriting artifacts or the last checkpoint. After a changed profile Apply, wait for compilation and collect issues again. The existing settings UI provides Revert for the last profile transaction; these actions do not advertise Unity Undo. Creating/editing profile rows and schedules remains authoring work and is not silently inferred by Apply.

Existing member renames and removals require the production Preview/Refactor workflow separately. Core's current symbol analyzer can display a progress dialog in a normal Editor; the headless adapter rejects these changes before invoking it. It never silently falls back to UI or rewrites callers.
