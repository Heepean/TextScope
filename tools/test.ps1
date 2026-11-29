#requires -Version 7.0
<#
.SYNOPSIS
    Runs every automated test suite of TextScope and reports the totals.

.DESCRIPTION
    Suites:
      * C++ native tests (TextScope.NativeTests.exe, 217 checks)
      * C# unit tests
      * C# integration tests against the real TextScope.Native.dll
      * UI smoke test (real WPF window on an STA thread)

.PARAMETER Configuration
    Debug or Release (default: Release). The native artifacts must exist for that configuration.
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$resultsDir = Join-Path $repoRoot 'artifacts\test-results'
New-Item -ItemType Directory -Force -Path $resultsDir | Out-Null

function Resolve-DotnetRoot {
    $candidates = @()
    if ($env:TEXTSCOPE_DOTNET_ROOT) { $candidates += $env:TEXTSCOPE_DOTNET_ROOT }
    $candidates += 'C:\Users\Admin\dsh-tools\dotnet'
    $candidates += (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet')
    $candidates += ($env:DOTNET_ROOT)
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path (Join-Path $candidate 'dotnet.exe'))) {
            $sdks = Get-ChildItem (Join-Path $candidate 'sdk') -ErrorAction SilentlyContinue
            if ($sdks | Where-Object { $_.Name -like '10.*' }) { return $candidate }
        }
    }
    $onPath = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($onPath) { return (Split-Path -Parent $onPath.Source) }
    throw 'A .NET 10 SDK was not found.'
}

$dotnetRoot = Resolve-DotnetRoot
$env:DOTNET_ROOT = $dotnetRoot
$env:PATH = "$dotnetRoot;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$dotnet = Join-Path $dotnetRoot 'dotnet.exe'

$failures = 0

# ---------------------------------------------------------------- native tests
$nativeTestExe = Join-Path $repoRoot "artifacts\native-tests\x64\$Configuration\TextScope.NativeTests.exe"
if (Test-Path $nativeTestExe) {
    Write-Host '=== C++ native tests ==='
    & $nativeTestExe
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Native tests FAILED (exit $LASTEXITCODE)."
        $failures++
    }
}
else {
    Write-Host "SKIPPED native tests: $nativeTestExe not found. Run tools\build.ps1 first."
    $failures++
}

# ---------------------------------------------------------------- managed tests
$suites = @(
    @{ Name = 'C# unit tests'; Project = 'tests\TextScope.UnitTests\TextScope.UnitTests.csproj' },
    @{ Name = 'C# integration tests'; Project = 'tests\TextScope.IntegrationTests\TextScope.IntegrationTests.csproj' },
    @{ Name = 'UI smoke test'; Project = 'tests\TextScope.UiSmokeTests\TextScope.UiSmokeTests.csproj' }
)

foreach ($suite in $suites) {
    Write-Host ''
    Write-Host "=== $($suite.Name) ==="
    $project = Join-Path $repoRoot $suite.Project
    $trx = Join-Path $resultsDir ([System.IO.Path]::GetFileNameWithoutExtension($suite.Project) + '.trx')
    & $dotnet test $project -c $Configuration --no-build --nologo `
        --logger "trx;LogFileName=$trx" --results-directory $resultsDir
    if ($LASTEXITCODE -ne 0) {
        Write-Host "$($suite.Name) FAILED (exit $LASTEXITCODE)."
        $failures++
    }
}

Write-Host ''
if ($failures -eq 0) {
    Write-Host 'ALL TEST SUITES PASSED.'
    exit 0
}

Write-Host "$failures test suite(s) failed."
exit 1
