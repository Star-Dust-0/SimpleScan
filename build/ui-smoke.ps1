# Opens SimpleScan, walks into Settings and back out again through Windows UI Automation, and fails
# if the app exits at any point. This is the check that was missing when Settings crashed on open:
# nothing in the test suite had ever navigated there.
#
#   pwsh build/ui-smoke.ps1 -Exe <path to SimpleScan.exe> -Theme light -Language en
#   pwsh build/ui-smoke.ps1 -Exe <path> -Theme dark -Language ar -ScreenshotPath shots/settings.png
#
# Exit code 0 means the workspace opened, Settings opened, and the workspace came back.

param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$Theme = 'light',
    [string]$Language = 'en',
    [string]$ScreenshotPath = '',
    [int]$StartupSeconds = 14
)

$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -AssemblyName System.Drawing, System.Windows.Forms

if (-not (Test-Path $Exe)) { throw "SimpleScan.exe not found: $Exe" }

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

function Find-AppWindow([int]$processId) {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $processId)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $condition)
}

function Find-ByName($window, [string]$name) {
    if ($null -eq $window) { return $null }
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
}

function Invoke-Control($element, [string]$what) {
    if ($null -eq $element) { throw "The $what control was not found." }
    $pattern = $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $pattern.Invoke()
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

$process = Start-Process $Exe -PassThru
$failed = $false

try {
    Start-Sleep -Seconds $StartupSeconds
    $process.Refresh()
    if ($process.HasExited) { throw "SimpleScan exited at launch ($($process.ExitCode))." }

    $window = Find-AppWindow $process.Id
    if ($null -eq $window) { throw 'The SimpleScan window was not found.' }

    Invoke-Control (Find-ByName $window 'Settings') 'Settings'

    Start-Sleep -Seconds 4
    $process.Refresh()
    if ($process.HasExited) { throw "SimpleScan exited while opening Settings ($($process.ExitCode))." }

    if ($null -eq (Find-ByName $window 'Back')) { throw 'Settings did not open: no Back button appeared.' }

    if ($ScreenshotPath) {
        New-Item -ItemType Directory -Force (Split-Path -Parent $ScreenshotPath) | Out-Null
        Save-Screen $ScreenshotPath
        Write-Host "Saved $ScreenshotPath"
    }

    Invoke-Control (Find-ByName $window 'Back') 'Back'

    Start-Sleep -Seconds 3
    $process.Refresh()
    if ($process.HasExited) { throw "SimpleScan exited while leaving Settings ($($process.ExitCode))." }

    if ($null -eq (Find-ByName $window 'Scan')) { throw 'The workspace did not come back: no Scan button.' }

    Write-Host "Settings opened and returned cleanly ($Language, $Theme)."
}
catch {
    $failed = $true
    Write-Host "UI smoke test failed: $_"
    foreach ($log in @((Join-Path $env:APPDATA 'SimpleScan\app.log'), (Join-Path $env:LOCALAPPDATA 'SimpleScan\app.log'))) {
        if (Test-Path $log) {
            Write-Host "--- $log ---"
            Get-Content $log -Tail 60
        }
    }
}
finally {
    $process.Refresh()
    if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }
}

if ($failed) { exit 1 }
exit 0
