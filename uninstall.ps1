param(
    [switch]$RemoveCertificate
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$packageName = 'CopilotFanBoost.Provider'
$certPath = Join-Path $root 'release\CopilotFanBoost.cer'
$trustScript = Join-Path $root 'trust-cert.ps1'
$expectedThumbprint = '26A6412CBCD50E02D0C83CB6A32CFDA2249F0692'

$installed = Get-AppxPackage -Name $packageName -ErrorAction SilentlyContinue
if ($installed) {
    Write-Host "Removing CopilotFanBoost.Provider version $($installed.Version)..."
    Remove-AppxPackage -Package $installed.PackageFullName
}
else {
    Write-Host 'CopilotFanBoost.Provider is not installed for the current user.'
}

$dataDirectory = Join-Path $env:LOCALAPPDATA 'CopilotFanBoost'
if (Test-Path -LiteralPath $dataDirectory) {
    Remove-Item -LiteralPath $dataDirectory -Recurse -Force
    Write-Host "Removed $dataDirectory"
}

if ($RemoveCertificate) {
    if (-not (Test-Path -LiteralPath $certPath)) {
        throw "Certificate file not found: $certPath"
    }
    if (-not (Test-Path -LiteralPath $trustScript)) {
        throw "Certificate trust script not found: $trustScript"
    }
    Write-Host 'Removing the signing certificate from LocalMachine TrustedPeople (UAC required)...'
    $powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + $trustScript + '"'), '-CertPath', ('"' + $certPath + '"'), '-Remove')
    $elevated = Start-Process -FilePath $powershell -Verb RunAs -ArgumentList $arguments -PassThru -WindowStyle Hidden
    $elevated.WaitForExit()
    Write-Host 'Certificate removal requested.'
}

$currentUserStore = @(Get-ChildItem 'Cert:\CurrentUser\TrustedPeople' -ErrorAction SilentlyContinue | Where-Object { $_.Thumbprint -eq $expectedThumbprint })
foreach ($certificate in $currentUserStore) {
    Remove-Item -LiteralPath ('Cert:\CurrentUser\TrustedPeople\' + $certificate.Thumbprint) -Force
}

Write-Host ''
Write-Host 'Uninstall complete.'
Write-Host 'If Windows still shows the Copilot key target as 风扇强冷开关 / FanBoost, set it to Search or Right Ctrl in Settings.'
