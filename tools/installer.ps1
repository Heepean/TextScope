#requires -Version 7.0
<#
.SYNOPSIS
    Builds the TextScope Windows installer with Inno Setup.

.DESCRIPTION
    Requires the publish folder (tools\publish.ps1) and the Inno Setup compiler (ISCC.exe).
    Produces dist\TextScope-1.0.0-x64-Setup.exe — a per-user installer that needs no
    administrator rights. User data in %LocalAppData%\TextScope is preserved by upgrades.

.PARAMETER InnoSetupPath
    Folder that contains ISCC.exe. Default: a local tool folder, the standard install location
    or the value of TEXT_SCOPE_ISCC.
#>
[CmdletBinding()]
param(
    [string]$InnoSetupPath
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$publishDir = Join-Path $repoRoot 'publish\win-x64'

if (-not (Test-Path (Join-Path $publishDir 'TextScope.exe'))) {
    throw "Publish folder is missing: $publishDir. Run tools\publish.ps1 first."
}

function Resolve-Iscc {
    param([string]$Explicit)

    $candidates = @()
    if ($Explicit) { $candidates += $Explicit }
    if ($env:TEXT_SCOPE_ISCC) { $candidates += $env:TEXT_SCOPE_ISCC }
    $candidates += 'C:\Users\Admin\dsh-tools\InnoSetup\ISCC.exe'
    $candidates += (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
    $candidates += (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe')
    $candidates += (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')

    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path $candidate)) { return $candidate }
    }

    throw 'ISCC.exe (Inno Setup 6) was not found. Install Inno Setup or pass -InnoSetupPath.'
}

$iscc = Resolve-Iscc -Explicit $InnoSetupPath
Write-Host "Inno Setup compiler: $iscc"

$script = Join-Path $repoRoot 'installer\TextScope.iss'
& $iscc $script
if ($LASTEXITCODE -ne 0) { throw "ISCC.exe failed with exit code $LASTEXITCODE." }

$installer = Join-Path $repoRoot 'dist\TextScope-1.0.0-x64-Setup.exe'
if (-not (Test-Path $installer)) { throw "The installer was not produced: $installer" }

$info = Get-Item $installer
Write-Host ''
Write-Host 'Installer created.'
Write-Host ("  path : {0}" -f $info.FullName)
Write-Host ("  size : {0:N1} MB" -f ($info.Length / 1MB))
