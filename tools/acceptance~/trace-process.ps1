[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [Parameter(Mandatory=$true)][string]$Arguments,
    [Parameter(Mandatory=$true)][string]$Project,
    [Parameter(Mandatory=$true)][string]$HiddenDesk,
    [Parameter(Mandatory=$true)][string]$LogDirectory,
    [ValidatePattern('\A[A-Za-z0-9_-]{1,80}\z')][string]$Desktop = 'bootstrapper-acceptance',
    [ValidateRange(1,2147483)][int]$TimeoutSeconds = 1200
)
$ErrorActionPreference = 'Stop'
$trace = $null
$result = 125
try {
    $exePath = (Resolve-Path -LiteralPath $Exe).ProviderPath
    $projectPath = (Resolve-Path -LiteralPath $Project).ProviderPath
    $runner = Join-Path (Resolve-Path -LiteralPath $HiddenDesk).ProviderPath 'hiddendesk.cs'
    [IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($LogDirectory)) | Out-Null
    Add-Type -Path @($runner,(Join-Path (Split-Path -Parent $runner) 'UnityLifetime.cs'),(Join-Path $PSScriptRoot 'ProcessTrace.cs')) -ReferencedAssemblies System.Web.Extensions
    $trace = New-Object BootstrapperAcceptance.ProcessTrace (Join-Path $LogDirectory 'processes.jsonl')
    $result = [HiddenDesk.Runner]::Run($exePath,$Arguments,$Desktop,$TimeoutSeconds,$projectPath,(Join-Path $LogDirectory 'hidden.jsonl'),$false)
} catch {
    $_ | Out-String | Set-Content -Encoding UTF8 -LiteralPath (Join-Path $LogDirectory 'launcher-error.txt')
    Write-Error $_ -ErrorAction Continue
} finally {
    if ($null -ne $trace) {
        $trace.Dispose()
        if ($trace.Failed -and $result -eq 0) { $result = 126 }
    }
}
exit $result
