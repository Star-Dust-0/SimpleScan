# Opens SimpleScan, exercises the workspace toolbar (when -ExercisePages is passed) and walks into
# Settings and back out again through Windows UI Automation, failing if the app exits or logs a
# runtime error at any point.
#
#   pwsh build/ui-smoke.ps1 -Exe <path to SimpleScan.exe> -Theme light -Language en -ExercisePages
#   pwsh build/ui-smoke.ps1 -Exe <path> -Theme dark -Language ar -ScreenshotPath shots/settings.png
#
# Exit code 0 means every exercised view and control worked without crashing.

param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$Theme = 'light',
    [string]$Language = 'en',
    [string]$ScreenshotPath = '',
    [switch]$SkipPages,
    [int]$StartupSeconds = 14
)

$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -AssemblyName System.Drawing, System.Windows.Forms

if (-not (Test-Path $Exe)) { throw "SimpleScan.exe not found: $Exe" }

# Verify WinRT.Runtime.dll satisfies SimpleScan.Core.dll using PE metadata (no assembly load lock).
$buildDir = Split-Path -Parent (Resolve-Path $Exe).Path
$winRtPath = Join-Path $buildDir 'WinRT.Runtime.dll'
$corePath = Join-Path $buildDir 'SimpleScan.Core.dll'
if (-not (Test-Path $winRtPath)) {
    Write-Host "::error::Missing bundled dependency: $winRtPath"
    exit 1
}
$shippedWinRt = [System.Reflection.AssemblyName]::GetAssemblyName($winRtPath).Version
$coreWinRt = $null
if (Test-Path $corePath) {
    $fs = [System.IO.File]::OpenRead($corePath)
    try {
        $pe = New-Object System.Reflection.PortableExecutable.PEReader($fs)
        try {
            $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
            foreach ($handle in $md.AssemblyReferences) {
                $ref = $md.GetAssemblyReference($handle)
                if ($md.GetString($ref.Name) -eq 'WinRT.Runtime') {
                    $coreWinRt = $ref.Version
                    break
                }
            }
        } finally { $pe.Dispose() }
    } finally { $fs.Dispose() }
}
Write-Host "::notice::WinRT.Runtime shipped=$shippedWinRt, SimpleScan.Core references=$coreWinRt ($Language/$Theme)"
if ($coreWinRt -and ($shippedWinRt -lt $coreWinRt)) {
    Write-Host "::error::WinRT.Runtime mismatch: shipped $shippedWinRt < SimpleScan.Core reference $coreWinRt"
    exit 1
}

$ExercisePages = (-not $SkipPages) -and [string]::IsNullOrWhiteSpace($ScreenshotPath)

# Clear any previous log so errors checked below belong strictly to this run.
$localLog = Join-Path $env:LOCALAPPDATA 'SimpleScan\app.log'
if (Test-Path $localLog) { Remove-Item $localLog -Force -ErrorAction SilentlyContinue }

# The app reads its theme and language from its own settings file before the window opens.
$settingsFolder = Join-Path $env:APPDATA 'SimpleScan'
New-Item -ItemType Directory -Force $settingsFolder | Out-Null
@{
    Theme = $Theme
    Language = $Language
    Backdrop = 'micaalt'
    Dpi = 300
    PromptSaveLocation = $true
} | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $settingsFolder 'settings.json') -Encoding utf8

# Generate two synthetic page PNGs when exercising page controls so Rotate, Booklet, Grid, Single,
# Zoom, Fit and Delete run against real decoded pages and Windows OCR.
$demoFiles = @()
if ($ExercisePages) {
    $demoDir = Join-Path $env:TEMP ("simplescan_smoke_" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force $demoDir | Out-Null
    foreach ($idx in 1..2) {
        $bmp = New-Object System.Drawing.Bitmap 800, 1100
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.Clear([System.Drawing.Color]::White)
        $font = New-Object System.Drawing.Font('Arial', 28)
        $g.DrawString("SimpleScan smoke page $idx", $font, [System.Drawing.Brushes]::Black, 80, 120)
        $path = Join-Path $demoDir "page$idx.png"
        $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
        $font.Dispose(); $g.Dispose(); $bmp.Dispose()
        $demoFiles += $path
    }
    $env:SIMPLESCAN_DEMO_PAGE = ($demoFiles -join ';')
} else {
    Remove-Item Env:SIMPLESCAN_DEMO_PAGE -ErrorAction SilentlyContinue
}

function Find-AppWindow([int]$processId) {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $processId)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $condition)
}

function Find-Control($window, [string[]]$idsOrNames) {
    if ($null -eq $window) { return $null }
    foreach ($idOrName in $idsOrNames) {
        $byId = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $idOrName)
        $found = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byId)
        if ($null -ne $found) { return $found }

        $byName = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::NameProperty, $idOrName)
        $found = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byName)
        if ($null -ne $found) { return $found }
    }
    return $null
}

function Dump-Buttons($window) {
    if ($null -eq $window) { return '(no window)' }
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Button)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    $items = @()
    foreach ($el in $all) {
        $items += "[$($el.Current.AutomationId):$($el.Current.Name)]"
    }
    return ($items -join ', ')
}

function Assert-Alive($process, [string]$step) {
    $process.Refresh()
    if ($process.HasExited) { throw "SimpleScan exited during '$step' (exit code $($process.ExitCode))." }
}

function Click-Control($window, $process, [string[]]$idsOrNames, [int]$waitMs = 700) {
    $label = $idsOrNames[0]
    $element = Find-Control $window $idsOrNames
    if ($null -eq $element) {
        $buttons = Dump-Buttons $window
        throw "The '$label' control was not found. Visible buttons: $buttons"
    }
    $invoke = $null
    $toggle = $null
    if ($element.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$invoke)) {
        $invoke.Invoke()
    } elseif ($element.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$toggle)) {
        $toggle.Toggle()
    } else {
        throw "The '$label' control supports neither InvokePattern nor TogglePattern."
    }
    Start-Sleep -Milliseconds $waitMs
    Assert-Alive $process $label
}

function Save-Screen([string]$path) {
    $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bitmap = New-Object System.Drawing.Bitmap $bounds.Width, $bounds.Height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
    $bitmap.Save($path)
    $graphics.Dispose()
    $bitmap.Dispose()
}

    $env:SIMPLESCAN_DIAG = '1'
    $process = Start-Process $Exe -PassThru
    $failed = $false

    try {
        Start-Sleep -Seconds $StartupSeconds
        Assert-Alive $process 'startup'

        $window = Find-AppWindow $process.Id
        if ($null -eq $window) { throw 'The SimpleScan window was not found.' }

        if ($ExercisePages) {
            # Exercise every preview toolbar button on real loaded pages.
            Click-Control $window $process @('RotateRightButton') 1000
            Click-Control $window $process @('RotateLeftButton') 1000
            Click-Control $window $process @('BookletViewButton') 800
            Click-Control $window $process @('GridViewButton') 800
            Click-Control $window $process @('SingleViewButton') 800
            Click-Control $window $process @('ZoomInButton') 600
            Click-Control $window $process @('ZoomOutButton') 600
            Click-Control $window $process @('FitButton') 600
            Click-Control $window $process @('DeletePageButton') 2000
            Click-Control $window $process @('DeletePageButton') 1500
            Write-Host "::notice::Workspace toolbar buttons exercised cleanly ($Language, $Theme)."
        }

        $window = Find-AppWindow $process.Id
        if ($null -eq $window) { throw 'The SimpleScan window disappeared before opening Settings.' }

        Click-Control $window $process @('SettingsButton', 'Settings') 3000
        if ($null -eq (Find-Control $window @('BackButton', 'Back'))) { throw 'Settings did not open: no Back button appeared.' }

        if ($ScreenshotPath) {
            New-Item -ItemType Directory -Force (Split-Path -Parent $ScreenshotPath) | Out-Null
            Save-Screen $ScreenshotPath
            Write-Host "Saved $ScreenshotPath"
        }

        Click-Control $window $process @('BackButton', 'Back') 2500
        if ($null -eq (Find-Control $window @('ScanButton', 'Scan'))) { throw 'The workspace did not come back: no Scan button.' }

        if (Test-Path $localLog) {
            $logText = Get-Content $localLog -Raw
            if ($logText -match 'WinRT\.Runtime|FileNotFoundException|UnhandledException|Demo page failed') {
                $excerpt = ($logText -replace "`r?`n", ' | ')
                if ($excerpt.Length -gt 600) { $excerpt = $excerpt.Substring(0, 600) }
                throw "Errors were recorded in app.log: $excerpt"
            }
        }

        Write-Host "::notice::UI smoke test passed cleanly ($Language, $Theme)."
    }
    catch {
        $failed = $true
        $errMsg = $_.Exception.Message -replace "`r?`n", ' '
        $process.Refresh()
        $state = if ($process.HasExited) { "exited=$($process.ExitCode)" } else { "running" }
        $logTail = ''
        if (Test-Path $localLog) {
            $rawLog = (Get-Content $localLog -Tail 30) -join ' | '
            if ($rawLog.Length -gt 1500) { $rawLog = $rawLog.Substring($rawLog.Length - 1500) }
            $logTail = " | app.log: $rawLog"
        }
        $eventInfo = ''
        try {
            $events = Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = (Get-Date).AddMinutes(-2) } -MaxEvents 10 -ErrorAction SilentlyContinue |
                Where-Object { $_.Message -match 'SimpleScan' } | Select-Object -First 3
            if ($events) {
                $joined = ($events | ForEach-Object { ($_.ProviderName + ': ' + ($_.Message -replace "`r?`n", ' ')) }) -join ' || '
                if ($joined.Length -gt 800) { $joined = $joined.Substring(0, 800) }
                $eventInfo = " | eventlog: $joined"
            }
        } catch { }
        $werInfo = ''
        try {
            $werRoots = @(
                'C:\ProgramData\Microsoft\Windows\WER\ReportArchive',
                'C:\ProgramData\Microsoft\Windows\WER\ReportQueue',
                (Join-Path $env:LOCALAPPDATA 'Microsoft\Windows\WER\ReportArchive'),
                (Join-Path $env:LOCALAPPDATA 'Microsoft\Windows\WER\ReportQueue')
            ) | Where-Object { Test-Path $_ }
            $werFile = Get-ChildItem -Path $werRoots -Recurse -Filter 'Report.wer' -ErrorAction SilentlyContinue |
                Where-Object { $_.DirectoryName -match 'SimpleScan' } |
                Sort-Object LastWriteTime -Descending | Select-Object -First 1
            if ($werFile) {
                $sigLines = Get-Content $werFile.FullName | Where-Object { $_ -match '^(EventType|Sig\[|DynamicSig\[|NsAppName)' }
                $werText = ($sigLines -join ' ; ')
                if ($werText.Length -gt 900) { $werText = $werText.Substring(0, 900) }
                $werInfo = " | wer: $werText"
            }
        } catch { }
        Write-Host "::error::UI smoke test failed ($Language, $Theme, $state): $errMsg$logTail$eventInfo$werInfo"
        foreach ($log in @((Join-Path $env:APPDATA 'SimpleScan\app.log'), $localLog)) {
            if (Test-Path $log) {
                Write-Host "--- $log ---"
                Get-Content $log -Tail 80
            }
        }
    }
    finally {
        Remove-Item Env:SIMPLESCAN_DEMO_PAGE -ErrorAction SilentlyContinue
        Remove-Item Env:SIMPLESCAN_DIAG -ErrorAction SilentlyContinue
        $process.Refresh()
        if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }
        if ($demoFiles.Count -gt 0) {
            $parent = Split-Path -Parent $demoFiles[0]
            if (Test-Path $parent) { Remove-Item $parent -Recurse -Force -ErrorAction SilentlyContinue }
        }
    }

if ($failed) { exit 1 }
exit 0
