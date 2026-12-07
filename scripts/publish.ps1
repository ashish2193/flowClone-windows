[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$Version = '1.0.0'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$distRoot = Join-Path $repo 'dist'
$packageName = "FlowClone-$Version-$Runtime"
$packageDir = Join-Path $distRoot $packageName
$appDir = Join-Path $packageDir 'app'

if (Test-Path $distRoot) {
    Remove-Item $distRoot -Recurse -Force
}

New-Item -ItemType Directory -Force $appDir | Out-Null

Write-Host "Publishing $Configuration / $Runtime ..."
dotnet publish (Join-Path $repo 'src\FlowClone\FlowClone.csproj') `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:PublishTrimmed=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -p:Version=$Version `
    -o $appDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

Copy-Item (Join-Path $repo 'packaging\install.ps1') $packageDir
Copy-Item (Join-Path $repo 'packaging\uninstall.ps1') $packageDir
Copy-Item (Join-Path $repo 'packaging\README.txt') $packageDir
Copy-Item (Join-Path $repo 'README.md') $packageDir

$zip = Join-Path $distRoot "$packageName.zip"
Compress-Archive -Path (Join-Path $packageDir '*') -DestinationPath $zip -CompressionLevel Optimal

$sizeMb = [Math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "Created $zip ($sizeMb MB)"
