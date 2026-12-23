# DiskCanopy

DiskCanopy is a disk usage explorer for Windows, built with [Duxel](https://github.com/dimohy/Duxel) and its Fluent 2 controls. Pick a drive, watch the treemap fill in and open the largest folder to see what takes up space. Scanning is read-only. Files change only when you delete an item.

**[Download v0.4.1 for Windows x64](https://github.com/dimohy/DiskCanopy/releases/download/v0.4.1/DiskCanopy-v0.4.1-win-x64.zip)** · [Release notes and SHA-256](https://github.com/dimohy/DiskCanopy/releases/tag/v0.4.1) · [한국어](README.ko.md)

This guide describes version 0.4.2 in this repository. The v0.4.1 download does not include the File Explorer and Recycle Bin menu, the faster scanner or the column heights in 3D.

![DiskCanopy v0.4.1 in Fluent 2 Compact with the folder tree, treemap and details for the demo folder](docs/diskcanopy.png)

[Standard density in the light theme](docs/diskcanopy-standard.png) · [3D treemap](docs/diskcanopy-3d.png) · [Scan in progress](docs/diskcanopy-scanning.png)

## Open a folder

Extract the entire ZIP and run `DiskCanopy.exe`. You need Windows x64 and a Vulkan-capable graphics driver. The release includes the .NET runtime code it needs. The app starts in **Fluent 2 Compact** and follows the Windows theme. Use the blue folder button or the drive icon beside it.

**During a scan**, the tree, map and table show a preview of the first two levels. Large groups may appear as *Other folders* or *Other files*. The status bar shows elapsed time, counts and the last folder reported. After two seconds without a new reading, it shows how long the wait has been. You can browse the results when the scan finishes or after you stop it.

**Compare sizes** using the faint gray background behind each row. The tree shows a folder’s share of its parent. The table shows each item’s share of the visible total, so filtering changes the denominator. Choose **Allocated size**, **File size** or **File count** to change the measure. **Name** sorts alphabetically and uses allocated bytes for area and share. Look in the table for items too small to label on the map.

| Action | Mouse or keyboard |
| --- | --- |
| Choose a drive | Ctrl+G, type a drive letter, then Enter. Choosing a new drive replaces the current scan. |
| Pick a folder or enter a path | Ctrl+O to choose, or Ctrl+L to edit the path and Enter to scan |
| Rescan the root or stop scanning | F5 or Esc. Stopping keeps the entries already read. |
| Open a folder or inspect a file | Click its name or tile. The chevron expands a branch without opening it. |
| Navigate the 2D map | Scroll up over a folder to open it. Scroll down to go back. |
| Turn and zoom the 3D map | Press F8, then grab any point and drag. The point follows the pointer, so a drag to the side turns the map and a drag up or down tilts it. Scroll to zoom at the pointer (35–800%). The reset icon restores the original view. |
| Choose what the 3D height shows | Pick size, files or last change in the **Height** list above the map, or press F9. |
| Open in File Explorer or delete | After the scan, right-click a table row, a map tile or a folder in the tree. Choose **Open in File Explorer** (**Show in File Explorer** for a file) or **Move to Recycle Bin**. |
| Go back | Press Alt+Left, or right-click the map and choose **Go back**. This restores the folder, filter, scroll positions, measure and camera. |
| Go to the parent or scan root | Alt+Up or Alt+Home |
| Filter immediate children | Ctrl+F. Esc clears the filter or file selection. |
| Resize panes | Drag either divider. Double-click to reset. With a divider focused, use the arrow keys, Home or End. |
| Switch density or show and hide the table | Ctrl+Shift+C or Ctrl+D |
| Change the theme | Click the rightmost icon or press Ctrl+T to cycle through Dark → Light → System. |

**Use 3D to compare two measures at once.** The area of a column still shows the measure you chose, and its height can show another one. With **Height: last change**, large files that nobody has touched for a long time stand out as wide, tall columns. A folder counts as changed when its newest file changed. The height runs up to 4 weeks, 1 year or 3 years, depending on the files in view, and lines on the columns divide that time. With **Height: size** or **Height: files**, each column is measured against the largest item in the same folder. Labels name the largest items, and pointing at a column outlines all of it, even behind other columns.

**Move to Recycle Bin** does not ask first, and you can restore the item from the bin. If the location has no Recycle Bin or the item exceeds the bin’s size limit, the app asks whether to delete it permanently. Choose **Delete permanently** to delete it for good, or **Cancel** to keep it. The scan root cannot be deleted. Empty the bin to free the space.

The moon, sun and monitor show the theme choice. When the colors change, the new theme spreads from the icon. The animation respects reduced motion. When launching the app you can specify a folder and optionally pass `--standard`, `--3d` or one of `--dark`, `--light` and `--system`.

To read a JSON report in PowerShell, run this from the extracted folder.

```powershell
.\DiskCanopy.exe --scan 'C:\Users\Public' | ConvertFrom-Json
```

Exit codes are 0 for success, 1 for an unreadable root, 2 for unreadable subfolders, 64 for invalid arguments and 130 for cancellation. The report includes immediate children, recursive totals, skipped links and up to 16 example errors. Each hard-link name counts separately.

## Build on Windows

Install the .NET SDK selected by [global.json](global.json) and the .NET 10 runtime for the development build. The [project](DiskCanopy.csproj) restores [Duxel 0.6.5](https://github.com/dimohy/Duxel/releases/tag/v0.6.5) from NuGet.

```powershell
dotnet restore --locked-mode
dotnet build -c Release --no-restore
.\bin\Release\net10.0-windows\DiskCanopy.exe 'C:\Users\Public' --standard --light
dotnet .\bin\Release\net10.0-windows\DiskCanopy.dll --scan 'C:\Users\Public'
```

For local Duxel development, use `dotnet build -c Release -p:DuxelRoot=../Duxel` with an existing compatible checkout. This mode writes a separate lock file under `obj`.

## Verify

Run these commands from the project root on an interactive Windows desktop. The demo uses synthetic files under `artifacts/demo`.

```powershell
dotnet restore tests/DiskCanopy.Checks --locked-mode
dotnet build tests/DiskCanopy.Checks -c Release --no-restore
pwsh -NoProfile -File tests/New-Demo.ps1
pwsh -NoProfile -File tests/Test-Scan.ps1
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build
pwsh -NoProfile -File tests/Test-Window.ps1 -Folder artifacts/demo
```

[Input checks](tests/DiskCanopy.Checks/Contracts.cs) · [Live scan checks](tests/DiskCanopy.Checks/PreviewChecks.cs) · [Fluent 2 layout and screenshots](docs/fluent2-compact.md) · [Counting rules](docs/research.md#diskcanopy-scan-contract)

## Create the Windows release

Install the [Native AOT prerequisites](https://learn.microsoft.com/dotnet/core/deploying/native-aot/), including the Visual Studio Desktop development with C++ workload. The [release script](scripts/New-WindowsRelease.ps1) restores locked packages, publishes a fully trimmed Windows x64 executable, checks the [UPX 5.3.1](https://github.com/upx/upx/releases/tag/v5.3.1) archive, compresses the EXE with `-9` and tests its integrity. It then creates the ZIP, extracts it and runs the CLI checks. Run the window test on the extracted build too.

```powershell
pwsh -NoProfile -File scripts/New-WindowsRelease.ps1
$release = 'artifacts/DiskCanopy-v0.4.2-win-x64'
Expand-Archive "$release/DiskCanopy-v0.4.2-win-x64.zip" -DestinationPath $release
pwsh -NoProfile -File tests/Test-Window.ps1 -Folder artifacts/demo -Executable "$release/DiskCanopy/DiskCanopy.exe"
```

### Open drives from File Explorer

After extracting the build to a permanent folder, run the [menu script](scripts/Set-DriveMenu.ps1) with PowerShell 7 to add DiskCanopy to the context menu of drives for the current user. On Windows 11 it appears under **Show more options** (Shift+F10). Run the script with `-Remove` to take it out.

```powershell
pwsh -NoProfile -File scripts/Set-DriveMenu.ps1 -Executable 'C:\Tools\DiskCanopy\DiskCanopy.exe'
```

## License

Made by **dimohy**. DiskCanopy is available under the [Apache License 2.0](LICENSE). Keep the [NOTICE](NOTICE) and [third-party notices](THIRD-PARTY-NOTICES.txt) with the application.

This release uses [Duxel 0.6.5](https://github.com/dimohy/Duxel/tree/v0.6.5). The ZIP includes its [Apache 2.0 license](https://github.com/dimohy/Duxel/blob/v0.6.5/LICENSE) and [attribution to dimohy](https://github.com/dimohy/Duxel/blob/v0.6.5/NOTICE) as `Duxel.LICENSE.txt` and `Duxel.NOTICE.txt`. Third-party icons, fonts and libraries retain their own licenses.
