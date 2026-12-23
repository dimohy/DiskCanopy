namespace DiskCanopy;

internal sealed record ScanProgress(DiskEntry Root, string LastPath, int Errors, bool Finalizing = false);

// Each job carries its nearest visible ancestor. Only the first two levels need
// a lookup table. A deeper job takes constant time regardless of path depth.
// Writers hold the scanner's work-queue lock. Readers get detached snapshots.
internal sealed class ScanPreview
{
    internal readonly record struct Counts(long Files, long Folders, long Logical, long Allocated);
    private readonly DiskEntry _entry;
    private Dictionary<long, ScanPreview>? _directories;
    private ScanPreview? _otherFolders;
    private DiskEntry? _otherFiles;

    public ScanPreview(string path) : this(new DiskEntry(0, path, null, true)) { }
    private ScanPreview(DiskEntry entry) => _entry = entry;

    public ScanPreview ForChild(DiskEntry child) =>
        _directories is null ? this : _directories.GetValueOrDefault(child.Id) ?? _otherFolders!;

    public void Record(DiskEntry folder, ref Counts reported)
    {
        if (_entry.Id == folder.Id && _entry.Parent?.Parent is null)
        {
            // Reserve space for both kinds even if a huge flat file list comes first.
            var files = reported.Files;
            var folders = reported.Folders;
            var root = _entry.Parent is null;
            for (int i = (int)(files + folders); i < folder.Children!.Count; i++)
            {
                var child = folder.Children[i];
                if (child.IsDirectory)
                {
                    if (folders++ < (root ? 192 : 16))
                    {
                        var node = Add(child.Id, child.Name, true);
                        (_directories ??= []).Add(node.Id, new ScanPreview(node));
                    }
                    else
                        _otherFolders ??= new ScanPreview(Add(-2 * _entry.Id - 1, "Other folders", true));
                }
                else
                {
                    var file = files++ < (root ? 64 : 8) ? Add(child.Id, child.Name, false)
                        : _otherFiles ??= Add(-2 * _entry.Id - 2, "Other files", false);
                    file.FileCount++;
                    file.LogicalBytes += child.LogicalBytes;
                    file.AllocatedBytes += child.AllocatedBytes;
                    file.Modified = Math.Max(file.Modified, child.Modified);
                }
            }
        }

        for (var node = _entry; node != null; node = node.Parent)
        {
            node.FileCount += folder.FileCount - reported.Files;
            node.FolderCount += folder.FolderCount - reported.Folders;
            node.LogicalBytes += folder.LogicalBytes - reported.Logical;
            node.AllocatedBytes += folder.AllocatedBytes - reported.Allocated;
            node.Modified = Math.Max(node.Modified, folder.Modified);
        }
        reported = new(folder.FileCount, folder.FolderCount, folder.LogicalBytes, folder.AllocatedBytes);
    }

    private DiskEntry Add(long id, string name, bool directory)
    {
        var child = new DiskEntry(id, name, _entry, directory) { FileCount = 0 };
        _entry.Children!.Add(child);
        return child;
    }

    public DiskEntry Snapshot() => Copy(_entry, null);

    internal static DiskEntry CopyWithRoot(DiskEntry source, string rootPath) => Copy(source, null, rootPath);

    private static DiskEntry Copy(DiskEntry source, DiskEntry? parent, string? rootPath = null)
    {
        var copy = new DiskEntry(source.Id, rootPath ?? source.Name, parent, source.IsDirectory)
        {
            FileCount = source.FileCount,
            FolderCount = source.FolderCount,
            LogicalBytes = source.LogicalBytes,
            AllocatedBytes = source.AllocatedBytes,
            Modified = source.Modified
        };
        if (source.Children is { } children)
        {
            copy.Children!.EnsureCapacity(children.Count);
            foreach (var child in children) copy.Children.Add(Copy(child, copy));
        }
        return copy;
    }
}
