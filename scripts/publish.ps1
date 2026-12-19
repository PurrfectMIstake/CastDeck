<#
.SYNOPSIS
    Publishes CastDeck as a self-contained, single-file Windows x64 executable into dist\.
.DESCRIPTION
    The output has no runtime prerequisites: the .NET runtime, WPF, and the Android platform-tools
    ADB binaries are all bundled inside dist\CastDeck.exe.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
#>
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$DotNet = 'dotnet',
    [string]$Output
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Output)) {
    $Output = Join-Path $root 'dist'
}

$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

& $DotNet publish (Join-Path $root 'src\CastDeck\CastDeck.csproj') `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $Output `
    --nologo
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$exe = Join-Path $Output 'CastDeck.exe'
if (Test-Path $exe) {
    $sizeMb = [Math]::Round((Get-Item $exe).Length / 1MB, 1)
    Write-Host "Published $exe ($sizeMb MB)"
}
exit 0
