# Build a compact desktop tool with Duxel Fluent 2

[DiskCanopy](../README.md) is a runnable Windows example using public Duxel 0.4.4 packages. Use its [project file](../DiskCanopy.csproj), [entry point](../Program.cs), and [dashboard](../DiskDashboard.cs) together. The package version determines where the Fluent APIs live. The 0.4.4 runtime supplies the `Duxel.Core.Fluent` factories. Check the [matching source tag](https://github.com/dimohy/Duxel/tree/v0.4.4) before adopting signatures from another version.

## Choose density by area

Use normal-size Fluent commands for the main toolbar. Use `Fluent.Text(Text.Caption1, …)` for dense data and `Fluent.Text(Text.Title2, …)` for the page heading. The example uses 26 px rows for Compact and 34 px rows for comfortable. The source sets the virtual row extent and the name button's height from that selection.

```csharp
var title = Fluent.Text(Text.Title2, "Workspace");
var label = Fluent.Text(Text.Caption1, "Updated just now");
var open = Fluent.Button("Open folder", PickFolder);
var actions = Dux.Row(new(Spacing: 8, CrossAxisAlignment: UiCrossAxisAlignment.Center),
    open, label);
var body = Dux.Column(new(Spacing: 6, MainAxisSize: UiMainAxisSize.Min),
    title, actions);
DuxelWindowsApp.Run(DuxelApp.Options(body, title: "Workspace", width: 800, height: 500));
```

The example requires `using Duxel.App;`, `using Duxel.Core;`, and `using Duxel.Windows.App;`. Supply an `Action PickFolder` for the open command. [DiskDashboard.PickFolder](../DiskDashboard.cs) shows the complete folder picker wired to the running session. For a different palette leave `Design` and `Theme` at their host defaults first and test the system light, dark, and contrast settings.

## Realize only the visible rows

Use `Dux.VirtualList` for large results. Supply a stable key for each item. In [DiskDashboard](../DiskDashboard.cs), the key combines the scan generation with the entry ID. Sorting and filtering can then reorder a result while preserving each visible entry's identity. `Create` constructs the row. `Bind` updates the existing row. After changing the projection, set `ItemCount` and call `Refresh()`.

Return one layout root from each row's `Build` method. The example uses `Dux.Row`, `Dux.Expanded`, and `Dux.SizedBox` so each column receives its own allocation. Retain an owned row through `context.Child(key, factory)` on every build. For the name action, [RowNamePresentation](../RowNamePresentation.cs) uses Fluent typography and theme colors while `UiReleaseButtonBehavior` supplies keyboard and pointer activation. The custom painter clips to the assigned cell and draws a focus outline.

## Wake the app when data changes

Disk I/O runs on a worker. The worker requests a frame via `DuxelApp.RequestFrame()` after publishing progress or completing. The UI applies the result and updates widget state inside the render callback. The idle platform loop can wait for the next event between updates.

## Verify an adaptation

Build with `dotnet restore --locked-mode` and `dotnet build -c Release --no-restore`. Run the actual window and verify measured row spacing, focus, scrolling, resizing, and data refresh. [Test-Window.ps1](../tests/Test-Window.ps1) exercises the published package's Windows accessibility surface.
