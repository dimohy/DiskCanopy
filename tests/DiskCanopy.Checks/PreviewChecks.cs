using DiskCanopy;

internal static class PreviewChecks
{
    private static void Require(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }

    private static void CheckTotals(DiskEntry root)
    {
        var children = root.Children!;
        Require(children.All(x => x.Parent == root), "Snapshot has a foreign parent");
        Require(children.Sum(x => x.FileCount) == root.FileCount &&
            children.Sum(x => x.LogicalBytes) == root.LogicalBytes &&
            children.Sum(x => x.AllocatedBytes) == root.AllocatedBytes, "Preview lost or counted a batch twice");
    }

    public static (ScanProgress[] Updates, ScanResult Final) Demo(string folder)
    {
        List<ScanProgress> readings = [];
        var final = DiskScan.Run(folder, CancellationToken.None, readings.Add, TimeSpan.Zero);
        Require(readings.Count > 3 && readings[^1].Finalizing && !readings[0].Finalizing &&
            readings[0].Root.FileCount < readings[^1].Root.FileCount, "Expected distinct immutable snapshots");
        long before = 0;
        foreach (var reading in readings)
        {
            var root = reading.Root;
            CheckTotals(root);
            foreach (var branch in root.Children!.Where(c => c.IsDirectory)) CheckTotals(branch);
            Require(root.FileCount >= before && root != final.Root, "Snapshot regressed or leaked mutable data");
            before = root.FileCount;
        }
        Compare(readings[^1], final);
        return ([.. readings], final);
    }

    private static void Compare(ScanProgress last, ScanResult final)
    {
        var a = last.Root;
        var b = final.Root;
        Require(last.Finalizing && last.Errors == final.ErrorCount && a.LogicalBytes == b.LogicalBytes &&
            a.AllocatedBytes == b.AllocatedBytes && a.FileCount == b.FileCount && a.FolderCount == b.FolderCount,
            "Preview totals do not match the rolled-up tree");
        var byId = b.Children!.ToDictionary(item => item.Id);
        foreach (var item in a.Children!.Where(item => item.Id >= 0))
        {
            var real = byId[item.Id];
            Require(item != real && item.FileCount == real.FileCount && item.FolderCount == real.FolderCount &&
                item.LogicalBytes == real.LogicalBytes && item.AllocatedBytes == real.AllocatedBytes,
                "Reported branch weight changed in the final rollup");
        }
    }

    public static void Probe(string folder)
    {
        int updates = 0;
        ScanProgress? previous = null;
        var result = DiskScan.Run(folder, CancellationToken.None, frame =>
        {
            CheckTotals(frame.Root);
            Require(previous == null || previous.Root.FileCount <= frame.Root.FileCount, "File count regressed");
            if (!frame.Finalizing) updates++;
            previous = frame;
        });
        Compare(previous!, result);
        Require(updates > 1 && result.RootReadable && !result.Cancelled, "Use a larger readable folder for a live probe");
        Console.WriteLine($"PASS {updates} live updates, {result.Root.FileCount} files, {result.Root.FolderCount} folders, " +
            $"{result.Root.LogicalBytes} logical, {result.Root.AllocatedBytes} allocated, {result.ErrorCount} errors in {result.Elapsed}");
    }

    public static void CheckBatches()
    {
        var root = new DiskEntry(0, "sample", null, true);
        var preview = new ScanPreview(root.Name);
        ScanPreview.Counts counts = default;
        for (int i = 1; i <= 4096; i++)
        {
            bool folder = i % 4 == 0;
            var entry = new DiskEntry(i, $"Entry {i}", root, folder);
            root.Children!.Add(entry);
            if (folder) root.FolderCount++;
            else
            {
                root.FileCount++;
                root.LogicalBytes += entry.LogicalBytes = i;
                root.AllocatedBytes += entry.AllocatedBytes = 4096;
            }
            if (i % 512 == 0) preview.Record(root, ref counts);
        }
        var before = preview.Snapshot();
        CheckTotals(before);
        foreach (var folder in root.Children!.Where(x => x.IsDirectory))
        {
            var branch = preview.ForChild(folder);
            folder.FolderCount = 1;
            var child = new DiskEntry(4096 + folder.Id, "Deep", folder, true);
            folder.Children!.Add(child);
            ScanPreview.Counts local = default;
            branch.Record(folder, ref local);
            child.FileCount = 7;
            child.LogicalBytes = 99;
            child.AllocatedBytes = 128;
            local = default;
            branch.ForChild(child).Record(child, ref local);
        }
        var after = preview.Snapshot();
        CheckTotals(after);
        Require(before.Children!.Count == 258 && before.FileCount == 3072 && before.FolderCount == 1024 &&
            after.Children!.Count == 258 && after.Children.Count(x => x.Id < 0) == 2 &&
            after.FileCount == 3072 + 7 * 1024 && after.FolderCount == 2048 &&
            after.LogicalBytes == before.LogicalBytes + 99 * 1024 && after.AllocatedBytes == before.AllocatedBytes + 128 * 1024,
            "Overflow summaries changed a count, a weight or a previous snapshot");
        Console.WriteLine("PASS Bounded preview tracks batches, direct files, excess folders and deep descendants");
    }
}
