using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DiskCanopy;

internal static partial class WindowsDirectory
{
    private const uint FileListDirectory = 1;
    private const uint ShareAll = 7;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint OpenReparsePoint = 0x00200000;
    // Unlike FileIdBothDirectoryInfo, this class does not look up an 8.3 name for each entry.
    private const int FileFullDirectoryInfo = 14;
    private const int FileAttributeTagInfo = 9;
    private const int ErrorNoMoreFiles = 18;

    // Offsets of the Win32 FILE_FULL_DIR_INFO fields from the fixed-size header.
    private const int LastWriteOffset = 24;
    private const int LogicalOffset = 40;
    private const int AllocatedOffset = 48;
    private const int AttributesOffset = 56;
    private const int NameLengthOffset = 60;
    private const int NameOffset = 68;

    internal static unsafe void Read(string path, byte[] buffer, CancellationToken stop,
        Action<string, FileAttributes, long, long, long> accept)
    {
        var nativePath = path.StartsWith(@"\\", StringComparison.Ordinal)
            ? @"\\?\UNC\" + path[2..]
            : @"\\?\" + path;
        using var handle = CreateFileW(nativePath, FileListDirectory, ShareAll, 0, OpenExisting,
            BackupSemantics | OpenReparsePoint, 0);
        if (handle.IsInvalid)
            throw ReadError(Marshal.GetLastPInvokeError());

        var attributeTag = 0UL;
        if (GetFileInformationByHandleEx(handle, FileAttributeTagInfo, &attributeTag, sizeof(ulong)) == 0)
            throw ReadError(Marshal.GetLastPInvokeError());

        if (((FileAttributes)attributeTag & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Reparse-point directories are excluded.");

        fixed (byte* raw = buffer)
        {
            while (!stop.IsCancellationRequested)
            {
                if (GetFileInformationByHandleEx(handle, FileFullDirectoryInfo, raw, (uint)buffer.Length) == 0)
                {
                    var error = Marshal.GetLastPInvokeError();
                    if (error == ErrorNoMoreFiles)
                        return;
                    throw ReadError(error);
                }

                ReadBatch(buffer, stop, accept);
            }
        }
    }

    private static void ReadBatch(ReadOnlySpan<byte> batch, CancellationToken stop,
        Action<string, FileAttributes, long, long, long> accept)
    {
        while (!stop.IsCancellationRequested)
        {
            if (batch.Length < NameOffset)
                throw InvalidRecord();
            var next = BinaryPrimitives.ReadInt32LittleEndian(batch);
            var nameLength = BinaryPrimitives.ReadInt32LittleEndian(batch[NameLengthOffset..]);
            var recordLength = next == 0 ? batch.Length : next;
            if (recordLength < NameOffset || recordLength > batch.Length ||
                (next != 0 && (next & 7) != 0) ||
                nameLength <= 0 || (nameLength & 1) != 0 || nameLength > recordLength - NameOffset)
                throw InvalidRecord();

            var name = MemoryMarshal.Cast<byte, char>(batch.Slice(NameOffset, nameLength));
            if (!name.SequenceEqual(".") && !name.SequenceEqual(".."))
            {
                var attributes = (FileAttributes)BinaryPrimitives.ReadUInt32LittleEndian(batch[AttributesOffset..]);
                var logical = BinaryPrimitives.ReadInt64LittleEndian(batch[LogicalOffset..]);
                var allocated = BinaryPrimitives.ReadInt64LittleEndian(batch[AllocatedOffset..]);
                var modified = BinaryPrimitives.ReadInt64LittleEndian(batch[LastWriteOffset..]);
                accept(new string(name), attributes, Math.Max(0, logical), Math.Max(0, allocated), Math.Max(0, modified));
            }

            if (next == 0)
                return;
            batch = batch[next..];
        }
    }

    private static IOException InvalidRecord() => new("Windows returned a malformed directory record.");
    private static IOException ReadError(int error) => new(new Win32Exception(error).Message);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFileW(string path, uint access, uint share, nint security,
        uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static unsafe partial int GetFileInformationByHandleEx(SafeFileHandle handle, int informationClass,
        void* buffer, uint bufferSize);
}
