# Contribute Bootstrap

The author/reviewer read the pack revision 1 ruleset at [UPM CONTRIBUTING]( https://github.com/riseongamestudio/upm/blob/f1e29294282e631523e2fdf76ae2eb377dcba9ce/CONTRIBUTING.md ), [code]( https://github.com/riseongamestudio/upm/blob/f1e29294282e631523e2fdf76ae2eb377dcba9ce/docs/standards/code.md ), [Editor UI]( https://github.com/riseongamestudio/upm/blob/f1e29294282e631523e2fdf76ae2eb377dcba9ce/docs/standards/editor-ui.md ) and [release]( https://github.com/riseongamestudio/upm/blob/f1e29294282e631523e2fdf76ae2eb377dcba9ce/docs/standards/release.md ).

Author keeps C# BOM, CRLF, no last newline; comment American English, const PascalCase, field private/internal lowerCamelCase. All asmdef gate ODIN_INSPECTOR_4_1 except Requirements. Public is only for real consumers or extensions. The API changes are direct migration and major semver, no shim. Do not manually init the service, edit the game, change the Build Profile, or choose a replacement player to cover up errors.

## Build generator

Generator editor installs **.NET SDK 8.0.408**, runs from repo:

 ```powershell
./tools/build-generator.ps1
./tools/build-generator.ps1 -Check
dotnet restore Generator~/Tests/GeneratorChecks.csproj --locked-mode
dotnet run --project Generator~/Tests/GeneratorChecks.csproj --configuration Release --no-restore
``` 

Script checks for correct SDK version, restores from lockfile and builds netstandard2.0/Roslyn 4.3.1 deterministic, copies DLL to Runtime/Analyzer. The person who edited the source commit, lockfile, DLL and `.meta` has the label RoslynAnalyzer. CI build with SDK and compare SHA-256 DLL. Devs use packs without needing the .NET SDK. Analyzer belongs to assembly Boot; Unity applies to the Boot reference assembly. Generator skips compilation without contract. Editors keep tests out of the production catalog and check for static object, constructor, nested type, enum and factory errors.

## Check commit first

The tester running Unity batchmode has a timeout on the copy outside the repo, using the template's tooling pin:

 ```powershell
python tools/riseon.py bootstrap
python tools/riseon.py sandbox create --output D:/Temp/bootstrapper-check --source . --profile odin --odin-source C:/licensed/Sirenix --dependency com.unity.mathematics=1.3.2 --unity 'C:/Program Files/Unity/Hub/Editor/6000.7.0f1/Editor/Unity.exe' --timeout 900
python tools/riseon.py sandbox check --project D:/Temp/bootstrapper-check --targets Editor,Android,iOS --timeout 900
python tools/riseon.py check --root . --all --worktree --json-output D:/Temp/bootstrapper-lint.json
``` 

The tester installs the requirements returned by bootstrap. Test package adds `testables: ["com.riseon.bootstrap"]` to the manifest, runs `-runTests -testPlatform EditMode` then PlayMode with `-testResults` and timeout. Profile no-odin must only have diagnostic needs Odin Inspector; This is a required gate, not a pack that can run without Odin. The Unity meta-copyer generated in LocalPackages returns to the source, keeping the GUID. Do not include licensed SDKs, sandboxes or logs in the package.

Testers use EditMode/PlayMode tests for the Boot lifecycle; Check scene reload/activation/cancellation with Scene's tests when installing that pack. The tester uses probe in `tools/acceptance~` for Player compile and menu to create two scripts. This directory is not imported or exported by Unity into the package. Run after creating an Odin copy using the above recipe, with the package in the LocalPackages of the copy:

 ```powershell
python tools/acceptance~/run.py --tooling '<UPM checkout>' --project D:/Temp/bootstrapper-check --unity 'C:/Program Files/Unity/Hub/Editor/6000.7.0f1/Editor/Unity.exe' --case targets --timeout 600
``` 

The tooling controller has `riseon.unity_process` and `UnityLifetime.cs`. All cases use a common helper to manage lifetime, canonical logs and receipts; case `settings` uses D3D11 on a hidden desktop, without SwitchDesktop or opening a window on the user's desktop. Case `template` needs another available Odin copy;  `addressables` requires Addressables 4.2.0+;  `sandbox` confirms enough DLLs after compiling the PackageSandbox copy. Case `settings` tries to capture the Bootstrap page using batchmode and records the reason if Unity does not create SettingsWindow. Testers do not run probes on real working projects. Log and JSON are located in the parent project folder, receipt is in `<log>.process.json` . The probe Editor has diagnostic reflection to read internal state, separated from the runtime package.

Native tester running Android/iOS devices: dialog, callback, Back, pause/resume, stripping IL2CPP, manifest/plist/framework and collection defaults. Editor and compile Player have not confirmed native runtime. Only log metadata allowlist; report keeps the original exception for on-site diagnostics, the consumer does not send the entire payload to analytics.

Publishers check online dependencies and CI before tags; repo uses `v<version>`. Deploy and keep `[Unreleased]`, only push/tag when assigned for release.

## Sorting order

0–9999 game UI; 10000–19999 Scene curtain (default 15000, set in Scene); 20000–29999 Debug Unity; 30000–32767 native/OS emulator Editor. Bootstrapper uses 32760 for dialog, only checking the UI of the pack itself.
