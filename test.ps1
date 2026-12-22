# Runs the Release test suite before release.ps1. Does not sign or publish.
# Builds bin/obj and writes TRX evidence to ResultsDirectory. Exits nonzero on failure.
# Compatible with Windows PowerShell 5.1 and PowerShell 7.
[CmdletBinding()]
param(
    [string]$ResultsDirectory = (Join-Path $env:USERPROFILE ('scratch\killendar-tests\retained\' + [Guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'

# These files never need the tests again. Anything a test reads must stay out of this list.
$docs = '^(killendar-landing|docs)/|^(README|CONTRIBUTING|TRANSLATING)\.md$'
. (Join-Path $PSScriptRoot 'build\docs-only-tests.ps1')
$pass = Start-TestPass $PSScriptRoot $docs -Full:$PSBoundParameters.ContainsKey('ResultsDirectory')
if ($pass.Kept) { exit 0 }

$previousTestRoot = $env:KILLENDAR_TEST_ROOT
Push-Location $PSScriptRoot
try {
    $ResultsDirectory = [IO.Path]::GetFullPath($ResultsDirectory)
    New-Item -ItemType Directory -Path $ResultsDirectory -Force | Out-Null
    # The app's tests, then the engine's on modern .NET. One results file each, because two
    # projects run through the solution would overwrite the same one.
    $suites = [ordered]@{
        'tests.trx'        = 'Killendar.Tests\Killendar.Tests.csproj'
        'engine-tests.trx' = 'Killendar.Engine.Tests\Killendar.Engine.Tests.csproj'
    }
    foreach ($name in $suites.Keys) {
        if (Test-Path -LiteralPath (Join-Path $ResultsDirectory $name)) {
            throw "ResultsDirectory already contains $name. Choose a new results directory."
        }
    }
    if (-not $env:KILLENDAR_TEST_ROOT) {
        $env:KILLENDAR_TEST_ROOT = Join-Path $env:USERPROFILE 'scratch\killendar-tests\disposable\profile'
    }

    foreach ($name in $suites.Keys) {
        $project = $suites[$name]
        $resultFile = Join-Path $ResultsDirectory $name
        Write-Host "Running Release tests: $project" -ForegroundColor Cyan
        dotnet test $project -c Release --nologo --logger "trx;LogFileName=$name" --results-directory $ResultsDirectory
        if ($LASTEXITCODE -ne 0) { throw "Release tests failed in $project (exit $LASTEXITCODE)." }
        if (-not (Test-Path -LiteralPath $resultFile)) { throw "$project produced no TRX results." }
        [xml]$results = Get-Content -LiteralPath $resultFile -Raw
        $counters = $results.TestRun.ResultSummary.Counters
        if (-not $counters -or [int]$counters.executed -le 0 -or [int]$counters.failed -ne 0 -or
            $results.TestRun.ResultSummary.outcome -ne 'Completed') {
            throw "$project did not complete successfully with executed tests."
        }
    }
    Save-TestPass $pass
    Write-Host "Tests passed. Results: $ResultsDirectory" -ForegroundColor Green
    exit 0
}
catch {
    Write-Host "ERROR: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally {
    $env:KILLENDAR_TEST_ROOT = $previousTestRoot
    Pop-Location
}
