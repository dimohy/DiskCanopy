# Working on DiskCanopy

Start with the [user guide](README.md), [scan contract](docs/research.md#diskcanopy-scan-contract) and [source map](llms.txt). Keep the English and Korean guides paired. Use `main` in the existing checkout.

## Build inputs

- Use [global.json](global.json). [DiskCanopy.csproj](DiskCanopy.csproj) pins Duxel packages from NuGet. Keep [the app lock](packages.lock.json), [test lock](tests/DiskCanopy.Checks/packages.lock.json) and [native lock](packages.native.lock.json) consistent with their restore modes. Check the [matching Duxel sources](https://github.com/dimohy/Duxel/tree/v0.6.5/src) for API signatures. Use `-p:DuxelRoot=...` only to test an existing compatible checkout. Release builds use NuGet.
- Fluent density values and generic splitter behavior belong to Duxel. DiskCanopy owns pane minimums, preferred fractions, navigation state and how disk usage maps to color and area. Follow [the layout guide](docs/fluent2-compact.md).
- Keep scanning read-only. A worker owns one directory at a time. Preserve separate logical and allocated byte counts, reparse exclusions and partial results on cancellation. Pass detached, bounded [snapshots](ScanPreview.cs) to the [render thread](DiskDashboard.Scan.cs). Only expose the complete worker tree after the readers stop and the roll-up finishes.
- Delete through [WindowsShell.Recycle](WindowsShell.cs). It must never delete permanently. When the bin cannot hold an item, ask, and call `DeletePermanently` only after the user confirms that item. Keep the size check because Windows reports an oversized file as recyclable. Test it only with items the check creates.
- The tree shows the direct parent share. The table uses the filtered total. Draw both fills from the left edge underneath the text. The 2D wheel navigates and the 3D wheel zooms at the pointer. Dragging must move the grabbed point with the pointer. Column heights must keep the rule in the legend: proportional within a folder, or one time scale for the view. Check rotation at a fixed scale, picking after zoom and restoration on Back.
- Use the same bounds for headers, content, drawing and input. Keep the folder, row offsets, selection, filter, camera and pane proportions through visual changes. The theme choice has three states even when two of them produce the same colors.

## Verify the changed behavior

Run [the documented checks](README.md#verify) from the repository root. Use the synthetic demo and `--sample --frame` for public screenshots. Inspect both densities, minimum width, maximized view, 3D picking and the transition centered on the theme icon. Test a drive switch with the injected test reader. Keep local drive names and real scan results out of tracked files.

Use the [release script](scripts/New-WindowsRelease.ps1) to trim the NativeAOT build, compress the executable with UPX, verify it and make the ZIP. The version comes from the project. Check the title bar and keep the complete credit in the footer. Verify the [license](LICENSE), [NOTICE](NOTICE), third-party text, icon fonts and `Assets/DiskCanopy.png` in the extracted folder. Run the window and JSON checks against the extracted executable, then compare the downloaded ZIP with the published SHA-256. A local Duxel package test does not establish that a public package is available.

Verify `Duxel.LICENSE.txt` and `Duxel.NOTICE.txt` against the restored `Duxel.App` package and keep its third-party notices separate. Report the packed EXE, the whole extracted folder and the ZIP separately. Use `validation.json` for per-file sizes.
