# A resizable Fluent 2 workspace

[DiskCanopy](../README.md) · [한국어](fluent2-compact.ko.md)

The [project](../DiskCanopy.csproj) restores Duxel 0.6.5 from NuGet. Check signatures against the [matching source](https://github.com/dimohy/Duxel/tree/v0.6.5/src). The icons and widgets come from `Duxel.Fluent2`. [Program.cs](../Program.cs) chooses the initial design, the window icon and a minimum size of 930 × 680.

## Use a single density preset

[DiskDashboard](../DiskDashboard.cs) keeps the active folder, history, query, selected file and preferred sizes. It chooses `Fluent2Density.Compact` or `Fluent2Density.Standard` for the entire frame. These are Duxel presets in logical units.

| Preset | Edge inset | Toolbar | Button | Gap between commands | Input | Row | Divider |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Compact | 8 | 40 | 28 | 4 | 24 | 26 | 8 |
| Standard | 16 | 56 | 36 | 6 | 32 | 34 | 12 |

[The toolbar](../DiskDashboard.Toolbar.cs) shows the folder path as a label until it is edited. Pass the preset's `Toolbar` to the view group to keep the selected backgrounds separate. [Icon commands](../FluentCommands.cs) have accessible names and tooltips. Match the row height to the extent in each virtual list. Convert offsets through the row index on a density change to keep the same item in view. [RowNamePresentation](../RowNamePresentation.cs) paints chevrons, file and folder icons, focus and selection.

## Measure each pane once

1. Call `density.BeginRoot(ui, edgeToEdge: true)` before the first control. Read the screen origin and available size once. Apply the inset only to the contents of the full-width bars and the work area.
2. [CanopyLayout](../CanopyLayout.cs) calls `ui.Splitter` for columns, then again for rows inside the right pane. It uses the returned `First` and `Second` bounds for both the header and body of each pane. Moving the cursor can change where the next line starts.
3. Keep the preferred fractions outside the frame. The initial tree width is 28% within density-specific limits. The map receives 66% of the remaining height when the table is visible. Dragging sets the preferred fraction, and double-clicking resets it. A narrow window can temporarily constrain a pane.
4. Use `Dux.SplitView` with a bound ratio when the two panes can be expressed as ordinary child views. DiskCanopy uses the immediate API because its map needs the same coordinates for rendering and hit testing.

## Keep the view responsive

[The scanner](../DiskScan.cs) maintains a [separate two-level preview](../ScanPreview.cs). [The render thread](../DiskDashboard.Scan.cs) takes the newest snapshot for all three views, leaving the readers’ child lists private. [Drive selection](../DiskDashboard.Drives.cs) queues the next root until the previous scan stops. The [status bar](../DiskDashboard.Chrome.cs) shows elapsed time and the last folder reported. The version sits beside the app name in the title bar, leaving room for the author and license below.

Paint each row’s share in faint gray from the left edge before drawing indentation, icons and text. Divide by the direct parent’s total in the tree and by the filtered total in the table. Skip the fill when the total is zero or Windows forces high-contrast colors.

[The treemap](../Treemap.cs) keeps the largest weights per group and aggregates the rest. Resizing reuses the ranking. [MapCamera](../MapCamera.cs) keeps the scale constant as the map turns and moves back slightly for a view from above. When a drag starts, `Grab` finds the point under the pointer and converts the drag into turn and tilt so that this point follows the pointer. Near the center and at the left and right edges, where a point cannot follow exactly, it limits the speed instead. [Columns](../DiskDashboard.Columns.cs) take their height from a second measure. Size and file count are proportional within a folder, and time since the last change uses one scale for the whole view. `Lift` moves the flat map into the 3D view, and reduced motion skips that animation. [Wheel events over the map](../DiskDashboard.Map.cs) zoom at the pointer in 3D and navigate folders in 2D. The same drawing order determines which tile is under the pointer. Going back restores filters, measures, scroll offsets, camera angle and zoom.

[The theme toggle](../DiskDashboard.Theme.cs) binds one `UiToggle` to an enum. A moon means Dark, a sun means Light and a monitor means System. Keep the choice separate from the displayed colors. Read `ui.SystemColorScheme` when following the host. Compare the requested style first, then pass the button center to `UiThemeTransition` only if the colors change. Switching from System to an identical Dark choice still updates the icon. Forced colors and reduced motion take priority.

## Check the actual window

Run the [verification commands](../README.md#verify) first. The [input checks](../tests/DiskCanopy.Checks/Contracts.cs) exercise both densities at 100%, 125% and 150%, including drive changes and simulated Windows color preferences. Use the [window harness](../tests/DiskCanopy.Checks/Program.cs) to capture its own Vulkan window on the interactive desktop.

```powershell
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/compact.png 1400 880 --sample --frame
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/standard.png 1400 880 --standard --light --sample --frame
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/3d.png 1400 880 --3d --age --sample --frame
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/preview.png 1400 880 --scanning --sample --frame
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/narrow.png 930 680 --standard --3d --light
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/transition.png 1400 880 --cycle
```

The last command requests a transition after the first frame. Capture timing depends on the compositor and motion settings. Check that the new colors spread from the far-right icon. Inspect the narrow view for truncated commands and compare the tree and map with their headers. Use `--maximized` to inspect a wide screen. Keep `--welcome` and `--drives` captures private if they contain local volume labels.

`--sample` reads the demo files and displays their root as `C:\Example\demo`. `--frame` includes the title bar. `--scanning` holds one intermediate snapshot for inspection. Use `--waiting` to check the delayed-update message.
