# TreeSize Free research

The local reference was TreeSize Free 4.8.1.609 x64. REA inspected the installed executable's PE imports. The result included `DeviceIoControl`, `NtQueryDirectoryFile`, `NtQueryDirectoryFileEx`, `FindNextFileW`, and `GetCompressedFileSizeW`. The executable's SHA-256 was `53b6c2ef187438881896ecd48f9c5142f8719a5c8f4e563acd009d81b42e0f0e`. Imports establish which APIs the binary references. JAM Software documents that it uses the MFT for local NTFS and has a file-system scan path when MFT access is unavailable. [JAM Software features](https://www.jam-software.com/treesize/features.shtml)

JAM documents separate measures for file size, allocated space, count, and share of the parent. It also documents scan cancellation retaining previously collected data. The folder outline, details table, and proportional distribution chart in DiskCanopy implement these workflows in an independent Fluent 2 layout. [TreeSize Free View tab](https://manuals.jam-software.com/treesize_free/EN/view.html) · [TreeSize Free Home tab](https://manuals.jam-software.com/treesize_free/EN/home.html)

On the local NTFS comparison fixture, TreeSize showed three files and 160.0 KB allocated. It put the 128 KB `Alpha` and 32 KB `Beta` directories in separate chart branches. DiskCanopy reported 163,843 logical bytes, 163,848 allocated bytes, and the same three files. The TreeSize screen rounds the allocated size. This comparison establishes the visible roll-up for those inputs. REA runtime tracing was unavailable in this setup.

## DiskCanopy scan contract

- Open folders read-only and read up to one 64 KiB buffer of metadata per Windows query. `GetFileInformationByHandleEx` returns `EndOfFile` and `AllocationSize` together. [DiskScan](../DiskScan.cs) starts two to eight readers, based on the processor count. Each reader reuses a pooled buffer and owns the child list for one directory at a time. After all readers finish, the scanner aggregates children into their parents in reverse dequeue order. The query uses `FileFullDirectoryInfo`, which leaves out 8.3 names. The same record supplies the last write time, so the 3D view needs no extra file access. A folder takes the newest time inside it. [Microsoft FILE_FULL_DIR_INFO](https://learn.microsoft.com/windows/win32/api/winbase/ns-winbase-file_full_dir_info)
- Size is the sum of reported file lengths. Allocated size is the sum of reported file allocations. Folder counts exclude the selected root. The folder report omits filesystem metadata, alternate data streams and the physical savings of deduplication. Each hard-link name is counted. A system tool can report different physical usage. [JAM Software knowledge base](https://knowledgebase.jam-software.com/treesize_free/)
- Directory and file reparse entries are skipped and counted. A selected root that is itself a reparse point is rejected. A concurrent rename or write may affect results because the scan is live. The app reports unreadable directories and shows partial results if cancelled.
- Every scanned file and directory is represented in the scan result. The number of UI widgets is bounded by the visible rows and overscan. DiskCanopy uses the directory-query route for all scans. Whole-volume MFT scanning and shell extensions are outside this version's scope.
- The scanner never writes. Deletion is a separate user action in [WindowsShell](../WindowsShell.cs), described below.

## Live preview

The window asks for updates while the CLI reads the final result only. [ScanPreview](../ScanPreview.cs) counts deltas as each reader completes a batch of 512 entries or finishes a folder. It keeps up to 192 individual folders and 64 files at the root, then up to 16 folders and eight files under each of those folders. Extra entries contribute to grouped totals and deeper entries to their visible ancestors. The preview limits do not restrict the final tree.

The scanner sends detached snapshots about 200 ms apart when there is new data. [The dashboard](../DiskDashboard.Scan.cs) consumes the newest snapshot and shows a delay after two seconds without an update. The full tree becomes available once the workers stop and the reverse roll-up finishes. [Preview checks](../tests/DiskCanopy.Checks/PreviewChecks.cs) compare the last snapshot with final totals and exercise groups that exceed both limits.

## Recycle Bin

`IFileOperation` moves one item at a time. In a test on Windows 11, Windows cleared `TSF_DELETE_RECYCLE_IF_POSSIBLE` for a WSL path and for folders above the bin's limit, and the progress sink refused them. It kept the flag for a single file above the limit and then deleted that file permanently. For this reason [WindowsShell](../WindowsShell.cs) compares the item's logical size with the volume's `MaxCapacity` before it calls Windows. It also sets `FOF_WANTNUKEWARNING`, which makes Windows ask before any permanent deletion. When the bin cannot hold the item, the app asks for confirmation and only then calls `WindowsShell.DeletePermanently`. [The checks](../tests/DiskCanopy.Checks/ShellChecks.cs) cover both with sparse files that take no disk space.

## Local scan comparison

This historical comparison predates the v0.4 live preview. It covers two DiskCanopy builds scanning the same development folder on Windows. It uses the elapsed time reported by `--scan` with the filesystem cache warm. The timer includes discovery and roll-up and stops before JSON serialization. The order was parallel, earlier, earlier, parallel, parallel, earlier.

| Scanner | Three readings in milliseconds | Median |
| --- | --- | ---: |
| Earlier single reader | 2480, 2506, 2600 | 2506 ms |
| Parallel readers | 903, 853, 798 | 853 ms |

All six scans counted 827,320 files, 79,298 subfolders, 107,388,452,304 logical bytes, 108,613,634,824 allocated bytes and 75 skipped links, with no read errors. The median ratio was 2.94 on this input. Cold starts, network shares and other disks can differ. TreeSize did not participate in the timing comparison.

A later comparison covers two NativeAOT builds with eight readers on two NVMe drives with a warm cache. The builds alternated. The newer one leaves out 8.3 names and collects garbage on up to eight heaps.

| Drive | Files | Earlier build | Newer build |
| --- | ---: | ---: | ---: |
| System drive | 1.23 million | 12037, 9006 ms | 5521, 4682 ms |
| Development drive | 5.95 million | 9710, 7663 ms | 5749, 6505 ms |

In a test build on the system drive, leaving out 8.3 names cut the time by about 40%. On the development drive, the multi-heap collector cut pauses from about 2.3 s to 0.3 s. More than eight readers, opening relative to a parent handle and opening by file ID gave no consistent gain. Opening by file ID also missed folders.

To compare builds, run each DLL with [the same CLI command](../README.md#build-on-windows) on a stable folder. Check the counts, byte totals, skipped links, errors and cancellation flag before comparing `Milliseconds`. The [small fixture](../tests/Test-Scan.ps1) tests correctness separately from throughput.
