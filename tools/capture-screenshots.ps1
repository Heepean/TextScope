#requires -Version 7.0
<#
.SYNOPSIS
    Drives the published application with UI Automation and captures a screenshot of every page.

.DESCRIPTION
    Used for visual verification of the Fluent UI in the Russian and Ukrainian localisations and
    in the light and dark themes. The script starts TextScope.exe from the publish folder,
    optionally types a control document, presses "Analyze", selects every navigation item
    through the UI Automation tree and saves one PNG per page into docs/screenshots.

.PARAMETER Theme
    light or dark. The theme is written into settings.json before the application starts.

.PARAMETER Language
    ru or uk. Written into settings.json as the interface language.

.PARAMETER WithAnalysis
    Types a control document into the editor and runs the real analysis before the captures.

.PARAMETER WindowSize
    Optional WIDTHxHEIGHT override (for example 1000x640) to verify the responsive layout.
#>
[CmdletBinding()]
param(
    [ValidateSet('light', 'dark')]
    [string]$Theme = 'light',
    [ValidateSet('ru', 'uk')]
    [string]$Language = 'ru',
    [switch]$WithAnalysis,
    [string]$WindowSize
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing

$repoRoot = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $repoRoot 'publish\win-x64\TextScope.exe'
if (-not (Test-Path $exe)) { throw "Publish folder not found: $exe. Run tools\publish.ps1 first." }

$shotsDir = Join-Path $repoRoot 'docs\screenshots'
New-Item -ItemType Directory -Force -Path $shotsDir | Out-Null

$uiLanguage = if ($Language -eq 'uk') { 'Ukrainian' } else { 'Russian' }
$themeName = if ($Theme -eq 'dark') { 'Dark' } else { 'Light' }

# Force the requested theme and language in the settings store used by the application.
$dataDir = Join-Path $env:LOCALAPPDATA 'TextScope'
New-Item -ItemType Directory -Force -Path $dataDir | Out-Null
$settingsPath = Join-Path $dataDir 'settings.json'
if (Test-Path $settingsPath) {
    $settings = Get-Content $settingsPath -Raw | ConvertFrom-Json
}
else {
    $settings = [pscustomobject]@{}
}
$settings | Add-Member -NotePropertyName theme -NotePropertyValue $themeName -Force
$settings | Add-Member -NotePropertyName uiLanguage -NotePropertyValue $uiLanguage -Force
$settings | ConvertTo-Json -Depth 6 | Set-Content $settingsPath -Encoding utf8

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class NativeCapture
{
    [DllImport("user32.dll")]
    public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")]
    public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")]
    public static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, IntPtr dwExtraInfo);
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
}
'@

function Save-WindowScreenshot {
    param([IntPtr]$Handle, [string]$Path)

    [NativeCapture+RECT]$rect = New-Object NativeCapture+RECT
    if (-not [NativeCapture]::GetWindowRect($Handle, [ref]$rect)) { throw 'GetWindowRect failed.' }

    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    if ($width -le 0 -or $height -le 0) { throw 'The window has no size.' }

    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $hdc = $graphics.GetHdc()
    try {
        $ok = [NativeCapture]::PrintWindow($Handle, $hdc, 2) # PW_RENDERFULLCONTENT
        if (-not $ok) { throw 'PrintWindow failed.' }
    }
    finally {
        $graphics.ReleaseHdc($hdc)
        $graphics.Dispose()
    }

    $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    Write-Host "  saved $Path"
}

function Find-ElementByName {
    param($Window, [string[]]$Names, [System.Windows.Automation.ControlType]$ControlType)

    foreach ($name in $Names) {
        $condition = New-Object System.Windows.Automation.AndCondition(
            (New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::NameProperty, $name)),
            (New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty, $ControlType)))
        $found = $Window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($found) { return $found }
    }

    return $null
}

function Invoke-Click {
    param($Element, [IntPtr]$Handle)

    $rect = $Element.Current.BoundingRectangle
    $null = [NativeCapture]::SetForegroundWindow($Handle)
    $null = [NativeCapture]::SetCursorPos([int]($rect.X + $rect.Width / 2), [int]($rect.Y + $rect.Height / 2))
    Start-Sleep -Milliseconds 150
    [NativeCapture]::mouse_event(0x0002, 0, 0, 0, [IntPtr]::Zero)
    [NativeCapture]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero)
    Start-Sleep -Milliseconds 900
}

$pages = @(
    @{ Slug = 'history'; Names = @('История', 'Історія') },
    @{ Slug = 'settings'; Names = @('Настройки', 'Налаштування') },
    @{ Slug = 'about'; Names = @('О программе', 'Про програму') },
    @{ Slug = 'analysis'; Names = @('Анализ', 'Аналіз') }
)

$sizeSuffix = if ($WindowSize) { "-$WindowSize" } else { "" }
$langSuffix = "-$Language-$Theme$sizeSuffix"

$process = Start-Process -FilePath $exe -PassThru
try {
    $deadline = (Get-Date).AddSeconds(45)
    $window = $null
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 700
        $process.Refresh()
        if ($process.HasExited) { throw "TextScope exited with code $($process.ExitCode)." }
        if ($process.MainWindowHandle -ne 0) {
            $window = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
            if ($window) { break }
        }
    }

    if (-not $window) { throw 'The main window did not appear.' }
    Write-Host "window: '$($window.Current.Name)'  language=$Language theme=$Theme"
    Start-Sleep -Seconds 2

    $handle = [IntPtr]$process.MainWindowHandle

    if ($WindowSize -and $WindowSize -match '^(\d+)x(\d+)$') {
        $targetWidth = [int]$Matches[1]
        $targetHeight = [int]$Matches[2]
        # SWP_NOMOVE (0x0002) keeps the position, SWP_NOZORDER (0x0004) keeps the z-order.
        $null = [NativeCapture]::SetWindowPos($handle, [IntPtr]::Zero, 0, 0, $targetWidth, $targetHeight, 0x0006)
        Start-Sleep -Milliseconds 800
        Write-Host "  resized to $targetWidth x $targetHeight"
    }

    if ($WithAnalysis) {
        $editor = Find-ElementByName -Window $window -Names @('Документ') `
            -ControlType ([System.Windows.Automation.ControlType]::Edit)
        if (-not $editor) { throw 'The editor text box was not found through UI Automation.' }

        $documentText = @(
            'Контрольний документ TextScope. Нативний двигун C++ рахує слова через ICU.',
            '',
            'Другий абзац: слова, слова, текст, аналіз, дані. Hello world, 你好世界, مرحبا.',
            '',
            'Третій абзац потрібен для перевірки абзаців і речень. Ще одне речення!'
        ) -join "`r`n"

        $valuePattern = $editor.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
        $valuePattern.SetValue($documentText)
        Start-Sleep -Milliseconds 800

        $analyzeButton = Find-ElementByName -Window $window -Names @('Анализировать', 'Аналізувати') `
            -ControlType ([System.Windows.Automation.ControlType]::Button)
        if (-not $analyzeButton) { throw 'The Analyze button was not found.' }

        $invoke = $analyzeButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
        $invoke.Invoke()
        Start-Sleep -Seconds 4
    }

    Save-WindowScreenshot -Handle $handle -Path (Join-Path $shotsDir "01-analysis$langSuffix.png")

    $index = 2
    foreach ($page in $pages) {
        $target = Find-ElementByName -Window $window -Names $page.Names `
            -ControlType ([System.Windows.Automation.ControlType]::Text)
        if (-not $target) {
            $target = Find-ElementByName -Window $window -Names $page.Names `
                -ControlType ([System.Windows.Automation.ControlType]::ListItem)
        }
        if (-not $target) {
            Write-Host "  navigation item '$($page.Names[0])' not found"
            continue
        }

        Invoke-Click -Element $target -Handle $handle
        Save-WindowScreenshot -Handle $handle `
            -Path (Join-Path $shotsDir ("{0:D2}-{1}{2}.png" -f $index, $page.Slug, $langSuffix))
        $index++
    }
}
finally {
    $process.Refresh()
    if (-not $process.HasExited) {
        $null = $process.CloseMainWindow()
        if (-not $process.WaitForExit(10000)) { $process.Kill() }
    }
}
