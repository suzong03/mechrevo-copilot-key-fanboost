$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$script = Join-Path $dir 'FanBoostDaemon.ps1'
$pidFile = Join-Path $dir 'daemon.pid'
$stopFile = Join-Path $dir 'stop.flag'

if (-not (Test-Path -LiteralPath $script)) {
    throw "Missing $script"
}

if (Test-Path -LiteralPath $pidFile) {
    try {
        $runningPid = [int]((Get-Content -LiteralPath $pidFile -Raw).Trim())
        $running = Get-Process -Id $runningPid -ErrorAction SilentlyContinue
        if ($running) {
            New-Item -ItemType File -Path $stopFile -Force | Out-Null
            $running.WaitForExit(5000) | Out-Null
        }
    } catch {
    }
    Remove-Item -LiteralPath $stopFile -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $pidFile -Force -ErrorAction SilentlyContinue
}

$startup = [Environment]::GetFolderPath('Startup')
$shortcutPath = Join-Path $startup 'CopilotFanBoost.lnk'
$powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -STA -File `"$script`""

$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $powershell
$shortcut.Arguments = $arguments
$shortcut.WorkingDirectory = $dir
$shortcut.WindowStyle = 7
$shortcut.Description = 'Copilot key toggles the MECHREVO one-key strong cooling mode'
$shortcut.Save()
Write-Output "Startup shortcut created: $shortcutPath"

$stdout = Join-Path $dir 'daemon.out.log'
$stderr = Join-Path $dir 'daemon.err.log'
Start-Process -FilePath $powershell -ArgumentList $arguments -WorkingDirectory $dir -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr | Out-Null

$deadline = (Get-Date).AddSeconds(15)
$daemonPid = $null
while ((Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 500
    if (Test-Path -LiteralPath $pidFile) {
        $daemonPid = (Get-Content -LiteralPath $pidFile -Raw).Trim()
        break
    }
}

if ($daemonPid) {
    Write-Output "Daemon started, PID=$daemonPid"
} else {
    Write-Output "Daemon did not report a PID yet. Check fanboost.log / daemon.err.log."
}
