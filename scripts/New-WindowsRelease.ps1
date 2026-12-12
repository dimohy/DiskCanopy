#requires -Version 7.2
param([string]$UpxArchive)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or [Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') {
    throw 'Run this script on Windows x64.'
}
if ($env:DuxelRoot) { throw 'Release builds use the package lock. Clear DuxelRoot in this shell first.' }
$project = Split-Path $PSScriptRoot
$artifacts = (New-Item -ItemType Directory -Path "$project/artifacts" -Force).FullName
$version = ([xml](Get-Content "$project/DiskCanopy.csproj" -Raw)).SelectSingleNode('/Project/PropertyGroup/Version').InnerText
if ($version -notmatch '^\d+\.\d+(\.\d+)?$') { throw 'Invalid release version.' }
$name = "DiskCanopy-v$version-win-x64"
$release = Join-Path $artifacts $name
if (Test-Path -LiteralPath $release) { throw "Release output already exists at $release" }
$work = (New-Item -ItemType Directory -Path "$artifacts/native-$([guid]::NewGuid().ToString('N'))").FullName
$bin = "$work/DiskCanopy"
$original = "$work/native"
$complete = $false
Push-Location $project
try {
    # Pin the unmodified upstream binary and verify it before extraction.
    $upx = 'upx-5.3.1-win64'
    if (-not $UpxArchive) {
        $UpxArchive = "$work/$upx.zip"
        Invoke-WebRequest "https://github.com/upx/upx/releases/download/v5.3.1/$upx.zip" -OutFile $UpxArchive
    }
    if ((Get-FileHash -LiteralPath $UpxArchive -Algorithm SHA256).Hash -ne
        '9ff51d1646153b33e8c595b02a4f042fe76be6e7f0abcb752918373ac1f9af04') { throw 'UPX archive checksum mismatch.' }
    Expand-Archive -LiteralPath $UpxArchive -DestinationPath $work
    $packer = "$work/$upx/upx.exe"
    $options = @('-c','Release','-r','win-x64','-p:DiskCanopyNative=true','-p:RestoreLockedMode=true',
        '--artifacts-path',"$work/build",'-o',$original,'--disable-build-servers','-warnaserror')
    dotnet publish DiskCanopy.csproj @options
    if ($LASTEXITCODE) { throw 'NativeAOT publish failed.' }
    if ((Get-Item "$original/DiskCanopy.exe").VersionInfo.ProductVersion.Split('+')[0] -ne $version) {
        throw 'The executable and project versions differ.'
    }

    $null = New-Item -ItemType Directory -Path "$bin/Assets"
    $files = @('Assets/DiskCanopy.png','freetype.dll','FluentSystemIcons-Regular.ttf','FluentSystemIcons-Filled.ttf',
        'FluentSystemIcons-LICENSE.txt','Duxel.Core.ThirdPartyNotices.txt','System.IO.Hashing.ThirdPartyNotices.txt',
        'LICENSE','NOTICE','THIRD-PARTY-NOTICES.txt')
    foreach ($file in $files) { Copy-Item -LiteralPath "$original/$file" -Destination "$bin/$file" }
    $assets = Get-Content "$work/build/obj/DiskCanopy/project.assets.json" -Raw | ConvertFrom-Json -AsHashtable
    $runtime = $assets.project.frameworks.Values.downloadDependencies |
        Where-Object name -eq 'Microsoft.NETCore.App.Runtime.NativeAOT.win-x64'
    if ($runtime.version -notmatch '^\[([0-9.]+), \1\]$') { throw 'Expected a pinned NativeAOT runtime.' }
    $runtimePath = $runtime.name.ToLowerInvariant() + '/' + $Matches[1]
    $root = $assets.packageFolders.Keys | Where-Object { Test-Path -LiteralPath (Join-Path $_ $runtimePath) } |
        Select-Object -First 1
    if (-not $root) { throw 'Missing runtime notices.' }
    Copy-Item -LiteralPath "$root/$runtimePath/LICENSE.TXT" -Destination "$bin/dotnet-LICENSE.txt"
    Copy-Item -LiteralPath "$root/$runtimePath/THIRD-PARTY-NOTICES.TXT" -Destination "$bin/dotnet-NOTICES.txt"
    foreach ($file in 'LICENSE','COPYING') { Copy-Item -LiteralPath "$work/$upx/$file" -Destination "$bin/UPX-$file.txt" }
    foreach ($file in 'README.md','README.ko.md') {
        $parts = [regex]::Split([IO.File]::ReadAllText("$project/$file"), '(?m)^## ')
        if ($parts.Count -lt 3) { throw "Missing usage section in $file" }
        [IO.File]::WriteAllText("$bin/$file", "# DiskCanopy v$version" + [Environment]::NewLine + [Environment]::NewLine + '## ' + $parts[1])
    }

    & $packer -9 -o "$bin/DiskCanopy.exe" "$original/DiskCanopy.exe"
    if ($LASTEXITCODE) { throw 'UPX compression failed.' }
    & $packer -t "$bin/DiskCanopy.exe"
    if ($LASTEXITCODE) { throw 'UPX integrity check failed.' }
    $before = (Get-Item "$original/DiskCanopy.exe").Length
    $after = (Get-Item "$bin/DiskCanopy.exe").Length
    if ($after -ge $before) { throw 'The executable did not shrink.' }

    $zip = "$work/$name.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($bin, $zip, [IO.Compression.CompressionLevel]::SmallestSize, $true)
    Expand-Archive -LiteralPath $zip -DestinationPath "$work/verify"
    $app = "$work/verify/DiskCanopy/DiskCanopy.exe"
    if ((Get-FileHash $app).Hash -ne (Get-FileHash "$bin/DiskCanopy.exe").Hash) { throw 'Extracted EXE mismatch.' }
    & "$project/tests/Test-Scan.ps1" -Executable $app
    $null = New-Item -ItemType Directory -Path $release
    Copy-Item -LiteralPath $zip -Destination $release
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name.zip" | Set-Content -LiteralPath "$release/SHA256SUMS.txt" -Encoding ascii
    [pscustomobject]@{ version=$version; nativeBytes=$before; packedBytes=$after; zipBytes=(Get-Item $zip).Length
        zipSHA256=$hash; exeSHA256=(Get-FileHash $app).Hash.ToLowerInvariant() } |
        ConvertTo-Json | Tee-Object -FilePath "$release/validation.json"
    $complete = $true
}
finally {
    Pop-Location
    $path = (Resolve-Path -LiteralPath $work).Path
    if ($complete -and (Split-Path $path) -eq $artifacts -and
        (Split-Path $path -Leaf) -match '^native-[a-f0-9]{32}$' -and
        -not ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $path -Recurse -Force
    } else { Write-Warning "Inspect the build files at $work" }
}
