using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Microsoft.Win32;

namespace DiskCanopy;

internal static partial class WindowsShell
{
    internal static void Reveal(string path, bool isDirectory)
    {
        if (!(isDirectory ? Directory.Exists(path) : File.Exists(path)))
            throw new IOException("The item is no longer there. Scan again to refresh the list.");
        // Explorer reads its own command line. A quoted drive root would end in an escaped quote.
        var target = Path.GetPathRoot(path) == path ? path : $"\"{path}\"";
        using var _ = Process.Start(new ProcessStartInfo(
            Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
            isDirectory ? target : "/select," + target));
    }

    /// <summary>Moves one item to the Recycle Bin. Throws <see cref="NotRecyclableException"/> instead of deleting it permanently.</summary>
    internal static void Recycle(string path) => RunOnShellThread(() => Delete(path, permanently: false));

    /// <summary>Deletes one item without the Recycle Bin. Call only after the user confirms this item.</summary>
    internal static void DeletePermanently(string path) => RunOnShellThread(() => Delete(path, permanently: true));

    private static void RunOnShellThread(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is NotRecyclableException refused) throw refused;
        if (failure != null) throw new IOException(failure.Message, failure);
    }

    private static void Delete(string path, bool permanently)
    {
        var itemId = typeof(IShellItem).GUID;
        Check(SHCreateItemFromParsingName(path, 0, in itemId, out var item));
        // The shell can normalize names such as "report." to a different existing item.
        Check(item.GetDisplayName(FileSystemPath, out var resolved));
        if (!string.Equals(resolved, path, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Windows cannot delete an item with this name.");

        // Windows reports an oversized file as recyclable, then deletes it permanently.
        if (!permanently && BinCapacity(path) is { } capacity && Size(path) >= capacity)
            throw new NotRecyclableException(capacity == 0 ? "The Recycle Bin is turned off for this drive."
                : "This item is larger than the Recycle Bin allows.");

        var operationClass = new Guid("3ad05575-8857-4850-9277-11b85bdb8e09");
        var operationId = typeof(IFileOperation).GUID;
        Check(CoCreateInstance(in operationClass, 0, 1, in operationId, out var operation));
        var sink = new DeleteSink(permanently);
        uint flags = Silent | NoConfirmation | NoConfirmMakeDirectory | NoErrorUi | EarlyFailure;
        if (!permanently) flags |= AllowUndo | WarnBeforePermanentDelete | RecycleOnDelete | AddUndoRecord;
        Check(operation.SetOperationFlags(flags));
        using (var process = Process.GetCurrentProcess())
            Check(operation.SetOwnerWindow(process.MainWindowHandle));
        Check(operation.DeleteItem(item, sink));
        int result = operation.PerformOperations();
        if (sink.Refused)
            throw new NotRecyclableException("Windows cannot put this item in the Recycle Bin.");
        Check(sink.Result);
        Check(result);
        Check(operation.GetAnyOperationsAborted(out int aborted));
        if (aborted != 0 || !sink.Completed || Path.Exists(path))
            throw new IOException("Windows did not finish. Scan again to check the item.");
    }

    private static void Check(int result)
    {
        if (result >= 0) return;
        throw new IOException((uint)result switch
        {
            0x80270021 => "Access is denied.",
            0x80270027 => "Another program is using this item.",
            _ => new Win32Exception(result).Message
        });
    }

    private static long Size(string path) => Directory.Exists(path)
        ? DiskScan.Run(path, CancellationToken.None).Root.LogicalBytes : new FileInfo(path).Length;

    /// <summary>Returns the per-user limit of the volume's Recycle Bin, or null when Windows has no local volume for it.</summary>
    internal static long? BinCapacity(string path)
    {
        var mount = new char[path.Length + 2];
        var volume = new char[64];
        if (GetVolumePathNameW(path, mount, (uint)mount.Length) == 0) throw new Win32Exception();
        if (GetVolumeNameForVolumeMountPointW(mount, volume, (uint)volume.Length) == 0) return null;
        var name = new string(volume.AsSpan(0, volume.AsSpan().IndexOf('\0')));
        var id = name[name.IndexOf('{')..(name.IndexOf('}') + 1)];
        using var settings = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + id);
        if (settings?.GetValue("NukeOnDelete") is int and not 0) return 0;
        // Until Windows records a limit, assume a share below its default.
        if (settings?.GetValue("MaxCapacity") is int megabytes) return (long)(uint)megabytes << 20;
        if (GetDiskFreeSpaceExW(mount, out _, out long total, out _) == 0) throw new Win32Exception();
        return total / 20;
    }

    private const uint FileSystemPath = 0x80058000;
    private const uint Silent = 0x4, NoConfirmation = 0x10, AllowUndo = 0x40, NoConfirmMakeDirectory = 0x200,
        NoErrorUi = 0x400, WarnBeforePermanentDelete = 0x4000,
        RecycleOnDelete = 0x80000, EarlyFailure = 0x100000, AddUndoRecord = 0x20000000;

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string path, nint context, in Guid id, out IShellItem item);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial int GetVolumePathNameW(string path, [Out] char[] mount, uint length);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial int GetVolumeNameForVolumeMountPointW([In] char[] mount, [Out] char[] volume, uint length);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial int GetDiskFreeSpaceExW([In] char[] mount, out long available, out long total, out long free);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid type, nint outer, uint context, in Guid id, out IFileOperation operation);
}

/// <summary>The item is still in place because the Recycle Bin cannot hold it.</summary>
internal sealed class NotRecyclableException(string message) : IOException(message);

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
internal partial interface IShellItem
{
    [PreserveSig] int BindToHandler(nint context, in Guid handler, in Guid id, out nint result);
    [PreserveSig] int GetParent(out nint parent);
    [PreserveSig] int GetDisplayName(uint form, out string name);
}

// Declared in vtable order up to the last method in use.
[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
internal partial interface IFileOperation
{
    [PreserveSig] int Advise(nint sink, out uint cookie);
    [PreserveSig] int Unadvise(uint cookie);
    [PreserveSig] int SetOperationFlags(uint flags);
    [PreserveSig] int SetProgressMessage(string message);
    [PreserveSig] int SetProgressDialog(nint dialog);
    [PreserveSig] int SetProperties(nint properties);
    [PreserveSig] int SetOwnerWindow(nint owner);
    [PreserveSig] int ApplyPropertiesToItem(nint item);
    [PreserveSig] int ApplyPropertiesToItems(nint items);
    [PreserveSig] int RenameItem(nint item, string name, nint sink);
    [PreserveSig] int RenameItems(nint items, string name);
    [PreserveSig] int MoveItem(nint item, nint destination, string? name, nint sink);
    [PreserveSig] int MoveItems(nint items, nint destination);
    [PreserveSig] int CopyItem(nint item, nint destination, string? name, nint sink);
    [PreserveSig] int CopyItems(nint items, nint destination);
    [PreserveSig] int DeleteItem(IShellItem item, IFileOperationProgressSink sink);
    [PreserveSig] int DeleteItems(nint items);
    [PreserveSig] int NewItem(nint destination, uint attributes, string name, string? template, nint sink);
    [PreserveSig] int PerformOperations();
    [PreserveSig] int GetAnyOperationsAborted(out int aborted);
}

[GeneratedComInterface]
[Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")]
internal partial interface IFileOperationProgressSink
{
    [PreserveSig] int StartOperations();
    [PreserveSig] int FinishOperations(int result);
    [PreserveSig] int PreRenameItem(uint flags, nint item, nint name);
    [PreserveSig] int PostRenameItem(uint flags, nint item, nint name, int result, nint created);
    [PreserveSig] int PreMoveItem(uint flags, nint item, nint destination, nint name);
    [PreserveSig] int PostMoveItem(uint flags, nint item, nint destination, nint name, int result, nint created);
    [PreserveSig] int PreCopyItem(uint flags, nint item, nint destination, nint name);
    [PreserveSig] int PostCopyItem(uint flags, nint item, nint destination, nint name, int result, nint created);
    [PreserveSig] int PreDeleteItem(uint flags, nint item);
    [PreserveSig] int PostDeleteItem(uint flags, nint item, int result, nint created);
    [PreserveSig] int PreNewItem(uint flags, nint destination, nint name);
    [PreserveSig] int PostNewItem(uint flags, nint destination, nint name, nint template, uint attributes, int result, nint created);
    [PreserveSig] int UpdateProgress(uint total, uint done);
    [PreserveSig] int ResetTimer();
    [PreserveSig] int PauseTimer();
    [PreserveSig] int ResumeTimer();
}

[GeneratedComClass]
internal sealed partial class DeleteSink(bool permanently) : IFileOperationProgressSink
{
    private const uint RecycleIfPossible = 0x80;
    private const int Abort = unchecked((int)0x80004004);
    internal bool Refused { get; private set; }
    internal bool Completed { get; private set; }
    internal int Result { get; private set; }

    // Windows clears this flag for an item that it would delete permanently.
    public int PreDeleteItem(uint flags, nint item)
    {
        if (permanently || (flags & RecycleIfPossible) != 0) return 0;
        Refused = true;
        return Abort;
    }

    public int PostDeleteItem(uint flags, nint item, int result, nint created)
    {
        if (result < 0) Result = result;
        else Completed = permanently || created != 0;
        return 0;
    }

    public int StartOperations() => 0;
    public int FinishOperations(int result) => 0;
    public int PreRenameItem(uint flags, nint item, nint name) => 0;
    public int PostRenameItem(uint flags, nint item, nint name, int result, nint created) => 0;
    public int PreMoveItem(uint flags, nint item, nint destination, nint name) => 0;
    public int PostMoveItem(uint flags, nint item, nint destination, nint name, int result, nint created) => 0;
    public int PreCopyItem(uint flags, nint item, nint destination, nint name) => 0;
    public int PostCopyItem(uint flags, nint item, nint destination, nint name, int result, nint created) => 0;
    public int PreNewItem(uint flags, nint destination, nint name) => 0;
    public int PostNewItem(uint flags, nint destination, nint name, nint template, uint attributes, int result, nint created) => 0;
    public int UpdateProgress(uint total, uint done) => 0;
    public int ResetTimer() => 0;
    public int PauseTimer() => 0;
    public int ResumeTimer() => 0;
}
