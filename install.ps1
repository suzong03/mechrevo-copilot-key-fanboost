param(
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$msix = Join-Path $root 'release\CopilotFanBoost.Provider.msix'
$certPath = Join-Path $root 'release\CopilotFanBoost.cer'
$trustScript = Join-Path $root 'trust-cert.ps1'
$packageName = 'CopilotFanBoost.Provider'
$targetVersion = [Version]'2.0.1.0'
$expectedThumbprint = '26A6412CBCD50E02D0C83CB6A32CFDA2249F0692'

if (-not (Test-Path -LiteralPath $msix)) {
    throw "Package not found: $msix"
}
if (-not (Test-Path -LiteralPath $certPath)) {
    throw "Certificate not found: $certPath"
}

$certificate = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($certPath)
if ($certificate.Thumbprint -ne $expectedThumbprint) {
    throw "Unexpected certificate thumbprint: $($certificate.Thumbprint)"
}

$trusted = @(Get-ChildItem 'Cert:\LocalMachine\TrustedPeople' -ErrorAction SilentlyContinue | Where-Object { $_.Thumbprint -eq $expectedThumbprint })
if ($trusted.Count -eq 0) {
    if (-not (Test-Path -LiteralPath $trustScript)) {
        throw "Certificate trust script not found: $trustScript"
    }
    Write-Host 'The package signing certificate is not trusted yet. A UAC prompt will appear once.'
    $powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + $trustScript + '"'), '-CertPath', ('"' + $certPath + '"'))
    try {
        $elevated = Start-Process -FilePath $powershell -Verb RunAs -ArgumentList $arguments -PassThru -WindowStyle Hidden
        $elevated.WaitForExit()
    }
    catch {
        throw "Certificate trust was not granted. Run install.cmd again and approve the UAC prompt. Original error: $($_.Exception.Message)"
    }
    $trusted = @(Get-ChildItem 'Cert:\LocalMachine\TrustedPeople' -ErrorAction SilentlyContinue | Where-Object { $_.Thumbprint -eq $expectedThumbprint })
    if ($trusted.Count -eq 0) {
        throw 'Certificate could not be installed into LocalMachine TrustedPeople.'
    }
}

$installed = Get-AppxPackage -Name $packageName -ErrorAction SilentlyContinue
if ($installed -and -not $Force) {
    $installedVersion = [Version]$installed.Version
    if ($installedVersion -ge $targetVersion) {
        Write-Host "CopilotFanBoost.Provider is already installed (version $installedVersion)."
    }
    else {
        Write-Host "Updating CopilotFanBoost.Provider from $installedVersion to $targetVersion..."
        Add-AppxPackage -Path $msix
    }
}
else {
    if ($installed -and $Force) {
        Write-Host "Removing existing CopilotFanBoost.Provider version $($installed.Version)..."
        Remove-AppxPackage -Package $installed.PackageFullName
    }
    Write-Host "Installing CopilotFanBoost.Provider version $targetVersion..."
    Add-AppxPackage -Path $msix
}

$installed = Get-AppxPackage -Name $packageName -ErrorAction Stop
$familyName = $installed.PackageFamilyName
$aumid = "$familyName!FanBoostProvider"
Write-Host ''
Write-Host 'Installation complete.'
Write-Host "Package: $($installed.PackageFullName)"
Write-Host "AUMID:   $aumid"
Write-Host ''
Write-Host 'Select it in Windows Settings:'
Write-Host '  Settings > Bluetooth & devices > Keyboard > Customize Copilot key'
Write-Host '  > Open app > 风扇强冷开关 (FanBoost on non-Chinese Windows)'
Write-Host ''
Write-Host 'The old keyboard-hook daemon is not installed by this package.'
