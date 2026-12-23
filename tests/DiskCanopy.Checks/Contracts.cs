using System.Diagnostics;
using DiskCanopy;
using Duxel.App;
using Duxel.Core;
using Duxel.Fluent2;
using Duxel.Platform.Windows;

internal static class Contracts
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
        Console.WriteLine($"PASS {message}");
    }

    public static void Run()
    {
        var demo = Path.GetFullPath("artifacts/demo");
        if (!File.Exists(Path.Join(demo, ".diskcanopy-demo")))
            throw new InvalidOperationException("Run tests/New-Demo.ps1 first.");
        var product = FileVersionInfo.GetVersionInfo(typeof(DiskDashboard).Assembly.Location).ProductVersion!;
        Check(DiskDashboard.WindowTitle == "DiskCanopy v" + product.Split('+')[0] &&
            !DiskDashboard.Credit.Contains(DiskDashboard.VersionLabel),
            "The app displays its build version without the source commit suffix");
        CheckMap();
        CheckCamera();
        CheckColumns();
        ShellChecks.Run(Check);
        PreviewChecks.CheckBatches();
        var (snapshots, finished) = PreviewChecks.Demo(demo);
        Console.WriteLine($"PASS {snapshots.Length} demo snapshots preserve counts, bytes and per-folder weights");
        Check(DiskDashboard.UsageShare(4225, 8359) is > .505 and < .506 &&
            DiskDashboard.UsageShare(1, 2) == .5 && DiskDashboard.UsageShare(0, 0) == 0 &&
            DiskDashboard.UsageShare(12, 12) == 1, "Usage fills match the share of each row without a minimum bar");
        using var stop = new CancellationTokenSource();
        var partial = DiskScan.Run(demo, stop.Token, _ => stop.Cancel());
        Check(partial.Cancelled && partial.RootReadable && partial.Root.FolderCount > 0 &&
            partial.Root.LogicalBytes == partial.Root.Children!.Sum(e => e.LogicalBytes), "Cancellation keeps completed work");

        using var context = new UiContext(new(1, 1, UiTextureFormat.Rgba8Unorm, [255, 255, 255, 255]), new(1), new(2));
        UiImageTexture.ImageDecoder = WindowsUiImageDecoder.Shared;
        context.SetDesign(Fluent2Theme.Dark);
        var font = new DuxelFontOptions();
        context.SetPlatformTextBackend(WindowsPlatformTextBackend.Instance);
        context.SetDirectTextEnabled(true);
        context.SetDirectTextPrimaryFontPath(font.PrimaryFontPath);
        context.SetDirectTextSecondaryFontPath(font.SecondaryFontPath);
        context.SetDirectTextBaseFontSize(font.FontSize);
        context.SetTypographyFonts(font.Typography);
        using var tree = new UiAccessibilityTree();
        context.SetAccessibilityTree(tree);
        int reads = 0;
        IReadOnlyList<DiskDashboard.Volume> Drives()
        {
            int generation = Interlocked.Increment(ref reads);
            return
            [
                new(Path.Join(demo, "Alpha"), "D:  Alpha", "1 GiB free of 2 GiB", .5),
                new(Path.Join(demo, "Beta"), "E:  Beta", "2 GiB free of 3 GiB", .333),
                new("missing", generation == 1 ? "F:  Offline" : "F:  Refreshed", "Unavailable", null, false)
            ];
        }
        var clock = new PreviewClock();
        using var next = new AutoResetEvent(false);
        using var ready = new AutoResetEvent(false);
        int pauseNext = 0;
        using var reading = new ManualResetEventSlim();
        ScanResult Scan(string folder, CancellationToken cancel, Action<ScanProgress> report)
        {
            int pause = Interlocked.Exchange(ref pauseNext, 0);
            if (pause == 2)
            {
                foreach (var frame in new[] { snapshots[0], snapshots.Last(x => x.Root.FileCount < finished.Root.FileCount), snapshots[^1] })
                {
                    report(frame);
                    ready.Set();
                    int input = WaitHandle.WaitAny([next, cancel.WaitHandle], TimeSpan.FromSeconds(8));
                    if (input == WaitHandle.WaitTimeout) throw new TimeoutException("No preview reader.");
                    if (input == 1) return finished with { Cancelled = true };
                }
                return finished;
            }
            if (pause == 1)
            {
                reading.Set();
                if (!cancel.WaitHandle.WaitOne(TimeSpan.FromSeconds(8)))
                    throw new TimeoutException("Switching drives did not cancel the previous scan.");
            }
            return DiskScan.Run(folder, cancel, report);
        }
        var revealed = new List<(string Path, bool Directory)>();
        var recycled = new List<string>();
        var deleted = new List<string>();
        string? refusal = null;
        bool tooLarge = false;
        using var allowRecycle = new ManualResetEventSlim(true);
        using var app = new DiskDashboard(demo, readDrives: Drives, scan: Scan, clock: clock,
            reveal: (path, directory) => revealed.Add((path, directory)), recycle: path =>
            {
                if (refusal != null) throw new IOException(refusal);
                if (tooLarge) throw new NotRecyclableException("Too large.");
                if (!allowRecycle.Wait(TimeSpan.FromSeconds(8))) throw new TimeoutException("Recycle was not released.");
                recycled.Add(path);
            }, delete: deleted.Add);
        var screen = Dux.Screen(app.View);
        var idle = new UiInputState(new(-100, -100), false, false, false, false, false, false, 0, 0, [], [], default, default);
        float width = 1400, height = 880, scale = 1;
        var systemTheme = UiSystemColorScheme.Dark;
        void Frame(UiInputState? input = null)
        {
            context.NewFrame(new(1f / 60, new(width, height), new(scale, scale)) { SystemColorScheme = systemTheme }, input ?? idle,
                new(0, 0, width, height), UiTextSettings.Default);
            context.Render(screen);
            using var data = context.GetDrawData();
        }
        UiAccessibilityElement Find(string label)
        {
            UiAccessibilityElement? Search(string? id)
            {
                while (id != null && tree.TryGet(id, out var item))
                {
                    if (item.Node.Name == label) return item;
                    if (Search(item.FirstChild) is { } match) return match;
                    id = item.Next;
                }
                return null;
            }
            return Search(tree.Root.First) ?? throw new InvalidOperationException("Missing accessible control " + label);
        }
        static UiVector2 Center(UiRect r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);
        void Key(UiKey key, KeyModifiers modifiers = default)
        {
            Frame(idle with { KeyEvents = [new(key, true, modifiers)], Modifiers = modifiers });
            Frame(idle with { KeyEvents = [new(key, false, modifiers)], Modifiers = modifiers });
            Frame();
        }
        void Move(UiVector2 start, float x, float y)
        {
            Frame(idle with { MousePosition = start });
            Frame(idle with { MousePosition = start, LeftMouseDown = true, LeftMousePressed = true });
            Frame(idle with { MousePosition = new(start.X + x * .6f, start.Y + y * .6f), LeftMouseDown = true });
            Frame(idle with { MousePosition = new(start.X + x, start.Y + y), LeftMouseReleased = true });
            Frame();
        }
        void RightClick(UiVector2 at)
        {
            Frame(idle with { MousePosition = at });
            Frame(idle with { MousePosition = at, RightMouseDown = true, RightMousePressed = true });
            Frame(idle with { MousePosition = at, RightMouseReleased = true });
            for (int i = 0; i < 18; i++) Frame(idle with { MousePosition = at });
        }
        // Accessible names can include the size or shortcut beside the label.
        UiAccessibilityElement FindMenuItem(string label)
        {
            UiAccessibilityElement? Search(string? id)
            {
                for (; id != null && tree.TryGet(id, out var item); id = item.Next)
                {
                    if (item.Node.Name.StartsWith(label, StringComparison.Ordinal)) return item;
                    if (Search(item.FirstChild) is { } match) return match;
                }
                return null;
            }
            return Search(tree.Root.First) ?? throw new InvalidOperationException("Missing menu item " + label);
        }
        void Choose(string label)
        {
            Move(Center(FindMenuItem(label).Node.Bounds), 0, 0);
            for (int i = 0; i < 18; i++) Frame();
        }
        var timer = Stopwatch.StartNew();
        do
        {
            Frame();
            if (timer.Elapsed > TimeSpan.FromSeconds(8))
                throw new TimeoutException("Demo scan did not produce a view.");
        } while (app.IsScanning || app.CurrentFolder == null);
        Frame();
        var root = app.CurrentFolder;
        Check(root != null && root.FullPath == demo, "Scan result reaches dashboard");
        void ReadUpdate()
        {
            if (!ready.WaitOne(TimeSpan.FromSeconds(4))) throw new TimeoutException("No preview frame.");
            Frame();
        }
        Check(Find(DiskDashboard.Credit).Node.Bounds.Width > 0, "The status bar exposes the creator and license");
        Interlocked.Exchange(ref pauseNext, 2);
        Key(UiKey.F5);
        ReadUpdate();
        Check(app.IsScanning && app.CurrentFolder == snapshots[0].Root && app.CurrentFolder != root &&
            app.ScanStatus.StartsWith("Scanning") && Find(DiskDashboard.Credit).Node.Bounds.Width > 0 && Find("Folder outline").Node.Bounds.Width > 0,
            "A rescan replaces the old tree with the first real snapshot");
        next.Set();
        ReadUpdate();
        var preview = app.CurrentFolder!;
        Check(preview == snapshots.Last(x => x.Root.FileCount < finished.Root.FileCount).Root &&
            app.VisibleWeight == preview.AllocatedBytes && app.VisibleWeight > 0 &&
            Find("Folder contents").Node.Bounds.Width > 0 && app.IsScanning,
            "The folder tree, table and treemap share the same intermediate totals");
        clock.Advance(4);
        Frame();
        Check(app.ScanStatus.Contains("No update for 4 s") && app.IsScanning, "Distinguish delayed scan data from completion");
        next.Set();
        ReadUpdate();
        Check(app.ScanStatus.StartsWith("Finalizing totals") && !app.ScanStatus.Contains("No update") &&
            app.CurrentFolder == snapshots[^1].Root, "New data clears the wait indicator before the final rollup");
        next.Set();
        timer.Restart();
        while (app.IsScanning)
        {
            Frame();
            if (timer.Elapsed.TotalSeconds > 4) throw new TimeoutException("Preview did not finish.");
        }
        root = app.CurrentFolder;
        Check(root == finished.Root && app.ScanStatus.StartsWith("Scan finished") && app.VisibleWeight == finished.Root.AllocatedBytes,
            "Final result replaces the summary without double counting");
        Interlocked.Exchange(ref pauseNext, 2);
        Key(UiKey.F5);
        ReadUpdate();
        Key(UiKey.Escape);
        timer.Restart();
        while (app.IsScanning)
        {
            Frame();
            if (timer.Elapsed.TotalSeconds > 4) throw new TimeoutException("Scan did not stop.");
        }
        Check(app.ScanStatus.StartsWith("Stopped") && app.CurrentFolder == finished.Root, "Stopping keeps the partial result");
        width = 3440;
        Frame();
        Check(app.Layout.Tree.Width == 500, "Automatic width gives most of an ultrawide screen to the treemap");
        width = 1400;
        Frame();
        var initial = app.Layout;
        Move(Center(initial.Splitter), 130, 0);
        Check(app.Layout.Tree.Width == initial.Tree.Width + 130 && app.Layout.Map.Width == initial.Map.Width - 130 &&
              app.CurrentFolder == root, $"Drag tree, release outside grip and retain both widths {initial.Tree.Width} -> {app.Layout.Tree.Width}");
        var moved = app.Layout;
        Move(Center(moved.TableSplitter), 0, -90);
        Check(app.Layout.Table.Height == moved.Table.Height + 90 && app.Layout.Map.Height == moved.Map.Height - 90,
            $"Drag table upward {moved.Table.Height} -> {app.Layout.Table.Height}");
        Key(UiKey.DownArrow);
        Check(app.Layout.Map.Height == moved.Map.Height - 82, "Keyboard adjusts the focused splitter");
        Move(Center(app.Layout.Splitter), -1400, 0);
        Check(app.Layout.Tree.Width == 236, "Left pane minimum");
        Move(Center(app.Layout.Splitter), 1400, 0);
        Check(app.Layout.Map.Width == 490, "Right pane minimum");
        Move(Center(app.Layout.Splitter), 0, 0);
        Move(Center(app.Layout.Splitter), 0, 0);
        Check(app.Layout.Tree.Width == initial.Tree.Width, "Double-click resets the folder pane width");
        Move(Center(app.Layout.Splitter), 450 - app.Layout.Tree.Width, 0);
        var fraction = app.Layout.Tree.Width / (app.Layout.Map.Width + app.Layout.Tree.Width);
        width = 1250;
        Frame();
        Check(Math.Abs(app.Layout.Tree.Width / (app.Layout.Map.Width + app.Layout.Tree.Width) - fraction) < .001,
            "Window resize preserves split ratio");
        width = 1400;
        Frame();
        foreach (bool compact in new[] { true, false })
        {
            if (!compact) Move(Center(Find("Compact rows").Node.Bounds), 0, 0);
            foreach (float factor in new[] { 1f, 1.25f, 1.5f })
            {
                context.SetContentScale(scale = factor);
                foreach (var (w, h) in new[] { (930, 680), (1400, 880), (1920, 1080) })
                {
                    width = w;
                    height = h;
                    Frame();
                    var l = app.Layout;
                    var a = Find("3D").Node.Bounds;
                    var b = Find("Show details").Node.Bounds;
                    var c = Find("Compact rows").Node.Bounds;
                    var theme = Find("Theme · System").Node.Bounds;
                    var credit = Find(DiskDashboard.Credit).Node.Bounds;
                    int inset = compact ? 8 : 16, gap = compact ? 4 : 6;
                    Check(credit.Width > 0 && credit.X + credit.Width <= w - inset &&
                        l.Style.IsCompact == compact && l.Tree.X == inset && l.Map.X + l.Map.Width == w - inset &&
                        l.Tree.Y == l.Map.Y && l.Tree.X + l.Tree.Width + l.Splitter.Width == l.Map.X &&
                        l.Table.X == l.Map.X && l.Table.Width == l.Map.Width && l.Table.Y + l.Table.Height <= l.Status.Y &&
                        Math.Abs(b.X - a.X - a.Width - gap) < .01 && Math.Abs(c.X - b.X - b.Width - gap) < .01 &&
                        c.X + c.Width + 14 == theme.X && theme.X + theme.Width == w - inset, $"Window edges, headers, gaps and clipping {w}x{h} at {factor}, compact={compact}");
                }
            }
        }
        context.SetContentScale(scale = 1);
        width = 1400;
        height = 880;
        Frame();
        var map = app.Layout.Map;
        var folder = new UiVector2(map.X + 28, map.Y + 13);
        Move(folder, 0, 0);
        Check(app.CurrentFolder?.Name == "Archive", "Click the Archive tile");
        Key(UiKey.LeftArrow, KeyModifiers.Alt);
        Check(app.CurrentFolder == root, "Restore root with Alt+Left");
        Frame(idle with { MousePosition = folder, MouseWheel = 1 });
        Frame();
        Check(app.CurrentFolder?.Name == "Archive", "Wheel zoom in");
        Frame(idle with { MousePosition = folder, MouseWheel = -1 });
        Frame();
        Check(app.CurrentFolder == root, "Wheel zoom out");
        void Settle()
        {
            for (int i = 0; i < 45; i++) Frame();
        }
        Key(UiKey.F8);
        Check(app.MapLift is > 0 and < 1, "The flat map rises into the 3D view");
        Settle();
        Check(app.MapLift == 1, "The rise ends at the 3D view");
        var old = app.Camera;
        int walls = 0, tops = 0;
        for (float px = .04f; px < 1; px += .04f)
            for (float py = .04f; py < 1; py += .06f)
            {
                var at = new UiVector2(map.X + map.Width * px, map.Y + map.Height * py);
                Frame(idle with { MousePosition = at });
                if (app.Hot is not { } hot) continue;
                var view = new MapCamera(map, old!.Value.Angle, old.Value.Pitch, old.Value.Zoom);
                var spot = view.Unproject(at, hot.Height);
                var back = view.Project(spot.X, spot.Y, hot.Height);
                var b = hot.Tile.Bounds;
                if (Math.Abs(back.X - at.X) > .1 || Math.Abs(back.Y - at.Y) > .1 || spot.X < b.X - 1 || spot.X > b.X + b.Width + 1 || spot.Y < b.Y - 1 || spot.Y > b.Y + b.Height + 1)
                    throw new InvalidOperationException($"The pointer at {at} is not on {hot.Tile.Name}.");
                bool edge = Math.Min(Math.Abs(spot.X - b.X - b.Width), Math.Abs(spot.Y - b.Y - b.Height)) < 1.6;
                if (edge) walls++; else tops++;
            }
        Check(walls > 10 && tops > 40, $"The pointer finds the exact point on walls and tops ({walls} and {tops} points)");
        Move(Center(map), 80, 40);
        Check(app.Camera is { } camera && camera.Angle != old?.Angle && camera.Pitch != old?.Pitch &&
            app.CurrentFolder == root, "Orbit without opening a tile");
        var turned = app.Camera!.Value;
        var tiles = new Treemap(root!.Children!, e => e.AllocatedBytes, map);
        Treemap.Tile? alpha = null;
        tiles.Visit(false, false, tile => { if (tile.Entry?.Name == "Alpha") alpha = tile; });
        var center = Center(alpha!.Bounds);
        var projected = new MapCamera(map, turned.Angle, turned.Pitch, turned.Zoom).Project(center.X, center.Y,
            new MapCamera(map, turned.Angle, turned.Pitch, turned.Zoom).Top(0, 0,
                (float)((double)alpha.Value / root.Children!.Max(e => e.AllocatedBytes)), absolute: false));
        Frame(idle with { MousePosition = Center(app.Layout.Table), MouseWheel = -1 });
        Frame(idle with { MousePosition = Center(app.Layout.Tree), MouseWheel = 1 });
        Check(app.Camera == turned, "Wheel over either list leaves the 3D camera alone");
        Frame(idle with { MousePosition = projected, MouseWheel = 2 });
        var magnified = app.Camera!.Value;
        Check(magnified.Zoom.Factor > 1 && app.CurrentFolder == root && magnified.Angle == turned.Angle &&
            magnified.Pitch == turned.Pitch, "Wheel up zooms without entering a 3D folder or changing the orbit");
        Frame(idle with { MousePosition = projected, MouseWheel = -2 });
        Check(app.Camera == turned && app.CurrentFolder == root, "Wheel down reverses zoom without changing folders");
        Frame(idle with { MousePosition = projected, MouseWheel = 2 });
        Move(projected, 0, 0);
        Settle();
        Check(app.CurrentFolder?.Name == "Alpha" && app.Camera?.Zoom == MapZoom.Default,
            "Click the same point after rotation and zoom to open Alpha at the default scale");
        RightClick(Center(map));
        Check(app.CurrentFolder?.Name == "Alpha", "Right-click opens a menu without leaving the folder");
        Choose("Go back");
        Check(app.CurrentFolder == root && app.Camera == magnified, "Go back restores the exact camera, zoom and folder");
        Move(Center(Find("Reset view").Node.Bounds), 0, 0);
        Check(app.Camera == old, "Reset the camera");
        Settle();
        Key(UiKey.F9);
        Check(app.Rises == DiskDashboard.HeightMeasure.Files, "F9 changes what the height shows");
        Move(Center(Find("Column height").Node.Bounds), 0, 0);
        SettleMenu();
        Move(Center(Find("Height: last change").Node.Bounds), 0, 0);
        SettleMenu();
        Check(app.Rises == DiskDashboard.HeightMeasure.Age && app.CurrentFolder == root && app.Camera == old,
            "Pick a height without opening the tile behind the list");
        Settle();
        Move(Center(Find("Column height").Node.Bounds), 0, 0);
        SettleMenu();
        Frame(idle with { MousePosition = Center(Find("Height: size").Node.Bounds) });
        Frame();
        Check(app.Hot == null, "The map ignores the pointer over the open list");
        Move(projected, 0, 0);
        SettleMenu();
        Check(app.CurrentFolder == root && app.Rises == DiskDashboard.HeightMeasure.Age, "The click that closes the list opens nothing");
        var before = app.Heights;
        Key(UiKey.F9);
        Check(before.Zip(app.Heights).All(pair => Math.Abs(pair.First - pair.Second) < .02) && before.Length > 5,
            "Another height measure starts from the heights on screen");
        Settle();
        Check(before.Zip(app.Heights).Any(pair => Math.Abs(pair.First - pair.Second) > .1), "The columns move to the other measure");
        Key(UiKey.F9);
        Key(UiKey.F9);
        Settle();
        // A touch presses without hovering first. The grabbed front wall must still follow it.
        Frame(idle with { MousePosition = new(2, 2) });
        var touch = new UiVector2(map.X + map.Width * .4f, map.Y + map.Height * .3f);
        var untouched = app.Camera!.Value;
        Frame(idle with { MousePosition = touch, LeftMouseDown = true, LeftMousePressed = true });
        var held = app.Hot!.Value;
        var from = new MapCamera(map, untouched.Angle, untouched.Pitch, untouched.Zoom);
        var expect = from.Grab(touch, held.Height).Drag(untouched.Angle, untouched.Pitch, 30, 0);
        Frame(idle with { MousePosition = new(touch.X + 30, touch.Y), LeftMouseDown = true });
        Check(held.Height > 0 && Math.Abs(app.Camera!.Value.Angle - expect.Angle) < .001, "A touch grabs the column under it");
        Frame(idle with { MousePosition = touch, LeftMouseReleased = true });
        Frame();
        Move(Center(Find("Reset view").Node.Bounds), 0, 0);
        Settle();
        Frame(idle with { MousePosition = projected });
        Key(UiKey.F9);
        Settle();
        Key(UiKey.D, KeyModifiers.Ctrl);
        Check(app.Layout.Table == default && app.Layout.Map.Height > map.Height, "Hide details");
        Key(UiKey.D, KeyModifiers.Ctrl);
        Check(app.Layout.Map == map, "Show details and retain the split");
        Key(UiKey.F8);
        Settle();
        Check(app.MapLift == 0, "F8 returns to the flat map");
        Frame(idle with { MousePosition = Center(app.Layout.Table), MouseWheel = -2 });
        for (int i = 0; i < 18; i++) Frame();
        var offset = app.TableOffset;
        Check(offset > 0, "Scroll the details table");
        Move(folder, 0, 0);
        Key(UiKey.LeftArrow, KeyModifiers.Alt);
        Check(app.CurrentFolder == root && Math.Abs(offset - app.TableOffset) < 1, "Back restores the table scroll position");
        Key(UiKey.L, KeyModifiers.Ctrl);
        Check(Find("Folder path").Node.Focused, "Ctrl+L gives the path editor focus");
        Key(UiKey.Enter);
        timer.Restart();
        while (app.IsScanning || app.CurrentFolder == root)
        {
            if (timer.Elapsed > TimeSpan.FromSeconds(6)) throw new TimeoutException("Path was not submitted.");
            Frame();
        }
        root = app.CurrentFolder;
        Check(root?.FullPath == demo, "Enter in the path editor submits the bound path");
        Key(UiKey.L, KeyModifiers.Ctrl);
        Key(UiKey.Escape);
        Key(UiKey.F, KeyModifiers.Ctrl);
        Check(Find("Filter current folder").Node.Focused, "Ctrl+F gives the search editor focus");
        Frame(idle with { CharEvents = [new('A'), new('r'), new('c')] });
        Frame();
        Check(app.Filter == "Arc", "Type into the folder filter");
        Key(UiKey.C, KeyModifiers.Ctrl | KeyModifiers.Shift);
        Check(app.Filter == "Arc" && app.Layout.Style.IsCompact, "Changing density keeps the filter");
        var beforeTheme = app.Layout;
        Move(Center(Find("Theme · System").Node.Bounds), 0, 0);
        Check(app.Mode == ThemeMode.Dark && context.GetStyle().FluentColorScheme == UiFluentColorScheme.Dark,
            "One icon switches System to Dark even when the visible colors agree");
        systemTheme = UiSystemColorScheme.Light;
        Frame();
        Frame();
        Check(context.GetStyle().FluentColorScheme == UiFluentColorScheme.Dark, "Explicit dark ignores an OS change");
        Move(Center(Find("Theme · Dark").Node.Bounds), 0, 0);
        Check(app.Mode == ThemeMode.Light && context.GetStyle().FluentColorScheme == UiFluentColorScheme.Light,
            "One icon switches Dark to Light");
        systemTheme = UiSystemColorScheme.Dark;
        Frame();
        Frame();
        Check(context.GetStyle().FluentColorScheme == UiFluentColorScheme.Light, "Explicit light ignores an OS change");
        Move(Center(Find("Theme · Light").Node.Bounds), 0, 0);
        Check(app.Mode == ThemeMode.System && context.GetStyle().FluentColorScheme == UiFluentColorScheme.Dark,
            "One icon switches Light to the current system preference");
        systemTheme = UiSystemColorScheme.Light;
        Frame();
        Frame();
        Check(context.GetStyle().FluentColorScheme == UiFluentColorScheme.Light && app.Layout == beforeTheme &&
            app.CurrentFolder == root && app.Filter == "Arc", "System changes preserve the folder, filter, density and split ratios");
        Key(UiKey.T, KeyModifiers.Ctrl);
        Check(app.Mode == ThemeMode.Dark && context.GetStyle().FluentColorScheme == UiFluentColorScheme.Dark, "Ctrl+T cycles themes");

        var archive = app.Layout.Map;
        Move(new(archive.X + 50, archive.Y + 11), 0, 0);
        Check(app.CurrentFolder?.Name == "Archive" && app.Filter == "", "Drill in clears the parent filter");
        Key(UiKey.LeftArrow, KeyModifiers.Alt);
        Check(app.CurrentFolder == root && app.Filter == "Arc", "Back restores the previous folder and filter");
        Key(UiKey.F, KeyModifiers.Ctrl);
        Frame(idle with { CharEvents = [new('\u0378')] });
        Frame();
        Check(app.Filter.Contains('\u0378'), "Unsupported search glyph keeps its original Unicode value");
        Key(UiKey.L, KeyModifiers.Ctrl);
        Frame(idle with { CharEvents = [new('\u0378')] });
        Frame();
        Check(Find("Folder path").Node.Focused, "Unsupported path glyph remains editable");
        Key(UiKey.Escape);
        void SettleMenu()
        {
            for (int i = 0; i < 18; i++) Frame();
        }
        void WaitForFolder(string name)
        {
            timer.Restart();
            while (app.IsScanning || app.CurrentFolder?.FullPath != Path.Join(demo, name))
            {
                if (timer.Elapsed > TimeSpan.FromSeconds(6)) throw new TimeoutException("Expected drive " + name);
                Frame();
            }
            Frame();
        }
        Move(Center(Find("Switch drive").Node.Bounds), 0, 0);
        SettleMenu();
        Check(!Find("F:  Offline").Node.Enabled, "Offline drive cannot start a scan");
        Move(Center(Find("D:  Alpha").Node.Bounds), 0, 0);
        WaitForFolder("Alpha");
        Check(app.CurrentFolder is { Parent: null } && app.Filter == "", "Drive button scans a new root and clears the old filter");
        Key(UiKey.G, KeyModifiers.Ctrl);
        SettleMenu();
        Move(Center(Find("Refresh drives").Node.Bounds), 0, 0);
        SettleMenu();
        Check(!Find("F:  Refreshed").Node.Enabled && app.CurrentFolder?.FullPath == Path.Join(demo, "Alpha"),
            "Refresh replaces the drive list without replacing the scan");
        Key(UiKey.Escape);
        SettleMenu();
        Check(app.CurrentFolder?.FullPath == Path.Join(demo, "Alpha"), "Dismissing drive menu keeps the current result");
        Key(UiKey.C, KeyModifiers.Ctrl | KeyModifiers.Shift);
        Key(UiKey.G, KeyModifiers.Ctrl);
        SettleMenu();
        Move(Center(Find("E:  Beta").Node.Bounds), 0, 0);
        WaitForFolder("Beta");
        Check(app.CurrentFolder is { Parent: null, FileCount: 1 } && !app.Layout.Style.IsCompact,
            "Ctrl+G in standard density switches directly between roots");
        Interlocked.Exchange(ref pauseNext, 1);
        Key(UiKey.F5);
        Check(reading.Wait(TimeSpan.FromSeconds(2)), "Rescan is in progress");
        Key(UiKey.G, KeyModifiers.Ctrl);
        SettleMenu();
        Frame(idle with { CharEvents = [new('d')] });
        Check(Find("D:  Alpha").Node.Focused, "Type a drive letter to focus it");
        Key(UiKey.Enter);
        WaitForFolder("Alpha");
        Check(app.CurrentFolder is { Parent: null, FileCount: 3 },
            "Enter switches during a scan and the cancelled scan cannot replace the new root");

        UiVector2 TableRow(int index) => new(app.Layout.Table.X + app.Layout.Table.Width - 120,
            app.Layout.Table.Y + (index + .5f) * app.Layout.Style.RowHeight);
        void WaitFor(string status)
        {
            timer.Restart();
            while (!app.ScanStatus.StartsWith(status))
            {
                if (timer.Elapsed > TimeSpan.FromSeconds(4)) throw new TimeoutException($"Expected {status}, got {app.ScanStatus}");
                Frame();
            }
            Frame();
        }
        var alphaRoot = app.CurrentFolder!;
        var second = alphaRoot.Children!.OrderByDescending(e => e.AllocatedBytes).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ElementAt(1);
        var (files, logical, allocated) = (alphaRoot.FileCount, alphaRoot.LogicalBytes, alphaRoot.AllocatedBytes);
        RightClick(TableRow(1));
        Choose("Show in File Explorer");
        Check(revealed is [var shown] && shown == (second.FullPath, false) && recycled.Count == 0,
            "Right-click anywhere on a table bar to show that file in File Explorer");
        RightClick(TableRow(0));
        var first = alphaRoot.Children!.MaxBy(e => e.AllocatedBytes)!;
        Check(!FindMenuItem(first.Name).Node.Enabled, "The menu names its target");
        // This row is under the open menu.
        RightClick(Center(FindMenuItem("Move to Recycle Bin").Node.Bounds));
        bool closed = false;
        try { FindMenuItem("Move to Recycle Bin"); } catch (InvalidOperationException) { closed = true; }
        Check(closed && recycled.Count == 0, "A right-click inside the menu closes it without choosing the covered row");
        RightClick(TableRow(1));
        Choose("Show in File Explorer");
        Check(revealed.Count == 2 && revealed[1].Path == second.FullPath, "The next right-click opens a menu for the new item");
        RightClick(TableRow(1));
        Key(UiKey.Escape);
        SettleMenu();
        Check(recycled.Count == 0 && alphaRoot.FileCount == files, "Escape closes the menu without deleting");
        refusal = "in use";
        RightClick(TableRow(1));
        Choose("Move to Recycle Bin");
        WaitFor("Not moved");
        Check(app.ScanStatus.Contains("in use") && alphaRoot.FileCount == files && alphaRoot.Children!.Contains(second),
            "A failed move reports the reason and keeps the entry");
        refusal = null;
        tooLarge = true;
        void Ask()
        {
            RightClick(TableRow(1));
            Choose("Move to Recycle Bin");
            WaitFor("Not moved");
            SettleMenu();
        }
        bool Asking()
        {
            try { FindMenuItem("Delete permanently?"); return true; } catch (InvalidOperationException) { return false; }
        }
        foreach (var path in new[] { @"C:\Example\" + new string('W', 120) + ".bin", @"C:\예제\" + new string('가', 60), @"C:\a b\" + string.Concat(Enumerable.Repeat("\U0001F4C1", 50)) })
        {
            var lines = DiskDashboard.BreakPath(path).Split('\n');
            Check(string.Concat(lines) == path && lines.All(l => l.Length > 0 && l.Sum(c => c < 0x80 ? 1 : 2) <= 88 &&
                !char.IsHighSurrogate(l[^1])) && lines.Length > 2, "The confirmation shows a long path in full");
        }
        Ask();
        Check(Asking() && FindMenuItem("Cancel").Node.Focused && deleted.Count == 0,
            "An item the bin cannot hold opens a confirmation with Cancel focused");
        Key(UiKey.F5);
        RightClick(TableRow(0));
        Check(!app.IsScanning && Asking() && app.CurrentFolder == alphaRoot, "The confirmation blocks shortcuts and the item menu");
        Key(UiKey.Enter);
        SettleMenu();
        Check(!Asking() && deleted.Count == 0 && alphaRoot.FileCount == files, "Enter on Cancel keeps the item");
        Ask();
        Key(UiKey.Escape);
        SettleMenu();
        Check(!Asking() && deleted.Count == 0 && alphaRoot.FileCount == files, "Escape keeps the item");
        Ask();
        Frame(idle with { MousePosition = new(app.Layout.Map.X + 5, app.Layout.Map.Y + 5), MouseWheel = -1 });
        var confirmButton = FindConfirm();
        Move(Center(confirmButton.Node.Bounds), 0, 0);
        WaitFor("Deleted permanently");
        Check(deleted is [var erased] && erased == second.FullPath && recycled.Count == 0 && !alphaRoot.Children!.Contains(second) &&
            alphaRoot.FileCount == files - 1 && app.CurrentFolder == alphaRoot,
            "Confirming deletes only the named item, and the click does not reach the map");
        tooLarge = false;
        UiAccessibilityElement FindConfirm()
        {
            UiAccessibilityElement? Search(string? id)
            {
                for (; id != null && tree.TryGet(id, out var item); id = item.Next)
                {
                    if (item.Node.Name == "Delete permanently") return item;
                    if (Search(item.FirstChild) is { } match) return match;
                }
                return null;
            }
            return Search(tree.Root.First) ?? throw new InvalidOperationException("Missing confirm button");
        }

        // Restore the deleted entry with a rescan. The test reader left the file on disk.
        Key(UiKey.F5);
        WaitForFolder("Alpha");
        alphaRoot = app.CurrentFolder!;
        second = alphaRoot.Children!.Single(e => e.Name == second.Name);
        RightClick(TableRow(1));
        Choose("Move to Recycle Bin");
        WaitFor("Moved to Recycle Bin");
        Check(recycled is [var gone] && gone == second.FullPath && !alphaRoot.Children!.Contains(second) &&
            app.CurrentFolder == alphaRoot && alphaRoot.FileCount == files - 1 &&
            alphaRoot.LogicalBytes == logical - second.LogicalBytes && alphaRoot.AllocatedBytes == allocated - second.AllocatedBytes &&
            app.VisibleWeight == alphaRoot.AllocatedBytes, "Recycling a table row updates the totals and the treemap");

        Key(UiKey.G, KeyModifiers.Ctrl);
        SettleMenu();
        Move(Center(Find("E:  Beta").Node.Bounds), 0, 0);
        WaitForFolder("Beta");
        var beta = app.CurrentFolder!;
        var treeRow = new UiVector2(app.Layout.Tree.X + app.Layout.Tree.Width / 2, app.Layout.Tree.Y + app.Layout.Style.RowHeight * .5f);
        RightClick(treeRow);
        Check(!FindMenuItem("Move to Recycle Bin").Node.Enabled && FindMenuItem("Open in File Explorer").Node.Enabled,
            "The scan root cannot be recycled");
        Key(UiKey.Escape);
        SettleMenu();
        var sub = beta.Children!.Single();
        Move(new(app.Layout.Map.X + 40, app.Layout.Map.Y + 11), 0, 0);
        Check(app.CurrentFolder == sub, "Open Sub");
        Key(UiKey.LeftArrow, KeyModifiers.Alt);
        RightClick(treeRow);
        Frame(idle with { MousePosition = new(app.Layout.Map.X + app.Layout.Map.Width - 60, app.Layout.Map.Y + 11), MouseWheel = 1 });
        Frame();
        Check(app.CurrentFolder == beta, "The wheel does not navigate behind the menu");
        var subTile = new UiVector2(app.Layout.Map.X + app.Layout.Map.Width - 60, app.Layout.Map.Y + 11);
        Move(subTile, 0, 0);
        SettleMenu();
        Check(app.CurrentFolder == beta, "The click that closes the menu does not open the tile under it");
        Move(subTile, 0, 0);
        Check(app.CurrentFolder == sub, "The next click opens the tile");
        refusal = "in use";
        RightClick(subTile);
        Choose("Move to Recycle Bin");
        WaitFor("Not moved");
        Frame(idle with { MousePosition = subTile });
        Frame(idle with { MousePosition = subTile });
        Check(app.VisibleStatus.StartsWith("Not moved"), "The result stays visible while the pointer is over the map");
        refusal = null;
        RightClick(treeRow with { Y = treeRow.Y + app.Layout.Style.RowHeight });
        allowRecycle.Reset();
        Choose("Move to Recycle Bin");
        Key(UiKey.F5);
        Check(!app.IsScanning && app.ScanStatus.StartsWith("Wait for the deletion"), "A new scan waits for the Recycle Bin");
        allowRecycle.Set();
        WaitFor("Moved to Recycle Bin");
        Frame();
        Check(recycled.Count == 2 && recycled[1] == sub.FullPath && app.CurrentFolder == beta &&
            beta is { FileCount: 0, FolderCount: 0, AllocatedBytes: 0, LogicalBytes: 0 },
            "Recycling the open folder returns to its parent and clears its totals");
        Check(!app.CanGoBack, "Recycling the open folder leaves no redundant Back step");
        Key(UiKey.LeftArrow, KeyModifiers.Alt);
        Check(app.CurrentFolder == beta, "Back never returns to a recycled folder");

        Key(UiKey.G, KeyModifiers.Ctrl);
        SettleMenu();
        Move(Center(Find("E:  Beta").Node.Bounds), 0, 0);
        SettleMenu();
        WaitForFolder("Beta");
        beta = app.CurrentFolder!;
        Move(subTile, 0, 0);
        Key(UiKey.UpArrow, KeyModifiers.Alt);
        Check(app.CurrentFolder == beta && app.CanGoBack, "Visit Sub and return to its parent");
        RightClick(subTile);
        Choose("Move to Recycle Bin");
        WaitFor("Moved to Recycle Bin");
        Check(app.CurrentFolder == beta && beta.FileCount == 0 && !app.CanGoBack,
            "Recycling a visited folder leaves no Back step to the current folder");
    }

    private static void CheckCamera()
    {
        var frame = new UiRect(343, 120, 1060, 435);
        var zoom = MapZoom.Default;
        var pivot = new UiVector2(591, 392);
        var first = new MapCamera(frame, 0, .56f, zoom);
        foreach (float pitch in new[] { .28f, .56f, .92f })
        {
            first = new(frame, 0, pitch, zoom);
            var expected = first.Project(410, 230, 0).X - first.Project(310, 230, 0).X;
            for (int deg = 0; deg < 360; deg++)
            {
                var camera = new MapCamera(frame, deg * MathF.PI / 180, pitch, zoom);
                var o = camera.Project(541, 320, 16);
                float Length(UiVector2 p) => float.Hypot(p.X - o.X, (p.Y - o.Y) / pitch);
                var x = Length(camera.Project(641, 320, 16));
                var y = Length(camera.Project(541, 420, 16));
                if (Math.Abs(x - expected) > .001 || Math.Abs(y - expected) > .001)
                    throw new InvalidOperationException($"Orbit changed the model scale at {deg} degrees.");
                var z = zoom.At(frame, pivot, 3, pitch);
                var close = new MapCamera(frame, camera.Angle, pitch, z);
                var b = close.Project(541, 320, 16);
                if (Math.Abs(b.X - pivot.X - (o.X - pivot.X) * z.Factor) > .001 ||
                    Math.Abs(b.Y - pivot.Y - (o.Y - pivot.Y) * z.Factor) > .001 ||
                    Math.Abs(close.Height(16) - camera.Height(16) * z.Factor) > .001)
                    throw new InvalidOperationException("Zoom changed height or moved the pointer anchor.");
            }
        }
        // A flat view must match the 2D map exactly.
        var flat = new MapCamera(frame, 2.1f, .56f, zoom.At(frame, pivot, 3, .56f), 0).Project(541, 320, 40);
        Check(Math.Abs(flat.X - 541) < .01 && Math.Abs(flat.Y - 320) < .01, "The rise starts from the 2D map");

        // Grab points all over the map from many views. The grabbed point must follow the pointer.
        int followed = 0;
        float worst = 0;
        foreach (float pitch in new[] { .35f, .56f, .85f })
            for (int deg = 0; deg < 360; deg += 15)
                for (float px = .1f; px < 1; px += .2f)
                    for (float py = .1f; py < 1; py += .2f)
                        foreach (float z in new[] { 0f, 120f })
                        {
                            var camera = new MapCamera(frame, deg * MathF.PI / 180, pitch, zoom);
                            float wx = frame.X + frame.Width * px, wy = frame.Y + frame.Height * py;
                            var at = camera.Project(wx, wy, z);
                            var grab = camera.Grab(at, z);
                            foreach (var (dx, dy) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f), (.7f, .7f) })
                            {
                                var (angle, tilt) = grab.Drag(camera.Angle, pitch, dx, dy);
                                if (grab.Drag(camera.Angle, pitch, 0, 0) is var same && (same.Angle != camera.Angle || Math.Abs(same.Pitch - pitch) > .0001))
                                    throw new InvalidOperationException("Returning the pointer did not restore the view.");
                                var end = new MapCamera(frame, angle, tilt, zoom).Project(wx, wy, z);
                                // The camera center moves with the tilt. Follow the model itself.
                                float shift = frame.Height * (MapCamera.CenterY(tilt) - MapCamera.CenterY(pitch));
                                float along = (end.X - at.X) * dx + (end.Y - at.Y - shift) * dy;
                                // A diagonal drag at the edge, or a press just behind the pivot, may slip a little.
                                float depth = (wx - frame.X - frame.Width / 2) * MathF.Sin(camera.Angle) + (wy - frame.Y - frame.Height / 2) * MathF.Cos(camera.Angle);
                                bool strict = dx * dy == 0 && MathF.Abs(depth) > .2f * float.Hypot(frame.Width, frame.Height) / 2 && z == 0;
                                worst = Math.Min(worst, along);
                                if (along < (strict ? -.02f : -.4f)) throw new InvalidOperationException($"A drag of {dx},{dy} moved the grabbed point back by {along} at {deg} degrees, {px},{py},{z}.");
                                if (along > .3f) followed++;
                            }
                        }
        Check(followed > 9000, $"The grabbed point follows the drag from every side ({followed} of 18000 closely, worst slip {-worst:0.00} px)");
        var front = new MapCamera(frame, 0, .56f, zoom);
        var near1 = front.Grab(front.Project(873, 550, 0), 0).Drag(0, .56f, 60, 0);
        var far1 = front.Grab(front.Project(873, 125, 0), 0).Drag(0, .56f, 60, 0);
        Check(near1.Angle < 0 && far1.Angle > 0 && near1.Pitch - .56f < .0001,
            "A drag to the right turns the near side and the far side to the right");
        Check(true, "360 angles at three pitches retain the scale and pointer anchor for the model and walls");
        var far = zoom.At(frame, pivot, -200, .56f);
        var near = zoom.At(frame, pivot, 200, .56f);
        Check(far.Factor is > 0 and < 1 && near.Factor > 1 && far.At(frame, pivot, -1, .56f) == far &&
            near.At(frame, pivot, 1, .56f) == near && zoom.At(frame, pivot, .5f, .56f).At(frame, pivot, -.5f, .56f) == zoom,
            "Zoom supports fractional wheel input and stops cleanly at both limits");
    }

    private static void CheckColumns()
    {
        var root = new DiskEntry(0, "root", null, true);
        DiskEntry Add(DiskEntry parent, long id, long size, long files, bool folder = false)
        {
            var entry = new DiskEntry(id, $"Item {id}", parent, folder) { AllocatedBytes = size, FileCount = files };
            parent.Children!.Add(entry);
            return entry;
        }
        var large = Add(root, 1, 600, 10, folder: true);
        large.FolderCount = 1;
        Add(large, 2, 400, 1);
        Add(large, 3, 200, 9);
        Add(root, 4, 300, 100);
        for (int i = 0; i < 3000; i++) Add(root, 10 + i, 1, 1);
        var map = new Treemap(root.Children!, e => e.AllocatedBytes, new(0, 0, 1000, 500));
        Dictionary<long, float> Levels(Func<DiskEntry, double> measure, bool relative)
        {
            map.Raise(measure, relative);
            var levels = new Dictionary<long, float>();
            map.Visit(false, false, tile => levels[tile.Entry?.Id ?? -1] = tile.Level);
            return levels;
        }
        var size = Levels(e => e.AllocatedBytes, true);
        Check(size[1] == 1 && size[4] == .5f && size[2] == 1 && size[3] == .5f && size[-1] == 0,
            "Column heights are proportional within a folder and combined items stay flat");
        var files = Levels(e => e.FileCount, true);
        Check(files[4] == 1 && files[1] == .1f && files[3] == 1, "The height can show another measure than the area");
        var fixedScale = Levels(e => e.Id == 4 ? .25 : 7, false);
        Check(fixedScale[4] == .25f && fixedScale[1] == 1, "An absolute scale keeps its limit");
        var camera = new MapCamera(new(0, 0, 1000, 500), .5f, .56f, MapZoom.Default);
        float slab = camera.Top(0, 0, 0, false);
        Check(slab > 0 && Math.Abs((camera.Top(0, 0, 1, false) - slab) / (camera.Top(0, 0, .5f, false) - slab) - 2) < .001 &&
            Math.Abs(camera.Top(camera.Top(0, 0, .3f, true), 1, .9f, true) - camera.Top(0, 0, .9f, true)) < .001,
            "Twice the value rises twice as high, and nested items share the absolute scale");
        var now = DateTime.UtcNow;
        Check(DiskDashboard.Ago(now.AddDays(-400).ToFileTimeUtc()) == "13 months ago" && DiskDashboard.Ago(now.AddDays(5).ToFileTimeUtc()) == "today" &&
            DiskDashboard.Ago(DateTime.Today.AddHours(-3).ToFileTimeUtc()) == "yesterday" && DiskDashboard.Ago(DateTime.Today.AddDays(-61).ToFileTimeUtc()) == "2 months ago" &&
            DiskDashboard.Ago(DateTime.Today.AddDays(-731).ToFileTimeUtc()) == "2 years ago" && DiskDashboard.Ago(long.MaxValue) == "at an unknown time" &&
            DiskDashboard.Ago(0) == "at an unknown time", "Describe the last change");

        Check(DiskDashboard.PickScale([(5, 95), (900, 5)]).Days == 28 && DiskDashboard.PickScale([(5, 50), (200, 50)]).Days is > 365 and < 366 &&
            DiskDashboard.PickScale([(5, 50), (5000, 50)]).Days > 1000, "The age scale fits most of the usage in view");

        var folder = Directory.CreateDirectory(Path.GetFullPath("artifacts/dates-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var (old, recent) = (now.AddDays(-900), now.AddDays(-30));
            Directory.CreateDirectory(Path.Join(folder, "a", "b"));
            File.WriteAllText(Path.Join(folder, "a", "old.txt"), "old");
            File.WriteAllText(Path.Join(folder, "a", "b", "recent.txt"), "recent");
            File.SetLastWriteTimeUtc(Path.Join(folder, "a", "old.txt"), old);
            File.SetLastWriteTimeUtc(Path.Join(folder, "a", "b", "recent.txt"), recent);
            ScanProgress? last = null;
            var result = DiskScan.Run(folder, CancellationToken.None, update => last = update, TimeSpan.Zero).Root;
            var a = result.Children!.Single();
            Check(result.Modified == recent.ToFileTimeUtc() && a.Modified == result.Modified && last!.Root.Modified == result.Modified &&
                a.Children!.Single(e => !e.IsDirectory).Modified == old.ToFileTimeUtc(),
                "A file keeps its last change and a folder takes the newest one inside it");
        }
        finally { Directory.Delete(folder, true); }
    }

    private static void CheckMap()
    {
        var area = new UiRect(0, 0, 1100, 600);
        var items = Enumerable.Range(0, 5000).Select(i => new DiskEntry(i, $"Item {i}", null, false)
            { AllocatedBytes = i < 3 ? 100000 - i * 10000 : 1 }).ToList();
        int reads = 0;
        var map = new Treemap(items, e => { reads++; return e.AllocatedBytes; }, area);
        List<Treemap.Tile> tiles = [];
        map.Visit(false, false, tiles.Add);
        Check(map.Total == items.Sum(i => i.AllocatedBytes) && tiles.Sum(t => t.Count) == items.Count &&
            tiles.Sum(t => t.Value) == map.Total && tiles.All(t => Math.Abs(
            t.Bounds.Width * t.Bounds.Height / (area.Width * area.Height) - (double)t.Value / map.Total) < .00001),
            "Weighted rectangles include all 5,000 entries, including the aggregated tail");
        for (int i = 0; i < 80; i++)
        {
            map.Resize(area with { Width = 410 + i * 10, Height = 200 + i });
            tiles.Clear();
            map.Visit(false, false, tiles.Add);
            if (tiles.Sum(t => t.Value) != map.Total || tiles.Sum(t => t.Count) != items.Count)
                throw new InvalidOperationException("Resizing lost entries");
        }
        Check(reads == items.Count, "80 splitter positions retain all 5,000 weights without rereading any of them");
        Check(new Treemap([], e => e.FileCount, area).Total == 0, "Empty treemap");
    }
}
