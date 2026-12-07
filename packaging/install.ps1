$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$appSource = Join-Path $root 'app'

if (-not (Test-Path (Join-Path $appSource 'FlowClone.exe'))) {
    throw "FlowClone.exe was not found in the 'app' folder next to this script."
}

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\FlowClone'

Get-Process FlowClone -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 400

New-Item -ItemType Directory -Force $installDir | Out-Null
Copy-Item (Join-Path $appSource '*') $installDir -Recurse -Force

$programs = [Environment]::GetFolderPath('Programs')
$shortcutPath = Join-Path $programs 'FlowClone.lnk'
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = Join-Path $installDir 'FlowClone.exe'
$shortcut.WorkingDirectory = $installDir
$shortcut.Description = 'FlowClone dictation'
$shortcut.IconLocation = (Join-Path $installDir 'FlowClone.exe') + ',0'
$shortcut.Save()

Write-Host "FlowClone installed to $installDir"
Write-Host "Start Menu shortcut: $shortcutPath"

Start-Process (Join-Path $installDir 'FlowClone.exe')
Write-Host "FlowClone started. Look for the microphone icon in the system tray."
