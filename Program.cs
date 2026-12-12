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

bool standard = args.Contains("--standard");
bool spatial = args.Contains("--3d");
bool light = args.Contains("--light");
bool dark = args.Contains("--dark");
bool system = args.Contains("--system");
var remaining = args.Where(a => a is not ("--standard" or "--3d" or "--light" or "--dark" or "--system")).ToArray();
if ((light && dark) || (system && (light || dark)) || remaining.Length > 1 || remaining.FirstOrDefault()?.StartsWith("--", StringComparison.Ordinal) == true)
{
    Console.Error.WriteLine("DiskCanopy [folder] [--standard] [--3d] [--dark|--light|--system]  |  DiskCanopy --scan <folder>");
    return 64;
}

var mode = dark ? ThemeMode.Dark : light ? ThemeMode.Light : ThemeMode.System;
using var dashboard = new DiskDashboard(remaining.FirstOrDefault(), !standard, spatial, mode);
var options = DuxelApp.Options(dashboard.View, title: "DiskCanopy", width: 1400, height: 880);
DuxelWindowsApp.Run(options with
{
    Design = ThemeCycle.Design(mode, DuxelWindowsApp.GetSystemColorScheme()),
    Window = options.Window with { IconData = AppIcon.Data, MinWidth = 930, MinHeight = 680 },
    Debug = options.Debug with
    {
        LogStartupTimings = Environment.GetEnvironmentVariable("DISKCANOPY_TIMINGS") == "1",
        Log = Environment.GetEnvironmentVariable("DISKCANOPY_TIMINGS") == "1" ? Console.WriteLine : null
    }
});
return 0;
