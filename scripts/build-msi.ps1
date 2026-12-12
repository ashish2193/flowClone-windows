[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$Version = '1.0.0'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $repo 'dist'
$payload = Join-Path $dist 'msi-payload'
$msi = Join-Path $dist "FlowClone-$Version-$Runtime.msi"

if (Test-Path $payload) {
    Remove-Item $payload -Recurse -Force
}

New-Item -ItemType Directory -Force $payload | Out-Null

Write-Host "Publishing self-contained payload ..."
dotnet publish (Join-Path $repo 'src\FlowClone\FlowClone.csproj') `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:PublishTrimmed=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -p:Version=$Version `
    -o $payload

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

$wix = Get-Command wix -ErrorAction SilentlyContinue
if (-not $wix) {
    throw "WiX was not found. Install it once with: dotnet tool install --global wix"
}

Write-Host "Building MSI ..."
wix build (Join-Path $repo 'packaging\FlowClone.wxs') `
    -arch x64 `
    -o $msi `
    -d PayloadDir="$payload" `
    -d Version="$Version"

if ($LASTEXITCODE -ne 0) {
    throw "wix build failed with exit code $LASTEXITCODE"
}

$sizeMb = [Math]::Round((Get-Item $msi).Length / 1MB, 1)
Write-Host "Created $msi ($sizeMb MB)"
