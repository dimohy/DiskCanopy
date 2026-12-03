# Working on DiskCanopy

- Start with [README.md](README.md), [the scan contract](docs/research.md), and [the Fluent 2 Compact guide](docs/fluent2-compact.md).
- DiskCanopy is a standalone Windows app. Restore the locked public NuGet dependencies. Check Duxel signatures at the version in [DiskCanopy.csproj](DiskCanopy.csproj). For 0.4.4 use the [v0.4.4 source](https://github.com/dimohy/Duxel/tree/v0.4.4).
- Keep file-system work in the scanner and UI updates in the render callback. Keep enumeration read-only and retain distinct logical and allocated sizes.
- After a scanner or UI change, run the build and matching tests in the [README](README.md#verify). Check Compact and comfortable rows in a real window after layout changes.
