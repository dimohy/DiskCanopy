using System.Buffers;
using System.Diagnostics;

namespace DiskCanopy;

internal sealed class DiskEntry(long id, string name, DiskEntry? parent, bool isDirectory)
{
    public long Id { get; } = id;
    public string Name { get; } = name;
    public DiskEntry? Parent { get; } = parent;
    public List<DiskEntry>? Children { get; } = isDirectory ? [] : null;
    public long LogicalBytes { get; set; }
    public long AllocatedBytes { get; set; }
    public long FileCount { get; set; } = isDirectory ? 0 : 1;
    public long FolderCount { get; set; }
    public bool IsDirectory => Children is not null;

    public string FullPath
    {
        get
        {
            if (Parent is null)
                return Name;
            var segments = new Stack<string>();
            var node = this;
            while (node.Parent is { } parent)
            {
                segments.Push(node.Name);
                node = parent;
            }
            return Path.Join(node.Name, Path.Join(segments.ToArray()));
        }
    }
}

internal readonly record struct ScanProgress(long Files, long Folders, long Bytes, int Errors);
internal sealed record ScanIssue(string Path, string Reason);
internal sealed record ScanResult(DiskEntry Root, bool Cancelled, bool RootReadable, long SkippedLinks,
    int ErrorCount, ScanIssue[] Issues, TimeSpan Elapsed);

internal static class DiskScan
{
    internal static ScanResult Run(string path, CancellationToken stop, Action<ScanProgress>? progress = null)
    {
        var rootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (rootPath.StartsWith(@"\\.\", StringComparison.Ordinal) ||
            rootPath.StartsWith(@"\\?\", StringComparison.Ordinal))
            throw new ArgumentException("Enter a drive, UNC share, or normal folder path.");
        var start = Stopwatch.GetTimestamp();
        var root = new DiskEntry(0, rootPath, null, true);
        var pending = new Stack<(string Path, DiskEntry Entry)>();
        var directories = new List<DiskEntry>();
        var issues = new List<ScanIssue>(16);
        long skipped = 0, files = 0, folders = 0, bytes = 0, nextId = 0;
        var errors = 0;
        var rootReadable = false;
        var nextReport = TimeSpan.Zero;
        pending.Push((rootPath, root));
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            while (pending.TryPop(out var item) && !stop.IsCancellationRequested)
            {
                var (directoryPath, directory) = item;
                directories.Add(directory);
                try
                {
                    WindowsDirectory.Read(directoryPath, buffer, stop, (name, attributes, size, allocated) =>
                    {
                        if ((attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            skipped++;
                            return;
                        }

                        var isDirectory = (attributes & FileAttributes.Directory) != 0;
                        var entry = new DiskEntry(++nextId, name, directory, isDirectory);
                        directory.Children!.Add(entry);
                        if (isDirectory)
                        {
                            ++folders;
                            ++directory.FolderCount;
                            pending.Push((Path.Join(directoryPath, name), entry));
                        }
                        else
                        {
                            ++files;
                            ++directory.FileCount;
                            bytes += size;
                            directory.LogicalBytes += size;
                            directory.AllocatedBytes += allocated;
                            entry.LogicalBytes = size;
                            entry.AllocatedBytes = allocated;
                        }

                        if (progress is not null && ((files + folders) & 127) == 0)
                        {
                            var now = Stopwatch.GetElapsedTime(start);
                            if (now >= nextReport)
                            {
                                nextReport = now + TimeSpan.FromMilliseconds(80);
                                progress(new(files, folders, bytes, errors));
                            }
                        }
                    });

                    if (ReferenceEquals(root, directory))
                        rootReadable = true;
                }
                catch (IOException ex)
                {
                    errors++;
                    if (issues.Count < 16)
                        issues.Add(new(directoryPath, ex.Message));
                }
            }

            // A reverse walk publishes the subtree totals only after its children have been counted.
            for (var index = directories.Count - 1; index >= 0; index--)
            {
                var entry = directories[index];
                if (entry.Parent is not { } parent)
                    continue;
                parent.FileCount += entry.FileCount;
                parent.FolderCount += entry.FolderCount;
                parent.LogicalBytes += entry.LogicalBytes;
                parent.AllocatedBytes += entry.AllocatedBytes;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        progress?.Invoke(new(files, folders, bytes, errors));
        return new(root, stop.IsCancellationRequested, rootReadable, skipped, errors, [.. issues],
            Stopwatch.GetElapsedTime(start));
    }
}
