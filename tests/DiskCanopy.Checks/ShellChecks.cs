using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using DiskCanopy;

// Uses only files created here and removes only their own Recycle Bin records.
internal static class ShellChecks
{
    public static void Run(Action<bool, string> check)
    {
        var sink = new DeleteSink(permanently: false);
        check(sink.PreDeleteItem(0, 0) < 0 && sink.Refused && !sink.Completed,
            "An item that Windows would delete permanently is refused");

        var folder = Directory.CreateDirectory(Path.GetFullPath("artifacts/recycle-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var file = Path.Join(folder, "한글 file.txt");
            File.WriteAllText(file, "recycle me");
            var tree = Directory.CreateDirectory(Path.Join(folder, "tree", "nested")).Parent!.FullName;
            File.WriteAllText(Path.Join(tree, "nested", "data.txt"), "nested");
            foreach (var path in new[] { file, tree })
            {
                WindowsShell.Recycle(path);
                var records = Records(path);
                check(!Path.Exists(path) && records.Length == 1 && Path.Exists(Stored(records[0])),
                    $"{(path == file ? "File" : "Folder")} moves to the Recycle Bin with its original path");
                foreach (var record in records)
                {
                    var stored = Stored(record);
                    if (Directory.Exists(stored)) Directory.Delete(stored, true); else File.Delete(stored);
                    File.Delete(record);
                }
            }

            // A sparse file has a length but takes no disk space. Never pass one to Windows without the size check.
            var oversized = Path.Join(folder, "oversized.bin");
            File.WriteAllBytes(oversized, []);
            using (var mark = Process.Start(new ProcessStartInfo("fsutil", $"sparse setflag \"{oversized}\"") { RedirectStandardOutput = true })!)
                mark.WaitForExit();
            if (!File.GetAttributes(oversized).HasFlag(FileAttributes.SparseFile))
                throw new InvalidOperationException("The oversized file check needs an NTFS volume.");
            var capacity = WindowsShell.BinCapacity(oversized) ?? throw new InvalidOperationException("No local Recycle Bin.");
            using (var stream = File.OpenWrite(oversized)) stream.SetLength(capacity);
            check(Fails(oversized) && File.Exists(oversized), "A file as large as the Recycle Bin limit stays in place");
            var large = Directory.CreateDirectory(Path.Join(folder, "large")).FullName;
            File.Move(oversized, Path.Join(large, "oversized.bin"));
            check(Fails(large) && File.Exists(Path.Join(large, "oversized.bin")), "A folder above the Recycle Bin limit stays in place");
            check(Offers(large), "An item too large for the Recycle Bin can be offered for permanent deletion");

            // Deleting a folder must not follow a link out of it.
            var outside = Directory.CreateDirectory(Path.Join(folder, "outside")).FullName;
            File.WriteAllText(Path.Join(outside, "keep.txt"), "keep");
            using (var link = Process.Start(new ProcessStartInfo("cmd", $"/c mklink /J \"{Path.Join(large, "link")}\" \"{outside}\"") { RedirectStandardOutput = true })!)
                link.WaitForExit();
            if (!Directory.Exists(Path.Join(large, "link"))) throw new InvalidOperationException("The junction was not created.");
            var fixedFile = Path.Join(large, "read-only.txt");
            File.WriteAllText(fixedFile, "read-only");
            File.SetAttributes(fixedFile, FileAttributes.ReadOnly);
            WindowsShell.DeletePermanently(large);
            check(!Path.Exists(large) && Records(large).Length == 0 && File.Exists(Path.Join(outside, "keep.txt")),
                "Confirmed deletion removes the folder without a bin record and keeps the target of a link");

            var plain = Path.Join(folder, "report");
            File.WriteAllText(plain, "keep");
            check(Fails(plain + ".") && File.Exists(plain), "A name that Windows normalizes never recycles a different file");
            check(Fails(Path.Join(folder, "missing")), "A missing item reports an error");
            using (File.Open(plain, FileMode.Open, FileAccess.Read, FileShare.None))
                check(Fails(plain) && !Offers(plain) && Fails(plain, permanently: true) && File.Exists(plain),
                    "A file in use stays in place and reports an error");
        }
        finally { Directory.Delete(folder, true); }
    }

    private static bool Offers(string path)
    {
        try { WindowsShell.Recycle(path); return false; }
        catch (NotRecyclableException) { return true; }
        catch (IOException) { return false; }
    }

    private static bool Fails(string path, bool permanently = false)
    {
        try
        {
            if (permanently) WindowsShell.DeletePermanently(path); else WindowsShell.Recycle(path);
            return false;
        }
        catch (IOException error) { Console.WriteLine("     " + error.Message.ReplaceLineEndings(" ")); return true; }
    }

    private static string Stored(string record) => Path.Join(Path.GetDirectoryName(record), "$R" + Path.GetFileName(record)[2..]);

    private static string[] Records(string path)
    {
        using var user = WindowsIdentity.GetCurrent();
        var bin = Path.Join(Path.GetPathRoot(path), "$Recycle.Bin", user.User!.Value);
        return Directory.GetFiles(bin, "$I*").Where(record =>
            new FileInfo(record).LastWriteTimeUtc > DateTime.UtcNow.AddMinutes(-5) &&
            Encoding.Unicode.GetString(File.ReadAllBytes(record)).Contains(path, StringComparison.OrdinalIgnoreCase)).ToArray();
    }
}
