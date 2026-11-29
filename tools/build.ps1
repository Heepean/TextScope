#requires -Version 7.0
<#
.SYNOPSIS
    Builds TextScope (native engine + managed solution) for Windows x64.

.DESCRIPTION
    TextScope.sln is the canonical Visual Studio solution. This script performs the same
    build from a command line:

      1. the native C++ projects with the MSBuild that ships with Visual Studio (VC targets),
      2. the managed projects with the .NET SDK CLI.

    Two entry points are required on this build machine because the installed Visual Studio
    does not include the MSBuild integration for .NET SDK projects (no
    Microsoft.DotNet.MSBuildSdkResolver), while the .NET SDK itself is side-loaded. See
    docs/ENVIRONMENT_REPORT.md.

.PARAMETER Configuration
    Debug or Release (default: Release).

.PARAMETER SkipNative
    Build only the managed projects.
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$SkipNative
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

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
    if ($onPath) {
        $sdks = & $onPath.Source --list-sdks
        if ($sdks -match '^10\.') { return (Split-Path -Parent $onPath.Source) }
    }

    throw 'A .NET 10 SDK was not found. Install it or set TEXTSCOPE_DOTNET_ROOT.'
}

function Resolve-MSBuild {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (Test-Path $vswhere) {
        $path = & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' |
            Select-Object -First 1
        if ($path -and (Test-Path $path)) { return $path }
    }

    foreach ($candidate in @(
            "${env:ProgramFiles}\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe",
            "${env:ProgramFiles}\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe",
            "${env:ProgramFiles}\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe")) {
        if (Test-Path $candidate) { return $candidate }
    }

    throw 'MSBuild.exe from Visual Studio was not found.'
}

$dotnetRoot = Resolve-DotnetRoot
$env:DOTNET_ROOT = $dotnetRoot
$env:PATH = "$dotnetRoot;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$dotnet = Join-Path $dotnetRoot 'dotnet.exe'

Write-Host "TextScope build: $Configuration | x64"
Write-Host "  .NET SDK : $dotnet ($(& $dotnet --version))"

if (-not $SkipNative) {
    $msbuild = Resolve-MSBuild
    Write-Host "  MSBuild  : $msbuild"
    foreach ($project in @(
            (Join-Path $repoRoot 'src\TextScope.Native\TextScope.Native.vcxproj'),
            (Join-Path $repoRoot 'tests\TextScope.NativeTests\TextScope.NativeTests.vcxproj'))) {
        Write-Host "  native   : $(Split-Path -Leaf $project)"
        & $msbuild $project "/p:Configuration=$Configuration" '/p:Platform=x64' /m /v:minimal /nologo
        if ($LASTEXITCODE -ne 0) { throw "Native build failed for $project (exit $LASTEXITCODE)." }
    }
}

$managedProjects = @(
    'src\TextScope.App\TextScope.App.csproj',
    'tests\TextScope.UnitTests\TextScope.UnitTests.csproj',
    'tests\TextScope.IntegrationTests\TextScope.IntegrationTests.csproj',
    'tests\TextScope.UiSmokeTests\TextScope.UiSmokeTests.csproj'
)

foreach ($project in $managedProjects) {
    $full = Join-Path $repoRoot $project
    Write-Host "  managed  : $project"
    & $dotnet build $full -c $Configuration --nologo
    if ($LASTEXITCODE -ne 0) { throw "Managed build failed for $project (exit $LASTEXITCODE)." }
}

$nativeDll = Join-Path $repoRoot "artifacts\native\x64\$Configuration\TextScope.Native.dll"
if (-not (Test-Path $nativeDll)) { throw "The native engine was not produced: $nativeDll" }

Write-Host ''
Write-Host "Build succeeded ($Configuration|x64)."
Write-Host "  native : $nativeDll"
Write-Host "  app    : $(Join-Path $repoRoot "src\TextScope.App\bin\$Configuration\net10.0-windows\TextScope.exe")"
