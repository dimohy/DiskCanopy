using System.Globalization;
using Duxel.App;
using Duxel.Core;
using NameButton = Duxel.Core.UiButton<Duxel.Core.UiReleaseButtonBehavior, DiskCanopy.RowNamePresentation>;

namespace DiskCanopy;

internal sealed class DiskDashboard : IDisposable
{
    private enum Metric { Allocated, Logical, Files, Name }

    private readonly UiState<string> _location = new("");
    private readonly IUiView _open;
    private readonly IUiView _scan;
    private readonly IUiView _cancel;
    private readonly IUiView _up;
    private readonly IUiView _summary;
    private readonly IUiView _status;
    private readonly IUiView _heading;
    private readonly UiWidget _selectionInfo;
    private readonly UiWidget _pathInput;
    private readonly UiWidget _search;
    private readonly UiWidget _metricPicker;
    private readonly UiWidget _densityToggle;
    private readonly UiWidget _title = Fluent.Text(Text.Title2, "DiskCanopy");
    private readonly UiWidget _chartCaption = Fluent.Text(Text.Caption1Strong, "SPACE DISTRIBUTION");
    private readonly UiVirtualList<Rows> _tree;
    private readonly UiVirtualList<Rows> _table;
    private readonly Rows _treeRows;
    private readonly Rows _tableRows;
    private readonly UiSizedBox _outlinePanel;
    private readonly UiRow _panels;
    private readonly HashSet<DiskEntry> _expanded = [];
    private Task<ScanResult>? _scanTask;
    private Task<IReadOnlyList<string>>? _pickerTask;
    private CancellationTokenSource? _stop;
    private ScanResult? _result;
    private DiskEntry? _folder;
    private ProgressReading? _progress;
    private DiskEntry? _navigateTo;
    private DiskEntry? _toggleNode;
    private bool _compact = true;
    private bool _needsProjection;
    private bool _needsOutline;
    private bool _needsChart;
    private string _query = "";
    private string _summaryText = "Choose a folder or enter a drive to see what uses its space.";
    private string _statusText = "Ready";
    private string _headingText = "";
    private string _selectedText = "";
    private Metric _metric = Metric.Allocated;
    private ChartPart[] _parts = [];

    public IUiView View { get; }

    public DiskDashboard(string? initialPath)
    {
        _open = Fluent.Button("Choose folder", PickFolder);
        _scan = Dux.PrimaryButton("Scan", () => StartScan(_location.Value));
        _cancel = Fluent.Button("Stop", CancelScan);
        _up = Fluent.Button("Parent folder", () => _navigateTo = _folder?.Parent);
        _summary = Fluent.Text(Text.Body1, () => _summaryText);
        _status = Fluent.Text(Text.Caption1, () => _statusText);
        _heading = Fluent.Text(Text.Caption1, () => _headingText);
        _selectionInfo = Fluent.Text(Text.Caption1, () => _selectedText);
        var input = Fluent.Input("##scan-location", _location.Binding, 32767, 390);
        input.Options = new(Placeholder: @"Folder or drive, e.g. C:\Projects");
        _pathInput = input;
        _pathInput.AccessibleName = "Folder path";
        _search = Fluent.SearchBox("Filter current folder", new UiBinding<string>(() => _query, query =>
        {
            _query = query;
            _needsProjection = true;
        }));
        _metricPicker = Fluent.Select("Measure by", new UiBinding<string?>(() => _metric.ToString(), value =>
        {
            if (Enum.TryParse<Metric>(value, out var metric))
            {
                _metric = metric;
                _needsProjection = _needsOutline = _needsChart = true;
            }
        }), [new("Allocated", "Allocated size"), new("Logical", "File size"), new("Files", "File count"), new("Name", "Name")]);
        _treeRows = new Rows(this, outline: true);
        _tableRows = new Rows(this, outline: false);
        _tree = Dux.VirtualList(_treeRows, 0, new(26, Overscan: 2, MaxRealizedItems: 96));
        _table = Dux.VirtualList(_tableRows, 0, new(26, Overscan: 2, MaxRealizedItems: 96));
        _tree.AccessibleName = "Folder outline";
        _table.AccessibleName = "Folder contents";
        var columns = new UiFlexOptions(Spacing: 5, MainAxisSize: UiMainAxisSize.Min,
            CrossAxisAlignment: UiCrossAxisAlignment.Stretch);
        var header = DetailColumns(Fluent.Text(Text.Caption1Strong, "NAME"),
            Fluent.Text(Text.Caption1Strong, "ALLOCATED"), Fluent.Text(Text.Caption1Strong, "FILE SIZE"),
            Fluent.Text(Text.Caption1Strong, "FILES"), Fluent.Text(Text.Caption1Strong, "SHARE"));
        _outlinePanel = Dux.SizedBox(Dux.Column(columns, Fluent.Text(Text.Caption1Strong, "FOLDER OUTLINE"), _tree),
            width: 240);
        _panels = Dux.Row(new(Spacing: 12), _outlinePanel, Dux.Expanded(Dux.Column(columns, header, _table)));
        _densityToggle = Fluent.ToggleButton("Compact rows", new UiBinding<bool>(() => _compact, value =>
        {
            _compact = value;
            _tree.Refresh();
            _table.Refresh();
        }));
        View = Dux.View(Render).Padding(16, 12);
        if (initialPath is not null)
            StartScan(initialPath);
    }

    private void Render(UiImmediateContext ui)
    {
        CompleteBackgroundWork();
        ApplyNavigation();

        var available = ui.GetContentRegionAvail();
        var width = Math.Max(1, available.X);
        ui.PushStyleVar(UiStyleVar.ItemSpacing, new UiVector2(8, _compact ? 6 : 10));
        try
        {
            _title.Render(ui);
            _summary.Render(ui);

            ui.BeginDisabled(_scanTask is not null || _pickerTask is not null);
            _open.Render(ui);
            ui.SameLine();
            _pathInput.Render(ui);
            ui.SameLine();
            _scan.Render(ui);
            ui.EndDisabled();
            ui.SameLine();
            ui.BeginDisabled(_scanTask is null || _stop?.IsCancellationRequested == true);
            _cancel.Render(ui);
            ui.EndDisabled();

            _status.Render(ui);
            if (_folder is null)
                return;

            ui.Separator();
            _metricPicker.Render(ui);
            ui.SameLine();
            _search.Render(ui);
            ui.SameLine();
            _densityToggle.Render(ui);
            ui.BeginDisabled(_folder.Parent is null);
            _up.Render(ui);
            ui.EndDisabled();
            ui.SameLine();
            _heading.Render(ui);

            var outlineWidth = Math.Clamp(width * .23f, 158, 258);
            var detailsWidth = Math.Max(1, width - outlineWidth - 12);
            var rowExtent = _compact ? 26 : 34;
            var remaining = ui.GetContentRegionAvail().Y;
            var listHeight = Math.Max(66, remaining - 162);
            _outlinePanel.Options = new(outlineWidth, null);
            ConfigureList(_tree, outlineWidth, listHeight, rowExtent);
            ConfigureList(_table, detailsWidth, listHeight, rowExtent);
            _panels.Render(ui);
            ui.Separator();
            _chartCaption.Render(ui);
            DrawDistribution(ui, width);
            if (_selectedText.Length != 0)
                _selectionInfo.Render(ui);
        }
        finally
        {
            ui.PopStyleVar();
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

        _location.Value = path;
        _statusText = "Scanning folder…";
        _progress = null;
        _stop = new CancellationTokenSource();
        var token = _stop.Token;
        _scanTask = Task.Run(() => DiskScan.Run(path, token, value =>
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
        _stop?.Cancel();
        _statusText = "Stopping scan…";
    }

    private void CompleteBackgroundWork()
    {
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

        _result = result;
        _treeRows.Generation++;
        _tableRows.Generation++;
        _expanded.Clear();
        _expanded.Add(result.Root);
        _query = "";
        _navigateTo = result.Root;
        _summaryText = $"{Bytes(result.Root.AllocatedBytes)} allocated   ·   {Bytes(result.Root.LogicalBytes)} file size"
            + $"   ·   {result.Root.FileCount:N0} files   ·   {result.Root.FolderCount:N0} folders";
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
            _selectedText = "";
            _query = "";
            for (var parent = next.Parent; parent is not null; parent = parent.Parent)
                _expanded.Add(parent);
            _headingText = next.FullPath;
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
            RefreshChart(_folder);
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

    private void RefreshChart(DiskEntry folder)
    {
        var chartMetric = _metric == Metric.Name ? Metric.Allocated : _metric;
        var top = new PriorityQueue<DiskEntry, long>(8);
        foreach (var child in folder.Children!)
        {
            var value = Value(child, chartMetric);
            if (value <= 0)
                continue;
            if (top.Count < 7)
                top.Enqueue(child, value);
            else
                top.EnqueueDequeue(child, value);
        }
        var largest = top.UnorderedItems.Select(item => item.Element)
            .OrderByDescending(entry => Value(entry, chartMetric)).ThenBy(entry => entry.Name, StringComparer.Ordinal)
            .Select(e => new ChartPart(e.Name, Value(e, chartMetric), e)).ToList();
        var other = Value(folder, chartMetric) - largest.Sum(part => part.Value);
        if (other > 0)
            largest.Add(new("Other", other, null));
        _parts = [.. largest];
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

    private void DrawDistribution(UiImmediateContext ui, float width)
    {
        var start = ui.GetCursorScreenPos();
        const float height = 84;
        var total = _parts.Sum(part => part.Value);
        if (total == 0)
        {
            ui.TextUnformatted("No usage to display for this measure.");
            return;
        }

        ui.Dummy(new(width, height));
        DrawChartRange(ui, new(start.X, start.Y, width, height), 0, _parts.Length, total);
    }

    private void DrawChartRange(UiImmediateContext ui, UiRect bounds, int first, int end, long total)
    {
        if (end - first == 1)
        {
            DrawChartTile(ui, bounds, first);
            return;
        }

        var middle = first + 1;
        var leftTotal = _parts[first].Value;
        while (middle < end - 1 && leftTotal < total / 2)
            leftTotal += _parts[middle++].Value;
        var ratio = (float)((double)leftTotal / total);
        var horizontal = bounds.Width >= bounds.Height * 1.7f;
        if (horizontal)
        {
            var split = bounds.Width * ratio;
            DrawChartRange(ui, bounds with { Width = split }, first, middle, leftTotal);
            DrawChartRange(ui, bounds with { X = bounds.X + split, Width = bounds.Width - split }, middle, end, total - leftTotal);
        }
        else
        {
            var split = bounds.Height * ratio;
            DrawChartRange(ui, bounds with { Height = split }, first, middle, leftTotal);
            DrawChartRange(ui, bounds with { Y = bounds.Y + split, Height = bounds.Height - split }, middle, end, total - leftTotal);
        }
    }

    private void DrawChartTile(UiImmediateContext ui, UiRect tile, int index)
    {
        if (tile.Width < 3 || tile.Height < 3)
            return;
        var box = tile with { Width = tile.Width - 2, Height = tile.Height - 2 };
        var draw = ui.GetWindowDrawList();
        var theme = ui.GetStyle();
        var part = _parts[index];
        draw.AddRectFilled(box, theme.ForcedColors.HasValue ? theme.Header : ChartColors[index]);
        var color = theme.ForcedColors.HasValue ? theme.Text : new UiColor(255, 255, 255);
        if (box.Height >= 22 && ui.CalcTextSize(part.Label).X <= box.Width - 14)
        {
            draw.PushClipRect(box);
            draw.AddText(new(box.X + 7, box.Y + 5), color, part.Label);
            draw.PopClipRect();
        }

        if (part.Entry is { } entry && ui.IsMouseClicked(0) &&
            ui.IsMouseHoveringRect(new(box.X, box.Y), new(box.X + box.Width, box.Y + box.Height)))
            Activate(entry);
    }

    private void Activate(DiskEntry entry)
    {
        if (entry.IsDirectory)
            _navigateTo = entry;
        else
            _selectedText = $"{entry.FullPath}   |   {entry.LogicalBytes:N0} B file size   |   {entry.AllocatedBytes:N0} B allocated";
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
        _panels.Dispose();
        _pathInput.Dispose();
        _search.Dispose();
        _metricPicker.Dispose();
        _densityToggle.Dispose();
        _selectionInfo.Dispose();
        _title.Dispose();
        _chartCaption.Dispose();
        foreach (var view in new[] { _open, _cancel, _up, _summary, _heading, _status })
            (view as IDisposable)?.Dispose();
    }

    private sealed record ProgressReading(ScanProgress Value);
    private readonly record struct ProjectedRow(DiskEntry Entry, int Depth);
    private readonly record struct ChartPart(string Label, long Value, DiskEntry? Entry);
    private static readonly UiColor[] ChartColors =
    [
        new(28, 87, 182), new(0, 112, 121), new(130, 70, 153), new(129, 80, 40),
        new(40, 109, 74), new(138, 60, 92), new(68, 86, 140), new(92, 99, 111)
    ];

    private static UiRow DetailColumns(UiWidget name, UiWidget allocated, UiWidget logical, UiWidget count, UiWidget share) =>
        Dux.Row(new(Spacing: 5, CrossAxisAlignment: UiCrossAxisAlignment.Center),
            Dux.Expanded(name), Dux.SizedBox(allocated, width: 100), Dux.SizedBox(logical, width: 98),
            Dux.SizedBox(count, width: 70), Dux.SizedBox(share, width: 68));

    private sealed class Rows(DiskDashboard owner, bool outline) : IUiVirtualListSource
    {
        public ProjectedRow[] Items { get; set; } = [];
        public int Generation { get; set; }
        public string GetKey(int index) => string.Create(CultureInfo.InvariantCulture, $"{Generation}:{Items[index].Entry.Id}");
        public UiWidget Create(int index) => new Row(owner, outline, Items[index]);
        public void Bind(UiWidget widget, int index) => ((Row)widget).Item = Items[index];
    }

    private sealed class Row : UiWidget
    {
        private readonly DiskDashboard _owner;
        private readonly NameButton _button;
        private readonly UiFluentButton? _toggle;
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
            _button = new("", () => _owner.Activate(_item.Entry));
            var options = new UiFlexOptions(Spacing: 5, CrossAxisAlignment: UiCrossAxisAlignment.Center);
            if (outline)
            {
                _indent = Dux.SizedBox(width: 0);
                if (item.Entry.Children!.Any(child => child.IsDirectory))
                    _toggle = Fluent.Button("", () => { _owner._toggleNode = _item.Entry; DuxelApp.RequestFrame(); });
                _layout = Dux.Row(options, _indent, Dux.SizedBox(_toggle, width: 26), Dux.Expanded(_button));
            }
            else
            {
                _layout = DetailColumns(_button, Fluent.Text(Text.Caption1, () => _allocated),
                    Fluent.Text(Text.Caption1, () => _logical), Fluent.Text(Text.Caption1, () => _count),
                    Fluent.Text(Text.Caption1, () => _share));
            }
            Item = item;
        }

        public ProjectedRow Item
        {
            set
            {
                _item = value;
                var entry = value.Entry;
                var name = entry.Parent is null ? new DirectoryInfo(entry.Name).Name : entry.Name;
                _button.Label = name;
                _button.AccessibleName = entry.Name;
                _button.Size = new(0, (_owner._compact ? 26 : 34) - 3);
                if (_indent is not null)
                    _indent.Options = new(Math.Min(value.Depth, 10) * 10, null);
                if (_toggle is not null)
                {
                    var expanded = _owner._expanded.Contains(entry);
                    _toggle.Label = expanded ? "−" : "+";
                    _toggle.AccessibleName = (expanded ? "Collapse " : "Expand ") + name;
                    _toggle.Size = new(26, (_owner._compact ? 26 : 34) - 3);
                }
                var metric = _owner._metric;
                var ratioMetric = metric == Metric.Name ? Metric.Allocated : metric;
                var denominator = _owner._folder is { } folder ? Value(folder, ratioMetric) : 0;
                var percent = denominator == 0 ? 0 : (double)Value(entry, ratioMetric) / denominator;
                _allocated = Bytes(entry.AllocatedBytes);
                _logical = Bytes(entry.LogicalBytes);
                _count = entry.FileCount.ToString("N0", CultureInfo.CurrentCulture);
                _share = percent.ToString("P1", CultureInfo.CurrentCulture);
            }
        }

        protected override IUiView Build(UiBuildContext context) => context.Child("row", () => _layout);
    }
}
