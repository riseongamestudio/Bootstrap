# Generator

[About overview](../README.md)

The maintainer runs tools/build-generator.ps1 with SDK 8.0.408. Project netstandard2.0/Roslyn 4.3.1 deterministic, does not package the Roslyn dependency. Unity loads the Runtime/Analyzer DLL with the RoslynAnalyzer label. CI -Check so bytes DLL rebuild with commit file.

Generator considers concrete BootStep, enum in Stages directly and IBootStepEditor of Editor. BOOT001 reports generic/inaccessible, factory missing/ambiguous, enum wrong. Static property/field concrete accessible is preferred; Next is the cache-delayed parameterless constructor. Hook registers without delay; Constructor errors are recorded by the plan before execution. Runtime hook and Editor catalog with descriptor. Assembly referencing UnityEngine.TestRunner is separated from the production catalog; Individual NUnit does not disable real step registration. The test's Metadata stage is registered independently, without building or running the SDK step.

People who change type/assembly must update predecessor IDs in the Bootstrap profile: ID is assembly:type. Dev selects predecessor from read-only catalog; runtime does not scan for type.
The generator accepts both the base BootStep return facade and collects the getter/fields in the same static storage to properly use the singleton SDK. The two different storages are still BOOT001. The maintainer runs 29 Generator~/Tests checks, including internal fields + public facade and real ambiguity.

Generated assemblies with runtime catalog callbacks declare `UnityEngine.Scripting.AlwaysLinkAssembly` unless the assembly already declares it. This makes UnityLinker process registration-only assemblies whose step types have no incoming runtime reference; the runtime initializer then roots the catalog and its factories. This is not blanket preservation of every type. Test assemblies keep explicit step registration, while their separately initialized stage metadata receives the marker. Generator checks verify compiled assembly attributes, existing owner declarations, separate framework references, and Editor/player/test boundaries. Actual managed-stripping acceptance still requires a player build and post-link inspection.
