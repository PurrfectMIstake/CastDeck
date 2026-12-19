<#
.SYNOPSIS
    Runs the CastDeck xUnit test suite (unit tests plus bundled-ADB integration checks).
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\test.ps1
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

& $DotNet test (Join-Path $root 'tests\CastDeck.Tests\CastDeck.Tests.csproj') -c $Configuration --nologo
exit $LASTEXITCODE
