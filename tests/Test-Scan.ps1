param([string]$Configuration = 'Release', [string]$Executable)
$ErrorActionPreference = 'Stop'
$ProjectRoot = Split-Path $PSScriptRoot
$application = if ($Executable) { (Resolve-Path -LiteralPath $Executable).Path }
    else { Join-Path $ProjectRoot "bin/$Configuration/net10.0-windows/DiskCanopy.exe" }
if (-not (Test-Path -LiteralPath $application -PathType Leaf)) { throw "Build DiskCanopy first." }
$testParent = Join-Path $ProjectRoot 'artifacts'
$fixture = Join-Path $testParent ("scan-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path "$fixture/root/Alpha", "$fixture/root/Beta/Sub", "$fixture/empty", "$fixture/outside" -Force | Out-Null

function Assert-Equal($Actual, $Expected, $Name) {
    if ($Actual -ne $Expected) { throw "$Name expected $Expected, got $Actual" }
}

try {
    [IO.File]::WriteAllBytes("$fixture/root/Alpha/large.dat", [byte[]]::new(131072))
    [IO.File]::WriteAllBytes("$fixture/root/Alpha/tiny.txt", [byte[]](1,2,3))
    [IO.File]::WriteAllBytes("$fixture/root/Beta/Sub/data.bin", [byte[]]::new(32768))
    [IO.File]::WriteAllBytes("$fixture/outside/not-counted.bin", [byte[]]::new(2000))
    New-Item -ItemType Junction -Path "$fixture/root/Beta/do-not-follow" -Target "$fixture/outside" | Out-Null

    $scan = & $application --scan "$fixture/root" | ConvertFrom-Json
    Assert-Equal $LASTEXITCODE 0 'Normal scan exit'
    Assert-Equal $scan.LogicalBytes 163843 'Root logical bytes'
    Assert-Equal $scan.FileCount 3 'Root file count'
    Assert-Equal $scan.FolderCount 3 'Root folder count'
    Assert-Equal $scan.SkippedLinks 1 'Junction skipped'
    Assert-Equal $scan.ErrorCount 0 'Root unreadable count'
    Assert-Equal $scan.Children[0].Name 'Alpha' 'Child name'
    Assert-Equal $scan.Children[0].LogicalBytes 131075 'Alpha logical bytes'
    Assert-Equal $scan.Children[1].LogicalBytes 32768 'Beta recursive logical bytes'
    Assert-Equal $scan.AllocatedBytes ($scan.Children.AllocatedBytes | Measure-Object -Sum).Sum 'Allocation rolls up'
    if ($scan.AllocatedBytes -le 0) { throw 'Expected nonzero allocated bytes' }

    $empty = & $application --scan "$fixture/empty" | ConvertFrom-Json
    Assert-Equal $LASTEXITCODE 0 'Empty scan exit'
    Assert-Equal $empty.LogicalBytes 0 'Empty size'
    Assert-Equal $empty.RootReadable $true 'Empty is readable'

    $missing = & $application --scan "$fixture/nonexistent" | ConvertFrom-Json
    Assert-Equal $LASTEXITCODE 1 'Missing root exit'
    Assert-Equal $missing.RootReadable $false 'Missing root state'
    Assert-Equal $missing.ErrorCount 1 'Missing root diagnostic count'

    $junction = & $application --scan "$fixture/root/Beta/do-not-follow" | ConvertFrom-Json
    Assert-Equal $LASTEXITCODE 1 'Selected junction exit'
    Assert-Equal $junction.RootReadable $false 'Selected junction refused'
    "Scan checks passed. File size $($scan.LogicalBytes) B, allocation $($scan.AllocatedBytes) B, elapsed $($scan.Milliseconds) ms."
}
finally {
    $realPath = (Resolve-Path -LiteralPath $fixture).Path
    $expectedParent = (Resolve-Path -LiteralPath $testParent).Path
    if ((Split-Path $realPath) -eq $expectedParent -and (Split-Path $realPath -Leaf) -match '^scan-[a-f0-9]{32}$') {
        $junctionPath = Join-Path $realPath 'root/Beta/do-not-follow'
        if (Test-Path -LiteralPath $junctionPath) { Remove-Item -LiteralPath $junctionPath -Force }
        Remove-Item -LiteralPath $realPath -Recurse -Force
    }
}
