param([Parameter(Mandatory)][string]$Folder, [string]$Configuration = 'Release', [string]$Executable)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,WindowsBase
$project = Split-Path $PSScriptRoot
$app = if ($Executable) { (Resolve-Path -LiteralPath $Executable).Path }
    else { Join-Path $project "bin/$Configuration/net10.0-windows/DiskCanopy.exe" }
$folderPath = (Resolve-Path -LiteralPath $Folder).Path
$logRoot = Join-Path $project 'artifacts/window-test'
New-Item -ItemType Directory -Path $logRoot -Force | Out-Null
$process = Start-Process -FilePath $app -ArgumentList ('"' + $folderPath + '"') -WorkingDirectory (Split-Path $app) -PassThru `
    -RedirectStandardError (Join-Path $logRoot 'errors.log') -RedirectStandardOutput (Join-Path $logRoot 'output.log')

function Wait-For([scriptblock]$Probe, [string]$Description) {
    $deadline = [datetime]::UtcNow.AddSeconds(10)
    do {
        $matching = & $Probe
        if ($matching) { return $matching }
        Start-Sleep -Milliseconds 75
    } while ([datetime]::UtcNow -lt $deadline -and -not $process.HasExited)
    throw "Timed out waiting for $Description."
}

function Find-Element([string]$Name, $Scope = $null) {
    if (-not $Scope) { $Scope = $script:window }
    $match = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $Name)
    $Scope.FindFirst([Windows.Automation.TreeScope]::Descendants, $match)
}

function Invoke-Control($Control) {
    $Control.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Get-RowPitch($Table) {
    $buttonType = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Button)
    $positions = $Table.FindAll([Windows.Automation.TreeScope]::Descendants, $buttonType) |
        ForEach-Object { $_.Current.BoundingRectangle } | Where-Object { -not $_.IsEmpty } |
        Sort-Object Y | Select-Object -First 2
    if ($positions.Count -eq 2) { $positions[1].Y - $positions[0].Y }
}

try {
    $window = Wait-For {
        $process.Refresh()
        if ($process.MainWindowHandle -ne [IntPtr]::Zero) {
            [Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
        }
    } 'the window'
    $version = (Get-Item -LiteralPath $app).VersionInfo.ProductVersion.Split('+')[0]
    $null = Wait-For { $window.Current.Name -eq "DiskCanopy v$version" } 'version in the native title bar'
    $credit = Wait-For { Find-Element 'Made by dimohy   ·   Apache 2.0' } 'author and license'
    if ($credit.Current.BoundingRectangle.Right -ge $window.Current.BoundingRectangle.Right) { throw 'License clipped.' }
    $table = Wait-For { Find-Element 'Folder contents' } 'the file table'
    $outline = Wait-For { Find-Element 'Folder outline' } 'the folder outline'
    $null = Wait-For { Find-Element 'Alpha' $table } 'Alpha in the table'
    $null = Wait-For { Find-Element 'Beta' $table } 'Beta in the table'
    $compactDelta = Get-RowPitch $table
    if ($compactDelta -ne 26) { throw "Expected compact rows 26 px apart, got $compactDelta." }
    $toggle = Wait-For {
        $button = Find-Element 'Compact rows'
        if ($button -and $button.Current.IsEnabled) {
            $pattern = $button.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
            if ($pattern.Current.ToggleState -eq [Windows.Automation.ToggleState]::On) { $pattern }
        }
    } 'the active Compact command'
    $toggle.Toggle()
    # A density change rebuilds the virtual rows. Read their current UI Automation elements.
    $table = Wait-For {
        $rows = Find-Element 'Folder contents'
        if ($rows -and (Get-RowPitch $rows) -eq 34) { $rows }
    } 'standard row height'
    $outline = Wait-For { Find-Element 'Folder outline' } 'the standard folder outline'

    Invoke-Control (Find-Element 'Expand Beta' $outline)
    $null = Wait-For { Find-Element 'Sub' $outline } 'expanded Beta outline'
    Invoke-Control (Find-Element 'Collapse Beta' $outline)
    $null = Wait-For { -not (Find-Element 'Sub' $outline) } 'collapsed Beta outline'
    Invoke-Control (Find-Element 'Alpha' $table)
    $large = Wait-For { Find-Element 'large.dat' $table } 'drilling into Alpha'
    Invoke-Control $large
    $null = Wait-For {
        $window.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) |
            Where-Object { $_.Current.Name -like '*large.dat*|*131,072*' } | Select-Object -First 1
    } 'file selection details'

    $query = Find-Element 'Filter current folder'
    $query.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('tiny')
    $null = Wait-For { (Find-Element 'tiny.txt' $table) -and -not (Find-Element 'large.dat' $table) } 'filter result'
    Invoke-Control (Find-Element 'Parent folder')
    $null = Wait-For { Find-Element 'Alpha' $table } 'return to the parent folder'
    Invoke-Control (Find-Element 'Scan')
    $null = Wait-For { Find-Element 'Beta' $table } 'rescan results'
    "Windows UI checks passed. v$version, Compact 26 px, standard 34 px, expand, collapse, open folder, select file, filter, parent, rescan."
}
finally {
    if (-not $process.HasExited) {
        $process.CloseMainWindow() | Out-Null
        if (-not $process.WaitForExit(5000)) { throw "DiskCanopy did not exit." }
    }
}

if ($process.ExitCode -ne 0) { throw "DiskCanopy exited with $($process.ExitCode)." }
