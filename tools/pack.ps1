#requires -Version 7.0
<#
.SYNOPSIS
    Creates the delivery archives: TextScope_Source.zip and TextScope_Windows_x64.zip.

.DESCRIPTION
    * Source archive  — solution and sources without bin/obj, artifacts, publish, dist or
                        vcpkg_installed (restored by tools\build.ps1).
    * Package archive — the ready to run publish folder plus the installer, README and licences.

    Both archives are written to dist\.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$distDir = Join-Path $repoRoot 'dist'
$stageRoot = Join-Path $distDir '_stage'
New-Item -ItemType Directory -Force -Path $distDir | Out-Null
if (Test-Path $stageRoot) { Remove-Item $stageRoot -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stageRoot | Out-Null

$excludeDirs = @('bin', 'obj', 'artifacts', 'publish', 'dist', 'vcpkg_installed', '.git', '.vs', 'TestResults', 'node_modules')

function Copy-Filtered {
    param([string]$Source, [string]$Destination)

    New-Item -ItemType Directory -Force -Path $Destination | Out-Null
    Get-ChildItem $Source -Force | ForEach-Object {
        if ($_.PSIsContainer) {
            if ($excludeDirs -contains $_.Name) { return }
            Copy-Filtered -Source $_.FullName -Destination (Join-Path $Destination $_.Name)
        }
        else {
            Copy-Item $_.FullName -Destination (Join-Path $Destination $_.Name) -Force
        }
    }
}

# ---------------------------------------------------------------- source archive
$sourceStage = Join-Path $stageRoot 'TextScope'
Write-Host 'Staging source archive...'
Copy-Filtered -Source $repoRoot -Destination $sourceStage

$sourceZip = Join-Path $distDir 'TextScope_Source.zip'
if (Test-Path $sourceZip) { Remove-Item $sourceZip -Force }
Compress-Archive -Path $sourceStage -DestinationPath $sourceZip -CompressionLevel Optimal
Write-Host ("  {0} ({1:N1} MB)" -f $sourceZip, ((Get-Item $sourceZip).Length / 1MB))

# ---------------------------------------------------------------- package archive
$publishDir = Join-Path $repoRoot 'publish\win-x64'
if (-not (Test-Path (Join-Path $publishDir 'TextScope.exe'))) {
    throw "Publish folder is missing. Run tools\publish.ps1 first."
}

$packageStage = Join-Path $stageRoot 'TextScope-1.0.0-win-x64'
Write-Host 'Staging package archive...'
New-Item -ItemType Directory -Force -Path $packageStage | Out-Null
Copy-Item (Join-Path $publishDir '*') -Destination $packageStage -Recurse -Force
Copy-Item (Join-Path $repoRoot 'README.md') -Destination $packageStage -Force
Copy-Item (Join-Path $repoRoot 'LICENSE') -Destination $packageStage -Force
Copy-Item (Join-Path $repoRoot 'LICENSES-THIRD-PARTY.md') -Destination $packageStage -Force

$installer = Join-Path $distDir 'TextScope-1.0.0-x64-Setup.exe'
if (Test-Path $installer) {
    Copy-Item $installer -Destination $packageStage -Force
}
else {
    Write-Host '  note: installer not found, run tools\installer.ps1 to include it.'
}

$packageZip = Join-Path $distDir 'TextScope_Windows_x64.zip'
if (Test-Path $packageZip) { Remove-Item $packageZip -Force }
Compress-Archive -Path $packageStage -DestinationPath $packageZip -CompressionLevel Optimal
Write-Host ("  {0} ({1:N1} MB)" -f $packageZip, ((Get-Item $packageZip).Length / 1MB))

Remove-Item $stageRoot -Recurse -Force
Write-Host ''
Write-Host 'Archives created.'
Get-ChildItem $distDir -File | Select-Object Name, @{Name = 'MB'; Expression = { [math]::Round($_.Length / 1MB, 1) } } |
    Format-Table -AutoSize | Out-String | Write-Host
