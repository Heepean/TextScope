#requires -Version 7.0
<#
.SYNOPSIS
    Generates the .uk.resx satellite resources from the translation JSON files.

.DESCRIPTION
    The neutral (Russian) resources are the source of truth for the key set. This script:

      1. validates that every key in tools/i18n/*.json also exists in the neutral resource,
      2. validates that no neutral key is missing a translation,
      3. writes <name>.uk.resx next to the neutral resource.

    Adding a language therefore means adding one JSON file and running this script - no view
    model or XAML change is required.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$i18n = Join-Path $repoRoot 'tools\i18n'
$failures = 0

function ConvertTo-ResxValue {
    param([string]$Value)
    return [System.Security.SecurityElement]::Escape($Value)
}

function Write-SatelliteResource {
    param(
        [string]$NeutralPath,
        [string]$TranslationPath,
        [string]$TargetPath
    )

    if (-not (Test-Path $NeutralPath)) { throw "Neutral resource not found: $NeutralPath" }
    if (-not (Test-Path $TranslationPath)) { throw "Translation not found: $TranslationPath" }

    [xml]$neutral = Get-Content $NeutralPath -Raw
    $neutralKeys = @($neutral.root.data | ForEach-Object { $_.name })
    $translation = Get-Content $TranslationPath -Raw | ConvertFrom-Json -AsHashtable

    $missing = $neutralKeys | Where-Object { -not $translation.ContainsKey($_) }
    $extra = @($translation.Keys) | Where-Object { $neutralKeys -notcontains $_ }

    if ($missing) {
        Write-Host "  MISSING translations in $(Split-Path -Leaf $TranslationPath): $($missing -join ', ')"
        $script:failures++
    }
    if ($extra) {
        Write-Host "  UNKNOWN keys in $(Split-Path -Leaf $TranslationPath): $($extra -join ', ')"
        $script:failures++
    }
    if ($missing) { return }

    $builder = New-Object System.Text.StringBuilder
    [void]$builder.AppendLine('<?xml version="1.0" encoding="utf-8"?>')
    [void]$builder.AppendLine('<root>')
    [void]$builder.AppendLine('  <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>')
    [void]$builder.AppendLine('  <resheader name="version"><value>2.0</value></resheader>')
    [void]$builder.AppendLine('  <resheader name="reader"><value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>')
    [void]$builder.AppendLine('  <resheader name="writer"><value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>')

    foreach ($key in $neutralKeys) {
        $value = ConvertTo-ResxValue ([string]$translation[$key])
        [void]$builder.AppendLine("  <data name=""$key"" xml:space=""preserve""><value>$value</value></data>")
    }

    [void]$builder.AppendLine('</root>')
    Set-Content -Path $TargetPath -Value $builder.ToString() -NoNewline -Encoding utf8
    Write-Host "  wrote $(Split-Path -Leaf $TargetPath) ($($neutralKeys.Count) keys)"
}

$jobs = @(
    @{
        Neutral = Join-Path $repoRoot 'src\TextScope.App\Localization\Strings.resx'
        Translation = Join-Path $i18n 'uk.json'
        Target = Join-Path $repoRoot 'src\TextScope.App\Localization\Strings.uk.resx'
    },
    @{
        Neutral = Join-Path $repoRoot 'src\TextScope.Application\Localization\ErrorMessages.resx'
        Translation = Join-Path $i18n 'uk-errors.json'
        Target = Join-Path $repoRoot 'src\TextScope.Application\Localization\ErrorMessages.uk.resx'
    },
    @{
        Neutral = Join-Path $repoRoot 'src\TextScope.Infrastructure\Localization\ReportStrings.resx'
        Translation = Join-Path $i18n 'report-uk.json'
        Target = Join-Path $repoRoot 'src\TextScope.Infrastructure\Localization\ReportStrings.uk.resx'
    }
)

Write-Host 'Localization sync (uk)'
foreach ($job in $jobs) {
    Write-SatelliteResource -NeutralPath $job.Neutral -TranslationPath $job.Translation -TargetPath $job.Target
}

if ($failures -gt 0) {
    Write-Host "Localization sync FAILED ($failures problem(s))."
    exit 1
}

Write-Host 'Localization sync OK.'
