# Profile configuration

Open **Project Settings > RiseOn > Bootstrap** and click **Create Bootstrap settings** to save your settings. The Profiles section selects the profile you edit. The list of steps comes from the generator, so you cannot add or reorder steps. Schedule edits are made on the Bootstrap settings asset, with Undo and deferred save. An edit creates the asset at its standard path if there is none; opening the page only reads and writes no file. A scene profile links a scene GUID to a profile; the **+** button on Scene profiles binds the active scene and does not change which scene is open. A build converts the GUIDs to scene indexes in its copy of the first scene; your source scenes and settings are not written. Issues take you to the field with the problem. **Apply profile keys** generates the API.

To rename keys, click **Preview renames**, then **Refactor callers and apply keys**. CodeRename edits the previewed symbols, the code and the name mapping in one transaction, and refuses an outdated preview. **Revert last keys and callers** restores only the latest Apply, and only if all its files are unchanged since then; undo settings edits separately. You cannot delete a profile that has a scene binding or a caller.

A pack author implements `IBootStepEditor` to draw the pack's own settings for a step; `Draw` must use Undo and deferred save on that pack's asset. The boot schedule is not stored in the pack's asset. The **Editor simulation** choice (Normal, Failure, Slow) is a local test setting, and the report marks simulated runs.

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
