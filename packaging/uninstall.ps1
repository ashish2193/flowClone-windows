$ErrorActionPreference = 'Stop'

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\FlowClone'
$shortcutPath = Join-Path ([Environment]::GetFolderPath('Programs')) 'FlowClone.lnk'

Get-Process FlowClone -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 400

if (Test-Path $installDir) {
    Remove-Item $installDir -Recurse -Force
    Write-Host "Removed $installDir"
}

if (Test-Path $shortcutPath) {
    Remove-Item $shortcutPath -Force
    Write-Host "Removed Start Menu shortcut"
}

$answer = Read-Host 'Delete local settings, logs and the saved API key? (y/N)'
if ($answer -match '^(y|yes)$') {
    $dataDir = Join-Path $env:LOCALAPPDATA 'FlowClone'
    if (Test-Path $dataDir) {
        Remove-Item $dataDir -Recurse -Force
    }

    & cmdkey.exe /delete:FlowClone/OpenRouterApiKey | Out-Null
    Write-Host "Local data and saved key removed."
}

Write-Host "FlowClone uninstalled."
