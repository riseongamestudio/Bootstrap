param([switch]$Check, [string]$Dotnet = 'dotnet')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'Generator~/RiseOn.Bootstrap.Generator.csproj'
$output = Join-Path $root 'Runtime/Analyzer/RiseOn.Bootstrap.Generator.dll'
$version = & $Dotnet --version
if ($LASTEXITCODE -ne 0 -or $version -ne '8.0.408') { throw 'Generator builds require .NET SDK 8.0.408 for reproducible DLL parity.' }
& $Dotnet build $project --configuration Release --nologo /p:RestoreLockedMode=true /p:PathMap="$root=/_/Bootstrap"
if ($LASTEXITCODE -ne 0) { throw 'Generator build failed.' }
$built = Join-Path $root 'Generator~/bin/Release/netstandard2.0/RiseOn.Bootstrap.Generator.dll'
if ($Check) {
    if (!(Test-Path -LiteralPath $output) -or (Get-FileHash -LiteralPath $built).Hash -ne (Get-FileHash -LiteralPath $output).Hash) { throw 'Committed generator differs from source. Run tools/build-generator.ps1.' }
} else {
    New-Item -ItemType Directory -Force (Split-Path $output) | Out-Null
    Copy-Item -LiteralPath $built -Destination $output
}
