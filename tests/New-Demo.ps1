$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot
$destination = Join-Path $project 'artifacts/demo'
$marker = Join-Path $destination '.diskcanopy-demo'
if ((Test-Path -LiteralPath $destination) -and -not (Test-Path -LiteralPath $marker -PathType Leaf)) {
    throw "Demo path already exists with other data: $destination"
}
New-Item -Path $destination -ItemType Directory -Force | Out-Null
Set-Content -LiteralPath $marker -Value 'DiskCanopy synthetic fixture'
$files = [ordered]@{
    'Alpha/large.dat' = 128KB
    'Alpha/tiny.txt' = 3
    # Keep the UI test folder visible even in the shortest standard-density details pane.
    'Alpha/assets.bin' = 9MB
    'Beta/Sub/data.bin' = 6MB
    'Archive/2025/records.zip' = 15MB
    'Archive/2026/snapshot.zip' = 6MB
    'Design/stencils.dat' = 5MB
    'Design/exports/sample.dat' = 3MB
    'Documentation/guides.dat' = 2MB
    'Workspace/results.bin' = 3MB
    'Samples/samples.dat' = 4MB
    'Downloads/setup.bin' = 7MB
    'Reports/summary.txt' = 10KB
    'readme.txt' = 512
}
# Days since the last change, so the 3D view can show old and recent files.
$ages = @{
    'Alpha/assets.bin' = 40; 'Alpha/large.dat' = 40; 'Beta/Sub/data.bin' = 420
    'Archive/2025/records.zip' = 980; 'Archive/2026/snapshot.zip' = 610; 'Design/stencils.dat' = 250
    'Design/exports/sample.dat' = 700; 'Documentation/guides.dat' = 520; 'Workspace/results.bin' = 3
    'Samples/samples.dat' = 1300; 'Downloads/setup.bin' = 860
}
$now = [DateTime]::UtcNow
foreach ($file in $files.GetEnumerator()) {
    $path = Join-Path $destination $file.Key
    New-Item -ItemType Directory -Path (Split-Path $path) -Force | Out-Null
    $stream = [IO.File]::Open($path, [IO.FileMode]::Create)
    try { $stream.SetLength($file.Value) } finally { $stream.Dispose() }
    [IO.File]::SetLastWriteTimeUtc($path, $now.AddDays(-[int]$ages[$file.Key]))
}
$destination
