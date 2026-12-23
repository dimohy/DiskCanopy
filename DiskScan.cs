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
    /// <summary>Last write as a UTC FILETIME. A folder has the newest file inside it. Zero means unknown.</summary>
    public long Modified { get; set; }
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

internal sealed record ScanIssue(string Path, string Reason);
internal sealed record ScanResult(DiskEntry Root, bool Cancelled, bool RootReadable, long SkippedLinks,
    int ErrorCount, ScanIssue[] Issues, TimeSpan Elapsed);

internal static class DiskScan
{
    internal static ScanResult Run(string path, CancellationToken stop, Action<ScanProgress>? progress = null) =>
        Run(path, stop, progress, TimeSpan.FromMilliseconds(200));

    internal static ScanResult Run(string path, CancellationToken stop, Action<ScanProgress>? progress, TimeSpan reportInterval)
    {
        var rootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (rootPath.StartsWith(@"\\.\", StringComparison.Ordinal) ||
            rootPath.StartsWith(@"\\?\", StringComparison.Ordinal))
            throw new ArgumentException("Enter a drive, UNC share, or normal folder path.");
        var start = Stopwatch.GetTimestamp();
        var root = new DiskEntry(0, rootPath, null, true);
        // A single worker owns a directory's child list. Only work distribution and
        // throttled progress are shared. No locks or filesystem calls per file.
        var workers = Math.Clamp(Environment.ProcessorCount, 2, 8);
        var preview = progress == null ? null : new ScanPreview(rootPath);
        var pending = new Stack<(string Path, DiskEntry Directory, ScanPreview? Branch)>();
        pending.Push((rootPath, root, preview));
        var directories = new List<DiskEntry>();
        var issues = new List<ScanIssue>(16);
        long skipped = 0, nextId = 0;
        int errors = 0, active = 0;
        var rootReadable = false;
        var faulted = false;
        var nextReport = TimeSpan.Zero;

        void Worker()
        {
            var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
            var discovered = new List<(string Path, DiskEntry Directory)>();
            try
            {
                while (true)
                {
                    (string Path, DiskEntry Directory, ScanPreview? Branch) job;
                    lock (pending)
                    {
                        while (pending.Count == 0 && active != 0 && !faulted && !stop.IsCancellationRequested)
                            Monitor.Wait(pending);
                        if (faulted || stop.IsCancellationRequested || !pending.TryPop(out job))
                            return;
                        active++;
                        directories.Add(job.Directory);
                    }

                    var (folderPath, folder, branch) = job;
                    discovered.Clear();
                    long links = 0, id = 0;
                    ScanPreview.Counts reported = default;
                    void Publish()
                    {
                        if (branch is null) return;
                        branch.Record(folder, ref reported);
                        var elapsed = Stopwatch.GetElapsedTime(start);
                        if (elapsed < nextReport) return;
                        nextReport = elapsed + reportInterval;
                        progress!(new(preview!.Snapshot(), folderPath, errors));
                    }

                    try
                    {
                        WindowsDirectory.Read(folderPath, buffer, stop, (name, attributes, size, allocated, modified) =>
                        {
                            if ((attributes & FileAttributes.ReparsePoint) != 0)
                            {
                                links++;
                                return;
                            }

                            var isFolder = (attributes & FileAttributes.Directory) != 0;
                            if ((id & 1023) == 0)
                                id = Interlocked.Add(ref nextId, 1024) - 1024;
                            var child = new DiskEntry(++id, name, folder, isFolder);
                            folder.Children!.Add(child);
                            if (isFolder)
                            {
                                folder.FolderCount++;
                                discovered.Add((Path.Join(folderPath, name), child));
                            }
                            else
                            {
                                folder.FileCount++;
                                folder.LogicalBytes += child.LogicalBytes = size;
                                folder.AllocatedBytes += child.AllocatedBytes = allocated;
                                folder.Modified = Math.Max(folder.Modified, child.Modified = modified);
                            }
                            if (branch is not null && (folder.Children.Count & 511) == 0)
                                lock (pending) Publish();
                        });
                        if (folder == root)
                            rootReadable = true;
                    }
                    catch (IOException ex)
                    {
                        lock (pending)
                        {
                            errors++;
                            if (issues.Count < 16)
                                issues.Add(new(folderPath, ex.Message));
                        }
                    }
                    lock (pending)
                    {
                        Publish();
                        foreach (var child in discovered)
                            pending.Push((child.Path, child.Directory, branch?.ForChild(child.Directory)));
                        skipped += links;
                        active--;
                        if (discovered.Count > 0 || active == 0 || stop.IsCancellationRequested)
                            Monitor.PulseAll(pending);
                    }
                }
            }
            catch
            {
                lock (pending)
                {
                    faulted = true;
                    Monitor.PulseAll(pending);
                }
                throw;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        using var wake = stop.Register(() => { lock (pending) Monitor.PulseAll(pending); });
        // Dedicated readers avoid starving the render loop or queued thread-pool work.
        var readers = new Task[workers];
        for (int i = 0; i < readers.Length; i++)
            readers[i] = Task.Factory.StartNew(Worker, CancellationToken.None,
                TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Task.WhenAll(readers).GetAwaiter().GetResult();

        progress?.Invoke(new(preview!.Snapshot(), rootPath, errors, Finalizing: true));

        // Every parent was dequeued before its children, even on cancellation.
        for (int i = directories.Count - 1; i > 0; --i)
        {
            var entry = directories[i];
            var parent = entry.Parent!;
            parent.FileCount += entry.FileCount;
            parent.FolderCount += entry.FolderCount;
            parent.LogicalBytes += entry.LogicalBytes;
            parent.AllocatedBytes += entry.AllocatedBytes;
            parent.Modified = Math.Max(parent.Modified, entry.Modified);
        }

        return new(root, stop.IsCancellationRequested, rootReadable, skipped, errors, [.. issues],
            Stopwatch.GetElapsedTime(start));
    }
}
