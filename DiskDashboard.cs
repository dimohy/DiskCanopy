using Duxel.Fluent2;
using System.Globalization;
using Duxel.App;
using Duxel.Core;

namespace DiskCanopy;

internal sealed partial class DiskDashboard : IDisposable
{
    private enum Metric { Allocated, Logical, Files, Name }

    internal delegate ScanResult ScanReader(string path, CancellationToken stop, Action<ScanProgress> progress);
    private readonly ScanReader _scan;
    private readonly UiState<string> _location = new("");
    private readonly Tools _compactTools;
    private readonly Tools _normalTools;
    private readonly UiWidget _selectionInfo;
    private readonly Stack<NavigationState> _history = [];
    private NavigationState? _restore;
    private bool _details = true;
    private bool _editing, _focusPath, _focusFilter;
    private bool? _nextCompact;
    private float? _treeFraction;
    private float _mapFraction = CanopyLayout.DefaultMap;
    internal CanopyLayout Layout { get; private set; }
    private string _mapSummary = "";
    private long _visibleTotal;
    private bool _revealSelection;
    private readonly UiVirtualList<Rows> _tree;
    private readonly UiVirtualList<Rows> _table;
    private readonly Rows _treeRows;
    private readonly Rows _tableRows;
    private readonly HashSet<DiskEntry> _expanded = [];
    private Task<ScanResult>? _scanTask;
    private Task<IReadOnlyList<string>>? _pickerTask;
    private CancellationTokenSource? _stop;
    private ScanResult? _result;
    private DiskEntry? _folder;
    private ProgressReading? _progress;
    private DiskEntry? _navigateTo;
    private DiskEntry? _toggleNode;
    private bool _compact;
    private Fluent2Density Density => _compact ? Fluent2Density.Compact : Fluent2Density.Standard;
    private bool _needsProjection;
    private bool _needsOutline;
    private bool _needsChart;
    private string _query = "";
    private string _statusText = "Ready";
    private string _headingText = "";
    private string _selectedText = "";
    private Metric _metric = Metric.Allocated;
    private Treemap? _map;
    private UiRect _mapBounds;
    private bool _in3D;
    private float _angle = .54f, _pitch = .56f;
    private UiVector2 _press;
    private float _startAngle, _startPitch;
    private bool _dragged;
    private Treemap.Tile? _hot;
    private string _hoverText = "";

    internal DiskEntry? CurrentFolder => _folder;
    internal (float Angle, float Pitch)? Camera => _in3D ? (_angle, _pitch) : null;
    internal string Filter => _query;
    internal double TableOffset => _table.Offset;
    public IUiView View { get; }

    public DiskDashboard(string? initialPath, bool compact = true, bool spatial = false, ThemeMode mode = ThemeMode.System,
        Func<IReadOnlyList<Volume>>? readDrives = null, ScanReader? scan = null)
    {
        _compact = compact;
        _in3D = spatial;
        Mode = mode;
        _readDrives = readDrives ?? ListDrives;
        _scan = scan ?? DiskScan.Run;
        _compactTools = new(this, true);
        _normalTools = new(this, false);
        _treeRows = new Rows(this, outline: true);
        _tableRows = new Rows(this, outline: false);
        _tree = Dux.VirtualList(_treeRows, 0, new(Density.RowHeight, Overscan: 2, MaxRealizedItems: 96));
        _table = Dux.VirtualList(_tableRows, 0, new(Density.RowHeight, Overscan: 2, MaxRealizedItems: 96));
        _tree.AccessibleName = "Folder outline";
        _table.AccessibleName = "Folder contents";
        _selectionInfo = Fluent.Text(Text.Caption1, () => _visibleStatus);
        View = Dux.View(Render);
        if (!string.IsNullOrWhiteSpace(initialPath)) StartScan(initialPath);
        LoadDrives();
    }

    private string _visibleStatus = "";
    private void Render(UiImmediateContext ui)
    {
        CompleteBackgroundWork();
        ApplyNavigation();
        HandleShortcuts(ui);
        if (_nextCompact is { } compact)
        {
            _nextCompact = null;
            int before = Density.RowHeight;
            int after = compact ? Fluent2Density.Compact.RowHeight : Fluent2Density.Standard.RowHeight;
            _tree.Offset = _tree.Offset * after / before;
            _table.Offset = _table.Offset * after / before;
            _compact = compact;
            _tree.Refresh();
            _table.Refresh();
        }

        var size = Density;
        size.BeginRoot(ui, edgeToEdge: true);
        var pos = ui.GetCursorScreenPos();
        var available = ui.GetContentRegionAvail();
        var content = new UiRect(pos.X, pos.Y, available.X, available.Y);
        var layout = Layout = CanopyLayout.Create(ui, content, size, _folder != null,
            ref _treeFraction, ref _mapFraction, _details);
        ui.PushStyleVar(UiStyleVar.ItemSpacing, new UiVector2(0, 0));
        try
        {
            DrawToolbar(ui, layout);
            if (_folder != null)
                DrawResults(ui, layout);
            else
                DrawWelcome(ui, layout);
            DrawStatus(ui, layout);
        }
        finally
        {
            ui.PopStyleVar();
        }
    }

    private void DrawResults(UiImmediateContext ui, CanopyLayout layout)
    {
        var tree = layout.Tree;
        var map = layout.Map;
        var table = layout.Table;
        var size = layout.Style;
        DrawHeaders(ui, layout);
        ConfigureList(_tree, tree.Width, tree.Height, size.RowHeight);
        if (_details) ConfigureList(_table, table.Width, table.Height, size.RowHeight);
        // Keyboard navigation can queue a folder during this frame. Restore its
        // offsets only after ApplyNavigation has installed that folder and filter.
        if (_navigateTo == null && _restore is { } saved)
        {
            _tree.Offset = saved.TreeRow * size.RowHeight;
            _table.Offset = saved.TableRow * size.RowHeight;
            _restore = null;
            _revealSelection = false;
        }
        if (_revealSelection)
        {
            var index = Array.FindIndex(_treeRows.Items, r => r.Entry == _folder);
            if (index >= 0 && (index * size.RowHeight < _tree.Offset || (index + 1) * size.RowHeight > _tree.Offset + tree.Height))
                _tree.Offset = Math.Max(0, index * size.RowHeight - tree.Height / 3);
            _revealSelection = false;
        }
        ui.SetCursorScreenPos(new(tree.X, tree.Y));
        _tree.Render(ui);
        ui.SetCursorScreenPos(new(map.X, map.Y));
        ui.PushFontSize(size.RowTextSize + 1);
        try { DrawMap(ui, map); }
        finally { ui.PopFontSize(); }
        if (_details)
        {
            ui.SetCursorScreenPos(new(table.X, table.Y));
            _table.Render(ui);
        }
    }

    private static void ConfigureList(UiVirtualList<Rows> list, float width, float height, float rowExtent)
    {
        list.Options = list.Options with
        {
            Width = width,
            Height = height,
            ItemExtent = rowExtent,
            MaxRealizedItems = (int)Math.Ceiling(height / rowExtent) + 6
        };
    }

    private void PickFolder()
    {
        if (_scanTask != null || _pickerTask != null) return;
        var folder = _folder?.FullPath;
        _pickerTask = DuxelApp.PrimarySession.ShowFileDialogAsync(new(UiFileDialogKind.SelectFolder,
            title: "Choose a folder to scan", initialDirectory: folder));
        WakeWhenFinished(_pickerTask);
    }

    private void StartScan(string rawPath)
    {
        if (_scanTask is not null || string.IsNullOrWhiteSpace(rawPath))
            return;
        string path;
        try
        {
            path = Path.GetFullPath(rawPath.Trim());
        }
        catch (ArgumentException ex)
        {
            _statusText = ex.Message;
            return;
        }
        catch (NotSupportedException ex)
        {
            _statusText = ex.Message;
            return;
        }

        _editing = false;
        _location.Value = path;
        _statusText = "Scanning folder…";
        _selectedText = "";
        _progress = null;
        _stop = new CancellationTokenSource();
        var token = _stop.Token;
        _scanTask = Task.Run(() => _scan(path, token, value =>
        {
            Volatile.Write(ref _progress, new ProgressReading(value));
            DuxelApp.RequestFrame();
        }));
        WakeWhenFinished(_scanTask);
    }

    private static void WakeWhenFinished(Task task) =>
        _ = task.ContinueWith(_ => DuxelApp.RequestFrame(), CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    private void CancelScan()
    {
        _pendingDrive = null;
        _stop?.Cancel();
        _statusText = "Stopping scan…";
    }

    private void CompleteBackgroundWork()
    {
        UpdateDrives();
        if (_pickerTask is { IsCompleted: true } picker)
        {
            _pickerTask = null;
            if (picker.IsCompletedSuccessfully && picker.Result.Count != 0)
                StartScan(picker.Result[0]);
            else if (picker.Exception is { } error)
                _statusText = error.GetBaseException().Message;
        }

        if (_scanTask is not { } task)
            return;
        if (!task.IsCompleted)
        {
            if (_stop?.IsCancellationRequested != true && Volatile.Read(ref _progress) is { Value: var reading })
                _statusText = $"Scanning   ·   {reading.Files:N0} files   ·   {reading.Folders:N0} folders   ·   {Bytes(reading.Bytes)} file size";
            return;
        }

        _scanTask = null;
        _stop?.Dispose();
        _stop = null;
        if (_pendingDrive is { } path)
        {
            _pendingDrive = null;
            if (task.Exception is { } failure)
                Console.Error.WriteLine(failure.GetBaseException().Message);
            StartScan(path);
            return;
        }
        if (!task.IsCompletedSuccessfully)
        {
            _statusText = task.Exception?.GetBaseException().Message ?? "The scan ended before finishing.";
            return;
        }

        var result = task.Result;
        if (!result.RootReadable && !result.Cancelled)
        {
            _statusText = result.Issues.Length == 0
                ? "The selected folder could not be read."
                : result.Issues[0].Reason;
            return;
        }

        _history.Clear();
        _hoverText = "";
        _restore = null;
        _toggleNode = null;
        _tree.Offset = 0;
        _result = result;
        _treeRows.Generation++;
        _tableRows.Generation++;
        _expanded.Clear();
        _expanded.Add(result.Root);
        _query = "";
        _navigateTo = result.Root;
        _statusText = (result.Cancelled ? "Stopped · Showing partial results" : "Scan finished") +
            $"   ·   {result.Elapsed.TotalSeconds:0.00} s   ·   {result.ErrorCount:N0} unreadable folders   ·   {result.SkippedLinks:N0} links skipped";
        if (result.Issues.Length != 0)
            _statusText += "   ·   " + result.Issues[0].Reason;
    }

    private void ApplyNavigation()
    {
        if (_navigateTo is { } next)
        {
            _navigateTo = null;
            _folder = next;
            ClosePath();
            _selectedText = "";
            _query = _restore?.Query ?? "";
            for (var parent = next.Parent; parent is not null; parent = parent.Parent)
                _expanded.Add(parent);
            _expanded.Add(next);
            _revealSelection = true;
            _headingText = DisplayText.Safe(next.FullPath);

            _needsProjection = _needsOutline = _needsChart = true;
        }

        if (_toggleNode is { } toggle)
        {
            _toggleNode = null;
            if (!_expanded.Add(toggle))
                _expanded.Remove(toggle);
            _needsOutline = true;
        }

        if (_folder is null)
            return;

        if (_needsProjection)
        {
            _needsProjection = false;
            var visible = _folder.Children!.Where(entry => _query.Length == 0 ||
                entry.Name.Contains(_query, StringComparison.OrdinalIgnoreCase));
            _tableRows.Items = Sorted(visible).Select(entry => new ProjectedRow(entry, 0)).ToArray();
            _table.ItemCount = _tableRows.Items.Length;
            _table.Offset = 0;
            _table.Refresh();
        }
        if (_needsOutline)
        {
            _needsOutline = false;
            RefreshOutline(_result!.Root);
        }
        if (_needsChart)
        {
            _needsChart = false;
            _map = null;
            _hot = null;
            var measure = _metric == Metric.Files ? "files" : _metric == Metric.Logical ? "file size" : "allocated";
            _visibleTotal = _query.Length == 0 ? Value(_folder, _metric) : _tableRows.Items.Sum(row => Value(row.Entry, _metric));
            _mapSummary = $"{MeasureLabel(_visibleTotal)} {measure}    ·    {_tableRows.Items.Length:N0} items" +
                (_query.Length > 0 ? "    ·    filtered" : "");
        }
    }

    private void RefreshOutline(DiskEntry root)
    {
        var outline = new List<ProjectedRow>();
        var pending = new Stack<ProjectedRow>();
        pending.Push(new(root, 0));
        while (pending.TryPop(out var row))
        {
            outline.Add(row);
            if (_expanded.Contains(row.Entry))
                foreach (var child in Sorted(row.Entry.Children!.Where(entry => entry.IsDirectory)).Reverse())
                    pending.Push(new(child, row.Depth + 1));
        }
        _treeRows.Items = [.. outline];
        _tree.ItemCount = outline.Count;
        _tree.Refresh();
    }

    private sealed record NavigationState(DiskEntry Folder, string Query, double TreeRow, double TableRow,
        Metric Metric, bool Spatial, float Angle, float Pitch);

    private void Navigate(DiskEntry? entry)
    {
        if (entry == null || entry == _folder || _navigateTo != null) return;
        if (_folder != null)
        {
            int row = Density.RowHeight;
            _history.Push(new(_folder, _query, _tree.Offset / row, _table.Offset / row, _metric, _in3D, _angle, _pitch));
        }
        _navigateTo = entry;
        DuxelApp.RequestFrame();
    }

    private void Back()
    {
        if (_navigateTo != null) return;
        if (_history.TryPop(out var previous))
        {
            _restore = previous;
            _navigateTo = previous.Folder;
            _metric = previous.Metric;
            _in3D = previous.Spatial;
            _angle = previous.Angle;
            _pitch = previous.Pitch;
        }
        else _navigateTo = _folder?.Parent;
        DuxelApp.RequestFrame();
    }

    private IOrderedEnumerable<DiskEntry> Sorted(IEnumerable<DiskEntry> entries) => _metric == Metric.Name
        ? entries.OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ThenBy(entry => entry.Name, StringComparer.Ordinal)
        : entries.OrderByDescending(entry => Value(entry, _metric)).ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Name, StringComparer.Ordinal);

    private static long Value(DiskEntry entry, Metric metric) => metric switch
    {
        Metric.Logical => entry.LogicalBytes,
        Metric.Files => entry.FileCount,
        _ => entry.AllocatedBytes
    };

    private void Activate(DiskEntry entry)
    {
        if (entry.IsDirectory)
            Navigate(entry);
        else
            _selectedText = $"{DisplayText.Safe(entry.FullPath)}   |   {entry.LogicalBytes:N0} B file size   |   {entry.AllocatedBytes:N0} B allocated";
        DuxelApp.RequestFrame();
    }

    private static string Bytes(long size)
    {
        ReadOnlySpan<string> units = ["B", "KiB", "MiB", "GiB", "TiB", "PiB", "EiB"];
        var display = (double)size;
        var unit = 0;
        while (display >= 1024 && unit < units.Length - 1)
        {
            display /= 1024;
            unit++;
        }
        return string.Create(CultureInfo.CurrentCulture, $"{display:0.##} {units[unit]}");
    }

    public void Dispose()
    {
        if (_stop is { } stop)
        {
            stop.Cancel();
            var task = _scanTask;
            if (task is not null)
                _ = task.ContinueWith(finished =>
                {
                    _ = finished.Exception;
                    stop.Dispose();
                }, TaskScheduler.Default);
            else
                stop.Dispose();
        }
        _mapFolder.Dispose();
        _tree.Dispose();
        _table.Dispose();
        _compactTools.Dispose();
        _normalTools.Dispose();
        _driveMenu?.Dispose();
        foreach (var drive in _drives) drive.Button.Dispose();
        _selectionInfo.Dispose();
    }

    private sealed record ProgressReading(ScanProgress Value);
    private readonly record struct ProjectedRow(DiskEntry Entry, int Depth);
    private static UiWidget Right(UiWidget value, float width) =>
        Dux.SizedBox(Dux.Align(value, new UiAlignment(1, 0), heightFactor: 1), width: width);

    private static UiRow DetailColumns(UiWidget name, UiWidget allocated, UiWidget logical, UiWidget count, UiWidget share) =>
        Dux.Row(new(Spacing: 5, CrossAxisAlignment: UiCrossAxisAlignment.Center),
            Dux.Expanded(name), Right(allocated, 100), Right(logical, 98),
            Right(count, 70), Right(share, 68));

    private sealed class Rows(DiskDashboard owner, bool outline) : IUiVirtualListSource
    {
        public ProjectedRow[] Items { get; set; } = [];
        public int Generation { get; set; }
        public string GetKey(int index)
        {
            var entry = Items[index].Entry;
            return string.Create(CultureInfo.InvariantCulture,
                $"{Generation}:{entry.Id}:{owner._compact}:{outline && owner._expanded.Contains(entry)}:{entry == owner._folder}");
        }
        public UiWidget Create(int index) => owner._compact
            ? new Row<UiFluentType200>(owner, outline, Items[index])
            : new Row<UiFluentType300>(owner, outline, Items[index]);
        public void Bind(UiWidget widget, int index) => ((IRow)widget).Item = Items[index];
    }

    private interface IRow { ProjectedRow Item { set; } }

    private sealed class Row<TMetrics> : UiWidget, IRow where TMetrics : IUiTypographyMetrics
    {
        private readonly DiskDashboard _owner;
        private readonly UiButton<UiReleaseButtonBehavior, RowNamePresentation<TMetrics>> _button;
        private readonly UiButton<UiReleaseButtonBehavior, BranchPresentation>? _toggle;
        private readonly UiSizedBox? _indent;
        private readonly UiRow _layout;
        private ProjectedRow _item;
        private string _allocated = "";
        private string _logical = "";
        private string _count = "";
        private string _share = "";

        public Row(DiskDashboard owner, bool outline, ProjectedRow item)
        {
            _owner = owner;
            var entry = item.Entry;
            bool open = outline && owner._expanded.Contains(entry);
            bool selected = entry == owner._folder;
            var symbol = !entry.IsDirectory ? RowSymbols.File :
                entry.Parent == null && Path.GetPathRoot(entry.Name) == entry.Name ?
                    (selected ? RowSymbols.SelectedDrive : RowSymbols.Drive) :
                selected ? RowSymbols.Selected : open ? RowSymbols.Open : RowSymbols.Closed;
            _button = new("", () => _owner.Activate(_item.Entry)) { Content = new(symbol) };
            var nameCell = FluentCommands.Hint(_button, DisplayText.Safe(entry.Name));
            var type = owner._compact ? Text.Caption1 : Text.Body1;
            var branchSize = owner._compact ? 22 : 28;
            var options = new UiFlexOptions(Spacing: 5, CrossAxisAlignment: UiCrossAxisAlignment.Center);
            if (outline)
            {
                _indent = Dux.SizedBox(width: 0);
                if (entry.FolderCount > 0)
                    _toggle = new("", () => { _owner._toggleNode = _item.Entry; DuxelApp.RequestFrame(); })
                    {
                        Content = new(open ? RowSymbols.Open : RowSymbols.Closed, IconOnly: true),
                        Size = new(branchSize, branchSize)
                    };
                _layout = Dux.Row(options with { Spacing = 2 }, _indent, Dux.SizedBox(_toggle, width: branchSize), Dux.Expanded(nameCell),
                    Right(Fluent.Text(type, () => _allocated), owner._compact ? 82 : 92), Dux.SizedBox(width: 6));
            }
            else
            {
                _layout = DetailColumns(nameCell, Fluent.Text(type, () => _allocated),
                    Fluent.Text(type, () => _logical), Fluent.Text(type, () => _count),
                    Fluent.Text(type, () => _share));
            }
            Item = item;
        }

        public ProjectedRow Item
        {
            set
            {
                _item = value;
                var entry = value.Entry;
                var name = DisplayText.Safe(entry.Parent is null ? new DirectoryInfo(entry.Name).Name : entry.Name);
                _button.Label = name;
                _button.AccessibleName = entry.Name;
                _button.Size = new(0, _owner.Density.RowHeight - 3);
                if (_indent is not null)
                    _indent.Options = new(Math.Min(value.Depth * _owner.Density.TreeIndent, 72), null);
                if (_toggle is not null)
                {
                    var expanded = _owner._expanded.Contains(entry);
                    _toggle.AccessibleName = (expanded ? "Collapse " : "Expand ") + name;
                }
                var metric = _owner._metric;
                var ratioMetric = metric == Metric.Name ? Metric.Allocated : metric;
                var denominator = _owner._visibleTotal;
                var percent = denominator == 0 ? 0 : (double)Value(entry, ratioMetric) / denominator;
                _allocated = _indent is null ? Bytes(entry.AllocatedBytes) : _owner.MeasureLabel(Value(entry, metric));
                _logical = Bytes(entry.LogicalBytes);
                _count = entry.FileCount.ToString("N0", CultureInfo.CurrentCulture);
                _share = percent.ToString("P1", CultureInfo.CurrentCulture);
            }
        }

        protected override IUiView Build(UiBuildContext context) => context.Child("row", () => _layout);
    }
}
