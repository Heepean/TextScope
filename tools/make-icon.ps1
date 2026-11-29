#requires -Version 7.0
<#
.SYNOPSIS
    Builds the TextScope application icon (multi-size ICO) from a source PNG.

.DESCRIPTION
    The source artwork is a rounded "squircle" with a light background. Every icon size is
    produced by high quality downscaling and clipped to the squircle shape, so the icon has
    transparent corners and looks correct on the Windows taskbar, in Explorer and in the
    installer on both light and dark backgrounds.

.PARAMETER SourceImage
    Path to the source PNG (default: the committed artwork).
#>
[CmdletBinding()]
param(
    [string]$SourceImage
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$repoRoot = Split-Path -Parent $PSScriptRoot
$resourceDir = Join-Path $repoRoot 'src\TextScope.App\Resources'
New-Item -ItemType Directory -Force -Path $resourceDir | Out-Null
if (-not $SourceImage) { $SourceImage = Join-Path $resourceDir 'TextScope-icon-source.png' }
if (-not (Test-Path $SourceImage)) { throw "Source image not found: $SourceImage" }

function New-SquircleBitmap {
    param([System.Drawing.Image]$Source, [int]$Size)

    $bitmap = New-Object System.Drawing.Bitmap $Size, $Size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $graphics.Clear([System.Drawing.Color]::Transparent)

        $inset = [single]($Size * 0.012)
        $radius = [single]($Size * 0.215)
        $rect = New-Object System.Drawing.RectangleF $inset, $inset, ([single]($Size - 2 * $inset)), ([single]($Size - 2 * $inset))

        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        try {
            $diameter = [single]($radius * 2)
            $path.AddArc($rect.X, $rect.Y, $diameter, $diameter, 180, 90)
            $path.AddArc($rect.Right - $diameter, $rect.Y, $diameter, $diameter, 270, 90)
            $path.AddArc($rect.Right - $diameter, $rect.Bottom - $diameter, $diameter, $diameter, 0, 90)
            $path.AddArc($rect.X, $rect.Bottom - $diameter, $diameter, $diameter, 90, 90)
            $path.CloseFigure()

            $graphics.SetClip($path)
            $target = New-Object System.Drawing.RectangleF 0, 0, ([single]$Size), ([single]$Size)
            $graphics.DrawImage($Source, $target)
        }
        finally {
            $path.Dispose()
        }
    }
    finally {
        $graphics.Dispose()
    }

    return $bitmap
}

$source = [System.Drawing.Image]::FromFile($SourceImage)
try {
    $sizes = @(256, 128, 64, 48, 32, 16)
    $entries = @()
    foreach ($size in $sizes) {
        $bitmap = New-SquircleBitmap -Source $source -Size $size
        try {
            $stream = New-Object System.IO.MemoryStream
            $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
            $bytes = $stream.ToArray()
            $stream.Dispose()
            $entries += , @{ Size = $size; Bytes = $bytes }
            if ($size -eq 256) {
                [System.IO.File]::WriteAllBytes((Join-Path $resourceDir 'TextScope-256.png'), $bytes)
            }
        }
        finally {
            $bitmap.Dispose()
        }
    }
}
finally {
    $source.Dispose()
}

$icoPath = Join-Path $resourceDir 'TextScope.ico'
$file = [System.IO.File]::Create($icoPath)
$writer = New-Object System.IO.BinaryWriter $file
try {
    $writer.Write([UInt16]0)
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]$entries.Count)
    $offset = 6 + 16 * $entries.Count
    foreach ($entry in $entries) {
        $dimension = if ($entry.Size -ge 256) { 0 } else { $entry.Size }
        $writer.Write([Byte]$dimension)
        $writer.Write([Byte]$dimension)
        $writer.Write([Byte]0)
        $writer.Write([Byte]0)
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]32)
        $writer.Write([UInt32]$entry.Bytes.Length)
        $writer.Write([UInt32]$offset)
        $offset += $entry.Bytes.Length
    }
    foreach ($entry in $entries) { $writer.Write($entry.Bytes) }
}
finally {
    $writer.Dispose()
    $file.Dispose()
}

Write-Host "icon written: $icoPath ($((Get-Item $icoPath).Length) bytes, sizes: $($entries.Count))"
