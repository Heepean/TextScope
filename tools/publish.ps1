#requires -Version 7.0
<#
.SYNOPSIS
    Publishes TextScope as a self-contained Windows x64 application folder.

.DESCRIPTION
    Produces publish\win-x64 with:
      * TextScope.exe            - WPF application (self-contained, .NET 10 desktop runtime)
      * TextScope.Native.dll     - native C++ engine
      * icu*.dll                 - ICU data and libraries required by the engine
    A self-contained, folder-based (not single-file) layout is used so that the native DLL and
    the ICU runtime are loaded reliably from the application folder.

.PARAMETER OutputDirectory
    Target folder (default: <repo>\publish\win-x64).
#>
[CmdletBinding()]
param(
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $repoRoot 'publish\win-x64' }
$configuration = 'Release'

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
    throw 'A .NET 10 SDK was not found.'
}

$dotnetRoot = Resolve-DotnetRoot
$env:DOTNET_ROOT = $dotnetRoot
$env:PATH = "$dotnetRoot;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$dotnet = Join-Path $dotnetRoot 'dotnet.exe'

$nativeDir = Join-Path $repoRoot "artifacts\native\x64\$configuration"
$nativeDll = Join-Path $nativeDir 'TextScope.Native.dll'
if (-not (Test-Path $nativeDll)) {
    throw "The native engine is missing: $nativeDll. Run tools\build.ps1 -Configuration Release first."
}

if (Test-Path $OutputDirectory) { Remove-Item $OutputDirectory -Recurse -Force }
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null

Write-Host "Publishing TextScope to $OutputDirectory ..."
$appProject = Join-Path $repoRoot 'src\TextScope.App\TextScope.App.csproj'
& $dotnet publish $appProject -c $configuration -r win-x64 --self-contained true `
    -p:PublishSingleFile=false -p:PublishTrimmed=false -p:PublishReadyToRun=false `
    -p:DebugType=embedded -o $OutputDirectory --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }

# Make sure the native engine and its ICU runtime are present even if MSBuild skipped the copy.
Copy-Item -Path (Join-Path $nativeDir '*.dll') -Destination $OutputDirectory -Force
foreach ($required in @('TextScope.exe', 'TextScope.Native.dll', 'icuuc79.dll', 'icuin79.dll', 'icudt79.dll')) {
    $path = Join-Path $OutputDirectory $required
    if (-not (Test-Path $path)) { throw "The publish folder is incomplete: $required is missing." }
}

# The native engine database and the test/PDB artifacts are not needed in a release folder.
Get-ChildItem $OutputDirectory -Filter '*.pdb' -ErrorAction SilentlyContinue | Remove-Item -Force

$size = (Get-ChildItem $OutputDirectory -Recurse -File | Measure-Object -Property Length -Sum).Sum
Write-Host ''
Write-Host 'Publish completed.'
Write-Host ("  folder : {0}" -f $OutputDirectory)
Write-Host ("  files  : {0}" -f (Get-ChildItem $OutputDirectory -File).Count)
Write-Host ("  size   : {0:N1} MB" -f ($size / 1MB))
Write-Host ("  exe    : {0}" -f (Join-Path $OutputDirectory 'TextScope.exe'))
