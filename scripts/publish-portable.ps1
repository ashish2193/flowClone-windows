[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$Version = '1.0.0'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $repo 'dist'
$out = Join-Path $dist 'portable'
$exe = Join-Path $dist "FlowClone-$Version-$Runtime-portable.exe"

if (Test-Path $out) {
    Remove-Item $out -Recurse -Force
}

Write-Host "Publishing single-file executable ..."
dotnet publish (Join-Path $repo 'src\FlowClone\FlowClone.csproj') `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:PublishTrimmed=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -p:Version=$Version `
    -o $out

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

$built = Join-Path $out 'FlowClone.exe'
if (-not (Test-Path $built)) {
    throw "FlowClone.exe was not produced in $out"
}

Copy-Item $built $exe -Force

$sizeMb = [Math]::Round((Get-Item $exe).Length / 1MB, 1)
Write-Host "Created $exe ($sizeMb MB)"
