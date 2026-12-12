# Working on DiskCanopy

Start with the [user guide](README.md), [scan contract](docs/research.md#diskcanopy-scan-contract) and [source map](llms.txt). Keep the English and Korean guides paired. Use `main` in the existing checkout.

## Build inputs

- Use the SDK in [global.json](global.json) and the Duxel 0.4.773 sources resolved by [DiskCanopy.csproj](DiskCanopy.csproj). The default is `../Duxel`. Set `DuxelRoot` to the existing Duxel checkout if needed. Check signatures there. Keep the two lock files in sync with dependency changes.
- Fluent density values and generic splitter behavior belong to Duxel. DiskCanopy owns pane minimums, preferred fractions, navigation state and how disk usage maps to color and area. Follow [the layout guide](docs/fluent2-compact.md).
- Keep scanning read-only. A worker owns one directory at a time. Preserve separate logical and allocated byte counts, reparse exclusions and partial results on cancellation. Only publish completed results to the UI on its render thread.
- Use the same bounds for headers, content, drawing and input. Keep the folder, row offsets, selection, filter, camera and pane proportions through visual changes. The theme choice has three states even when two of them produce the same colors.

## Verify the changed behavior

Run [the documented checks](README.md#verify) from the repository root. The synthetic demo is the input for layout tests and public screenshots. Inspect both densities, minimum width, maximized view, 3D picking and the transition centered on the theme icon. Test a drive switch with the injected test reader. Keep local drive names and real scan results out of tracked files.

Check the [license](LICENSE), [NOTICE](NOTICE), third-party text, icon fonts and `Assets/DiskCanopy.png` in the published folder. Run the packaged executable and its JSON scan before distributing it. A local Duxel package test does not establish that a public package is available.
