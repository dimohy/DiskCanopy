# DiskCanopy

DiskCanopy shows where disk space goes on Windows. Start with the largest rectangle in the treemap, open a folder, and compare its contents in the table. The folder tree on the left keeps the current location visible. Scanning is read-only.

[한국어](README.ko.md) · [Fluent 2 implementation](docs/fluent2-compact.md) · [How sizes are counted](docs/research.md#diskcanopy-scan-contract)

![Compact layout showing the folder tree, treemap and details](docs/diskcanopy.png)

[Standard density in the light theme](docs/diskcanopy-standard.png) · [Rotatable 3D view](docs/diskcanopy-3d.png)

## Open a folder

Extract the Windows build and keep its files together. Run `DiskCanopy.exe`. The default view uses **Fluent 2 Compact** and follows the system theme. Pick a drive or use the blue folder button. The Windows build needs a Vulkan-capable driver and the .NET 10 x64 runtime.

| To | Use |
| --- | --- |
| Switch drives | Click the drive icon next to the folder, or press Ctrl+G, type a drive letter and press Enter. The new scan replaces the previous one. |
| Open a folder or edit the path | Ctrl+O or Ctrl+L, then Enter |
| Rescan the original root or stop a scan | F5 or Esc. Stopping keeps the entries already read. |
| Resize panes | Drag the divider anywhere along its length. Double-click to reset. With the divider focused, use the arrow keys, Home or End. |
| Open a folder | Click its name or tile, or scroll up over its tile. Use the chevron to expand just the tree. |
| Restore the previous view | Right-click or scroll down over the map, or press Alt+Left. Restores the folder, filter, scroll positions, measure and camera. |
| Go to the parent or scan root | Alt+Up or Alt+Home |
| Filter the current folder | Ctrl+F. Search matches immediate child names. Esc clears the filter. |
| Change theme | Click the rightmost icon or press Ctrl+T to cycle through **Dark → Light → System**. The moon, sun or monitor shows the current choice. |
| Switch density or toggle the table | Ctrl+Shift+C or Ctrl+D |
| Rotate the 3D view | F8, then drag horizontally to turn and vertically to tilt. The reset button beside the measure picker restores the camera. |

**System** follows changes to the Windows app theme. When the colors change, the new theme spreads from the icon. The animation respects reduced motion. On the next launch, DiskCanopy starts in System mode unless you pass a theme option.

**Allocated size**, **File size** and **File count** control both the area of each tile and its share. **Name** sorts alphabetically and keeps allocated bytes as the measure. Percentages refer to the visible total, including after filtering. Very small tiles can share one rectangle. Find the individual items in the table. Select a file to see its exact byte counts. Press Esc to clear the selection.

## Build on Windows

Use the SDK in [global.json](global.json) and the Duxel **0.4.773 source** with `Fluent2Density`, `UiImmediateContext.Splitter`, `UiSearchBoxOptions.DisplayTransformation` and `UiImmediateContext.SystemColorScheme`. The [project](DiskCanopy.csproj) resolves the existing Duxel checkout at `../Duxel`. For another location set `$env:DuxelRoot` to its absolute path for this PowerShell session before restoring and building. Duxel 0.4.772 predates these APIs.

```powershell
dotnet restore --locked-mode
dotnet build -c Release --no-restore
.\bin\Release\net10.0-windows\DiskCanopy.exe
.\bin\Release\net10.0-windows\DiskCanopy.exe 'C:\Users\Public' --standard --light
```

The window accepts an optional folder, `--standard`, `--3d` and one of `--dark`, `--light` or `--system`. To print JSON in a console without opening a window, run the DLL directly.

```powershell
dotnet .\bin\Release\net10.0-windows\DiskCanopy.dll --scan 'C:\Users\Public'
```

Exit codes are 0 for success, 1 for an unreadable root, 2 for unreadable subfolders, 64 for invalid arguments and 130 for cancellation. The report includes immediate children, recursive totals, skipped links and up to 16 example errors. Each hard-link name counts separately.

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

[The input tests](tests/DiskCanopy.Checks/Contracts.cs) use Duxel frames and pointer events. [The window test](tests/Test-Window.ps1) runs the Windows executable. Create a framework-dependent folder with `dotnet publish -c Release --no-restore --no-self-contained -o artifacts/DiskCanopy`.

## License

Made by **dimohy**. DiskCanopy is available under the [Apache License 2.0](LICENSE). Keep the [NOTICE](NOTICE) and [third-party notices](THIRD-PARTY-NOTICES.txt) with the application.
