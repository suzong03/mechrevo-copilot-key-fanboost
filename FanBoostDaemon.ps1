param(
    [ValidateSet('run', 'on', 'off')]
    [string]$Mode = 'run'
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$sourcePath = Join-Path $dir 'FanBoostDaemon.cs'

if (-not (Test-Path -LiteralPath $sourcePath)) {
    throw "Missing source file: $sourcePath"
}

$source = Get-Content -LiteralPath $sourcePath -Raw -Encoding UTF8
Add-Type -TypeDefinition $source -ReferencedAssemblies @('System.Core')

if ($Mode -eq 'on') {
    [CopilotFanBoost.DaemonEntry]::SendFanOn()
    exit 0
}
if ($Mode -eq 'off') {
    [CopilotFanBoost.DaemonEntry]::SendFanOff()
    exit 0
}

[CopilotFanBoost.DaemonEntry]::Run($dir)
