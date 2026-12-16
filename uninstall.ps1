$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$script = Join-Path $dir 'FanBoostDaemon.ps1'
$pidFile = Join-Path $dir 'daemon.pid'
$stopFile = Join-Path $dir 'stop.flag'
$powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'

if (Test-Path -LiteralPath $script) {
    try {
        $offArguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -STA -File `"$script`" -Mode off"
        Start-Process -FilePath $powershell -ArgumentList $offArguments -WindowStyle Hidden -Wait | Out-Null
        Write-Output "Sent FAN_BOOST_OFF."
    } catch {
        Write-Output "Could not send FAN_BOOST_OFF: $($_.Exception.Message)"
    }
}

New-Item -ItemType File -Path $stopFile -Force | Out-Null
Start-Sleep -Milliseconds 1500

if (Test-Path -LiteralPath $pidFile) {
    try {
        $daemonPid = [int]((Get-Content -LiteralPath $pidFile -Raw).Trim())
        $process = Get-Process -Id $daemonPid -ErrorAction SilentlyContinue
        if ($process) {
            $process.WaitForExit(5000) | Out-Null
            if (-not $process.HasExited) {
                Stop-Process -Id $daemonPid -Force -ErrorAction SilentlyContinue
            }
        }
    } catch {
    }
}

Remove-Item -LiteralPath $stopFile -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $pidFile -Force -ErrorAction SilentlyContinue

$shortcutPath = Join-Path ([Environment]::GetFolderPath('Startup')) 'CopilotFanBoost.lnk'
if (Test-Path -LiteralPath $shortcutPath) {
    Remove-Item -LiteralPath $shortcutPath -Force
    Write-Output "Removed startup shortcut: $shortcutPath"
} else {
    Write-Output "Startup shortcut was not present."
}

Write-Output "Fan boost hotkey daemon stopped. You can delete the folder $dir if you no longer need it."
