using System.Text.Json;
using DiskCanopy;
using Duxel.App;
using Duxel.Windows.App;

if (args is ["--scan", var folder])
{
    using var stop = new CancellationTokenSource();
    Console.CancelKeyPress += (_, signal) => { signal.Cancel = true; stop.Cancel(); };
    try
    {
        var scan = DiskScan.Run(folder, stop.Token);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            Path = scan.Root.FullPath,
            scan.Root.LogicalBytes,
            scan.Root.AllocatedBytes,
            scan.Root.FileCount,
            scan.Root.FolderCount,
            scan.Cancelled,
            scan.RootReadable,
            scan.SkippedLinks,
            scan.ErrorCount,
            scan.Issues,
            Milliseconds = scan.Elapsed.TotalMilliseconds,
            Children = scan.Root.Children!.Select(entry => new
            {
                entry.Name, entry.IsDirectory, entry.LogicalBytes, entry.AllocatedBytes,
                entry.FileCount, entry.FolderCount
            }).OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
        }));
        return scan.Cancelled ? 130 : !scan.RootReadable ? 1 : scan.ErrorCount > 0 ? 2 : 0;
    }
    catch (ArgumentException ex)
    {
        Console.Error.WriteLine(ex.Message);
        return 64;
    }
}

if (args.Length > 1 || (args.Length == 1 && args[0].StartsWith("--", StringComparison.Ordinal)))
{
    Console.Error.WriteLine("DiskCanopy [folder]  |  DiskCanopy --scan <folder>");
    return 64;
}

using var dashboard = new DiskDashboard(args.FirstOrDefault());
var options = DuxelApp.Options(dashboard.View, title: "DiskCanopy", width: 1160, height: 780);
DuxelWindowsApp.Run(options with
{
    Window = options.Window with { MinWidth = 760, MinHeight = 530 },
    Debug = options.Debug with
    {
        LogStartupTimings = Environment.GetEnvironmentVariable("DISKCANOPY_TIMINGS") == "1",
        Log = Environment.GetEnvironmentVariable("DISKCANOPY_TIMINGS") == "1" ? Console.WriteLine : null
    }
});
return 0;
