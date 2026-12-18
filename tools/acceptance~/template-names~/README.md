# Offline paired-template compilation regression

Program.cs is a standalone Roslyn 4.3.1 executable, outside Unity import and the package archive.
It compiles each accepted name's actual step and Settings templates together, runs the actual
Bootstrap catalog generator, emits the result, and verifies public metadata names and base types
under C# 9 and the installed Roslyn's latest profile. It invokes the compiled real authoring
validator and tests the actual creation-action and declaration guard. The boundary shim supplies
the native action base, Refresh, Application path, CompilationPipeline/PackageInfo data and the
Unity tool resolver. The guard still launches real hidden, isolated dotnet/csc processes and
executes the real declaration probe with Unity's bundled Roslyn. No model contracts are stubbed.

Arguments are: candidate root, compiled Editor assemblies directory, Unity project root,
test-data directory, output JSON path. The data directory contains valid-names.json,
invalid-names.json and references.json (an array of real reference assembly absolute paths,
taken from the Unity Editor response file). It retains generated source in data/outputs.

Build this executable against the .NET reference pack, Microsoft.CodeAnalysis.dll,
Microsoft.CodeAnalysis.CSharp.dll and this candidate's published Bootstrap generator DLL.
Copy those Roslyn and generator DLLs beside the executable and use a matching runtimeconfig.
The compiled Editor and Editor.Tests assemblies must correspond to this candidate. Runtime
references are resolved from the supplied compiled directory and Unity project's ScriptAssemblies.
No Unity process or native method is executed. These are managed compilation/action-boundary
tests; Unity import, serialization, lifecycle and GUI acceptance remain separate.

The original single-pair corpus remains intact. MultiPairProbe adds SDK/Stage/Settings overlap
in both orders and across folders, three pending pairs, unrelated controls, arbitrary source
and loaded metadata declarations, escaped/Unicode names, generic arity, nested/namespaced/file
local types, inactive branches and literal/comment controls. Every rejected action checks exact
pre-existing bytes and Refresh count. Failure injection covers both file opens and probe compile
failure; no partial user pair or per-request probe cache may remain. The newest syntax controls
exercise the installed declaration parser; ordinary pair compilation retains Roslyn 4.3.1/C# 9.

All dotnet invocations must use the official dotnet_env helper and account-state guard,
isolated CLI home, TEMP/TMP and NuGet directories, with certificate generation and global-tools
PATH changes disabled, telemetry opted out and no-logo enabled. Run hidden, with a timeout.

The delivery packet contains checks.py, retained response files, exact input/reference hashes,
the corpus, results and source outputs used for the verified run. Regenerate references.json
from a supported Unity project when using a different machine; do not replace real Bootstrap
or Unity contracts with model stubs. Clean generated binaries/caches after retaining evidence.
