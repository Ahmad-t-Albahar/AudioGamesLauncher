<#
.SYNOPSIS
    One-command check: build with warnings as errors, run the unit tests, then run
    the UI tests on a hidden desktop.
.PARAMETER NoUi
    Skip the UI tests (the only step that opens windows).
.NOTES
    Works in Windows PowerShell 5.1. Stops at the first failing step and exits
    with that step's exit code.
#>
[CmdletBinding()]
param(
    [switch]$NoUi
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$steps = @(
    @{ Name = 'Build (warnings as errors)'; Arguments = @('build', '-warnaserror') },
    @{ Name = 'Core unit tests'; Arguments = @('test', 'tests/GamesLauncher.Core.Tests') },
    @{ Name = 'Hidden-desktop runner unit tests'; Arguments = @('test', 'tests/HiddenDesktopRunner.Tests') }
)
if (-not $NoUi) {
    # The UI tests open windows, so they only ever run on a hidden desktop.
    $steps += @{
        Name = 'UI tests on a hidden desktop'
        Arguments = @('run', '--project', 'tools/HiddenDesktopRunner', '--', 'dotnet', 'test', 'tests/GamesLauncher.UiTests')
    }
}

$exitCode = 0
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    foreach ($step in $steps) {
        $arguments = $step.Arguments
        Write-Host "== $($step.Name): dotnet $($arguments -join ' ')"
        & dotnet @arguments
        $exitCode = $LASTEXITCODE
        if ($exitCode -ne 0) {
            Write-Host "FAILED: $($step.Name) (exit code $exitCode)"
            break
        }
    }
}
finally {
    Pop-Location
}

if ($exitCode -eq 0) {
    Write-Host 'All checks passed.'
}
exit $exitCode
