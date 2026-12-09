<#
.SYNOPSIS
    Looks for load-related causes of flaky posted keys: runs UI test classes several times on a
    hidden desktop while busy-loop PowerShell jobs keep the CPU loaded.
.DESCRIPTION
    Builds once (warnings as errors), clears TestResults\keylog, starts the load jobs, then runs
    the tests -Runs times without building again. Each run's output goes to
    TestResults\stress-run-<n>.txt. The load jobs are always stopped and removed at the end, also
    after Ctrl+C or an error. Nothing here sends input; the tests run only through
    tools/HiddenDesktopRunner, so the owner may keep using the keyboard.
.PARAMETER Runs
    How many times to run the tests (default 4).
.PARAMETER LoadJobs
    How many busy-loop jobs to start (default: the number of logical processors). 0 means no load.
.PARAMETER Filter
    The dotnet test filter (default "LibraryTests|PlayTests").
.PARAMETER NoIsolation
    Starts the app without its key isolation (sets GAMESLAUNCHER_UITEST_DISABLE_KEY_ISOLATION=1
    for the test process), to compare. KeyIsolationTests are expected to fail then.
.NOTES
    Works in Windows PowerShell 5.1. Exit code: 0 when every run passed, otherwise 1.
#>
[CmdletBinding()]
param(
    [int]$Runs = 4,
    [int]$LoadJobs = [Environment]::ProcessorCount,
    [string]$Filter = 'LibraryTests|PlayTests',
    [switch]$NoIsolation
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
$jobs = @()
$failedRuns = @()
Push-Location $root
try {
    & dotnet build -warnaserror
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Build failed (exit code $LASTEXITCODE)."
        exit 1
    }

    if (Test-Path TestResults\keylog) { Remove-Item -Recurse -Force TestResults\keylog }
    New-Item -ItemType Directory -Force TestResults | Out-Null

    if ($NoIsolation) {
        $env:GAMESLAUNCHER_UITEST_DISABLE_KEY_ISOLATION = '1'
        Write-Host 'Key isolation is OFF for this loop.'
    }

    Write-Host "Starting $LoadJobs busy-loop job(s)."
    for ($i = 0; $i -lt $LoadJobs; $i++) {
        $jobs += Start-Job -ScriptBlock { $n = 0; while ($true) { $n++ } }
    }

    foreach ($run in 1..$Runs) {
        Write-Host "== Run $run of $Runs (filter: $Filter)"
        & dotnet run --no-build --project tools/HiddenDesktopRunner -- dotnet test tests/GamesLauncher.UiTests --no-build --filter $Filter |
            Tee-Object -FilePath "TestResults\stress-run-$run.txt"
        $code = $LASTEXITCODE
        Write-Host "Run $run exit code $code"
        if ($code -ne 0) { $failedRuns += $run }
    }
}
finally {
    if ($jobs.Count -gt 0) {
        $jobs | Stop-Job -ErrorAction SilentlyContinue
        $jobs | Remove-Job -Force -ErrorAction SilentlyContinue
        Write-Host "Stopped $($jobs.Count) busy-loop job(s)."
    }

    Remove-Item Env:GAMESLAUNCHER_UITEST_DISABLE_KEY_ISOLATION -ErrorAction SilentlyContinue
    Pop-Location
}

if ($failedRuns.Count -eq 0) {
    Write-Host "All $Runs run(s) passed."
    exit 0
}

Write-Host "Failed run(s): $($failedRuns -join ', '). Outputs: TestResults\stress-run-<n>.txt; key logs: TestResults\keylog."
exit 1
