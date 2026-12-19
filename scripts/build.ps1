<#
.SYNOPSIS
    Builds the CastDeck WPF app (Debug by default).
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\build.ps1 -Configuration Release
#>
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [string]$DotNet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

& $DotNet build (Join-Path $root 'src\CastDeck\CastDeck.csproj') -c $Configuration --nologo
exit $LASTEXITCODE
