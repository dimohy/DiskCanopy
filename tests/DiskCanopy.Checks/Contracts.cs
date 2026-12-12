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
        CheckMap();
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
        int pauseNext = 0;
        using var reading = new ManualResetEventSlim();
        ScanResult Scan(string folder, CancellationToken cancel, Action<ScanProgress> report)
        {
            if (Interlocked.Exchange(ref pauseNext, 0) != 0)
            {
                reading.Set();
                if (!cancel.WaitHandle.WaitOne(TimeSpan.FromSeconds(8)))
                    throw new TimeoutException("Switching drives did not cancel the previous scan.");
            }
            return DiskScan.Run(folder, cancel, report);
        }
        using var app = new DiskDashboard(demo, readDrives: Drives, scan: Scan);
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
        var timer = Stopwatch.StartNew();
        do
        {
            Frame();
            if (timer.Elapsed > TimeSpan.FromSeconds(8))
                throw new TimeoutException("Demo scan did not produce a view.");
        } while (app.CurrentFolder == null);
        Frame();
        var root = app.CurrentFolder;
        Check(root != null && root.FullPath == demo, "Scan result reaches dashboard");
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
                    int inset = compact ? 8 : 16, gap = compact ? 4 : 6;
                    Check(l.Style.IsCompact == compact && l.Tree.X == inset && l.Map.X + l.Map.Width == w - inset &&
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
        Key(UiKey.F8);
        var old = app.Camera;
        Move(Center(map), 80, 40);
        Check(app.Camera is { } camera && camera.Angle != old?.Angle && camera.Pitch != old?.Pitch &&
            app.CurrentFolder == root, "Orbit without opening a tile");
        var turned = app.Camera!.Value;
        var tiles = new Treemap(root!.Children!, e => e.AllocatedBytes, map);
        Treemap.Tile? alpha = null;
        tiles.Visit(false, false, tile => { if (tile.Entry?.Name == "Alpha") alpha = tile; });
        var center = Center(alpha!.Bounds);
        var projected = new MapCamera(map, turned.Angle, turned.Pitch).Project(center.X, center.Y,
            map.Height * (.034f + .12f * MathF.Sqrt((float)alpha.Value / tiles.Total)));
        Move(projected, 0, 0);
        Check(app.CurrentFolder?.Name == "Alpha", "Hit testing selects the projected top of the rotated Alpha block");
        Frame(idle with { MousePosition = Center(map), RightMouseDown = true, RightMousePressed = true });
        Frame(idle with { MousePosition = Center(map), RightMouseReleased = true });
        Check(app.CurrentFolder == root && app.Camera == turned, "Right-click restores the exact camera and folder");
        Move(Center(Find("Reset view").Node.Bounds), 0, 0);
        Check(app.Camera == old, "Reset the camera");
        Key(UiKey.D, KeyModifiers.Ctrl);
        Check(app.Layout.Table == default && app.Layout.Map.Height > map.Height, "Hide details");
        Key(UiKey.D, KeyModifiers.Ctrl);
        Check(app.Layout.Map == map, "Show details and retain the split");
        Key(UiKey.F8);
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
        while (app.CurrentFolder == root)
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
            while (app.CurrentFolder?.FullPath != Path.Join(demo, name))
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
