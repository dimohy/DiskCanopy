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

if (args is not ["--render", var file, var w, var h, ..])
    throw new ArgumentException("Use --render output.png width height [--standard] [--light|--system] [--3d] [--drives] [--cycle] [--maximized] [--frame] [--welcome].");

var mode = args.Contains("--system") ? ThemeMode.System : args.Contains("--light") ? ThemeMode.Light : ThemeMode.Dark;
using var app = new DiskDashboard(args.Contains("--welcome") ? null : Path.GetFullPath("artifacts/demo"),
    !args.Contains("--standard"), args.Contains("--3d"), mode);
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
var options = DuxelApp.Options(scene, "DiskCanopy", int.Parse(w), int.Parse(h));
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
