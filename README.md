# DiskCanopy

DiskCanopy is a Windows disk-usage explorer built with [Duxel](https://github.com/dimohy/Duxel/tree/v0.4.4) and Fluent 2. Scan a drive or folder, compare file size with allocated space, and drill into the folders that account for the largest share. Compact rows are on by default. You can switch to roomier rows from the toolbar.

[한국어](README.ko.md) · [Fluent 2 guide for agents](docs/fluent2-compact.md) · [TreeSize research and implementation scope](docs/research.md)

![DiskCanopy in Compact mode with generated demo data](docs/diskcanopy.png)

## Run on Windows

Install the .NET 11 SDK selected by [global.json](global.json), the .NET 10 runtime, and a Vulkan-capable display driver. The app restores its pinned Duxel packages from NuGet.

```powershell
dotnet restore --locked-mode
dotnet run -c Release
dotnet run -c Release -- 'C:\Users\Public'
```

Use **Choose folder** to open the system picker or enter a drive or folder and select **Scan**. **Stop** preserves the entries already read. **Measure by** changes the sort order and the measure used for shares. The search field filters the current folder by name. Select a folder in either pane or the space chart to open its contents. Selecting a file shows its full path and byte counts below the chart.

Get a JSON summary without opening the UI.

```powershell
dotnet run -c Release -- --scan 'C:\Users\Public'
```

The exit codes are 0 for a finished scan, 1 for an unreadable root, 2 for unreadable subfolders, 64 for invalid arguments, and 130 for cancellation. The result includes up to 16 error details and counts skipped reparse points. Each hard-link name contributes separately. See [the scan contract](docs/research.md#diskcanopy-scan-contract) for details.

## Verify

```powershell
dotnet build -c Release --no-restore
pwsh -NoProfile -File tests/Test-Scan.ps1
pwsh -NoProfile -File tests/New-Demo.ps1
pwsh -NoProfile -File tests/Test-Window.ps1 -Folder artifacts/demo
```

The window test uses Windows UI Automation and needs an interactive Windows desktop. The test inputs are generated within this checkout under `artifacts/`.
