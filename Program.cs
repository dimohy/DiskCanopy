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
        using var output = new Utf8JsonWriter(Console.OpenStandardOutput());
        output.WriteStartObject();
        output.WriteString("Path", scan.Root.FullPath);
        WriteCounts(output, scan.Root);
        output.WriteBoolean("Cancelled", scan.Cancelled);
        output.WriteBoolean("RootReadable", scan.RootReadable);
        output.WriteNumber("SkippedLinks", scan.SkippedLinks);
        output.WriteNumber("ErrorCount", scan.ErrorCount);
        output.WriteStartArray("Issues");
        foreach (var issue in scan.Issues)
        {
            output.WriteStartObject();
            output.WriteString("Path", issue.Path);
            output.WriteString("Reason", issue.Reason);
            output.WriteEndObject();
        }
        output.WriteEndArray();
        output.WriteNumber("Milliseconds", scan.Elapsed.TotalMilliseconds);
        output.WriteStartArray("Children");
        foreach (var entry in scan.Root.Children!.OrderBy(child => child.Name, StringComparer.OrdinalIgnoreCase))
        {
            output.WriteStartObject();
            output.WriteString("Name", entry.Name);
            output.WriteBoolean("IsDirectory", entry.IsDirectory);
            WriteCounts(output, entry);
            output.WriteEndObject();
            if (output.BytesPending > 64 * 1024) output.Flush();
        }
        output.WriteEndArray();
        output.WriteEndObject();
        output.Flush();
        Console.WriteLine();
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
var options = DuxelApp.Options(dashboard.View, title: DiskDashboard.WindowTitle, width: 1400, height: 880);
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

static void WriteCounts(Utf8JsonWriter output, DiskEntry entry)
{
    output.WriteNumber("LogicalBytes", entry.LogicalBytes);
    output.WriteNumber("AllocatedBytes", entry.AllocatedBytes);
    output.WriteNumber("FileCount", entry.FileCount);
    output.WriteNumber("FolderCount", entry.FolderCount);
}
