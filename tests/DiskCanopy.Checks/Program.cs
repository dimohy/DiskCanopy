using System.ComponentModel;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using DiskCanopy;
using Duxel.App;
using Duxel.Core;
using Duxel.Windows.App;

if (args.Length == 0)
{
    Contracts.Run();
    return;
}

if (args is ["--probe", var folder])
{
    PreviewChecks.Probe(folder);
    return;
}

if (args is not ["--render", var file, var w, var h, ..])
    throw new ArgumentException("Use --render output.png width height [--standard] [--light|--system] [--3d [--files|--age]] [--drives] [--cycle] [--maximized] [--frame] [--sample] [--welcome|--scanning|--waiting].");

var demo = Path.GetFullPath("artifacts/demo");
bool sample = args.Contains("--sample");
if (sample && (!File.Exists(Path.Join(demo, ".diskcanopy-demo")) || args.Contains("--drives") || args.Contains("--welcome")))
    throw new ArgumentException("Public screenshots require the synthetic demo and cannot include the drive list.");
bool waiting = args.Contains("--waiting");
var clock = new PreviewClock();
// Use the actual demo totals with a neutral display path for public screenshots.
ScanResult Sample(string path, CancellationToken token, Action<ScanProgress> report)
{
    var result = DiskScan.Run(demo, token);
    return result with { Root = ScanPreview.CopyWithRoot(result.Root, path) };
}

ScanResult Hold(string path, CancellationToken token, Action<ScanProgress> report)
{
    var (updates, final) = PreviewChecks.Demo(demo);
    var snapshot = updates.Last(x => x.Root.FileCount < final.Root.FileCount && x.Root.FileCount > 0);
    if (sample)
        snapshot = snapshot with
        {
            Root = ScanPreview.CopyWithRoot(snapshot.Root, path),
            LastPath = Path.GetFullPath(Path.GetRelativePath(demo, snapshot.LastPath), path)
        };
    report(snapshot);
    if (waiting) clock.Advance(6);
    if (!token.WaitHandle.WaitOne(TimeSpan.FromSeconds(15))) throw new TimeoutException("Camera did not capture the preview.");
    return final;
}

var mode = args.Contains("--system") ? ThemeMode.System : args.Contains("--light") ? ThemeMode.Light : ThemeMode.Dark;
using var app = new DiskDashboard(args.Contains("--welcome") ? null : sample ? @"C:\Example\demo" : demo,
    !args.Contains("--standard"), args.Contains("--3d"), mode, scan: waiting || args.Contains("--scanning") ? Hold : sample ? Sample : null, clock: clock);
if (args.Contains("--files")) app.SetHeight(DiskDashboard.HeightMeasure.Files);
if (args.Contains("--age")) app.SetHeight(DiskDashboard.HeightMeasure.Age);
if (args.Contains("--drives")) app.ToggleDrives();
var cycle = args.Contains("--cycle");
var cycleStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
int requestCycle = 0;
var scene = Dux.View(ui =>
{
    if (Interlocked.Exchange(ref requestCycle, 0) != 0)
    {
        app.CycleTheme();
        cycleStarted.TrySetResult();
    }
    app.View.Render(ui);
});
var options = DuxelApp.Options(scene, DiskDashboard.WindowTitle, int.Parse(w), int.Parse(h));
var firstFrame = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
bool maximize = args.Contains("--maximized");
bool captureFrame = args.Contains("--frame");
Task? sampling = null;
Environment.SetEnvironmentVariable("DUXEL_SAMPLE_AUTO_EXIT_SECONDS", "12");
DuxelWindowsApp.Run(options with
{
    Design = ThemeCycle.Design(mode, DuxelWindowsApp.GetSystemColorScheme()),
    Window = options.Window with
    {
        IconData = AppIcon.Data,
        WindowCreated = handle => sampling = SampleOwnClient(handle)
    },
    Debug = options.Debug with
    {
        LogStartupTimings = true,
        Log = line =>
        {
            Console.WriteLine(line);
            if (line.Contains("StartupTiming[FirstFramePresented]", StringComparison.Ordinal)) firstFrame.TrySetResult();
        }
    }
});
await (sampling ?? throw new InvalidOperationException("Test window never opened."));

async Task SampleOwnClient(nint window)
{
    try
    {
        if (GetWindowThreadProcessId(window, out uint owner) == 0 || owner != Environment.ProcessId)
            throw new InvalidOperationException("The test window is not owned by this process.");
        if (maximize) ShowWindow(window, 3); // SW_MAXIMIZE on this test window only.
        await firstFrame.Task.WaitAsync(TimeSpan.FromSeconds(9)).ConfigureAwait(false);
        await Task.Delay(350).ConfigureAwait(false); // Let the compositor present the scanned scene.
        if (cycle)
        {
            Interlocked.Exchange(ref requestCycle, 1);
            DuxelApp.RequestFrame();
            await cycleStarted.Task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            await Task.Delay(55).ConfigureAwait(false);
        }
        if (maximize && !IsZoomed(window)) throw new InvalidOperationException("Window was not maximized.");
        if (!GetClientRect(window, out var client)) throw new Win32Exception();
        var bounds = client;
        if (captureFrame && !GetWindowRect(window, out bounds)) throw new Win32Exception();
        using var bitmap = new Bitmap(bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            var dc = g.GetHdc();
            try
            {
                if (!PrintWindow(window, dc, captureFrame ? 2u : 3u)) throw new Win32Exception();
            }
            finally { g.ReleaseHdc(dc); }
        }
        var colors = new HashSet<int>();
        for (int y = 0; y < bitmap.Height; y += 23)
            for (int x = 0; x < bitmap.Width; x += 23)
                colors.Add(bitmap.GetPixel(x, y).ToArgb());
        if (colors.Count < 12) throw new InvalidOperationException("Capture is blank or incomplete.");
        bitmap.Save(file, ImageFormat.Png);
        Console.WriteLine($"Client: {client.Right} x {client.Bottom}, captured {bitmap.Width} x {bitmap.Height}");
    }
    finally { DuxelApp.PrimarySession.Exit(); }
}

[DllImport("user32.dll", SetLastError = true)] static extern bool PrintWindow(nint window, nint dc, uint flags);
[DllImport("user32.dll", SetLastError = true)] static extern bool GetClientRect(nint window, out Bounds bounds);
[DllImport("user32.dll")] static extern bool ShowWindow(nint window, int mode);
[DllImport("user32.dll")] static extern bool IsZoomed(nint window);
[DllImport("user32.dll", SetLastError = true)] static extern bool GetWindowRect(nint window, out Bounds bounds);
[DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint id);

[StructLayout(LayoutKind.Sequential)]
internal struct Bounds { public int Left, Top, Right, Bottom; }

internal sealed class PreviewClock : TimeProvider
{
    private long _timestamp;
    public override long GetTimestamp() => Interlocked.Read(ref _timestamp);
    public void Advance(int seconds) => Interlocked.Add(ref _timestamp, TimestampFrequency * seconds);
}
