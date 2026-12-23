using System.Reflection;
using Duxel.Fluent2;
using Duxel.Core;

namespace DiskCanopy;

internal sealed partial class DiskDashboard
{
    internal static readonly string VersionLabel = "v" + typeof(DiskDashboard).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
    internal static string WindowTitle => $"DiskCanopy {VersionLabel}";
    internal const string Credit = "Made by dimohy   ·   Apache 2.0";
    private readonly UiWidget _credit = Fluent.Text(Text.Caption1, Credit);

    private static UiColor Divider(UiImmediateContext ui)
    {
        var theme = ui.GetStyle();
        return theme.ForcedColors?.ButtonText ?? (theme.FluentColorScheme == UiFluentColorScheme.Dark
            ? new UiColor(255, 255, 255, 35) : new UiColor(0, 0, 0, 32));
    }

    private static string Elide(UiImmediateContext ui, string text, float width, bool tail = false)
    {
        if (width < 14) return "";
        if (ui.CalcTextSize(text).X <= width) return text;
        int lo = 0, hi = text.Length;
        string Part(int n)
        {
            if (n > 0 && n < text.Length && char.IsHighSurrogate(text[tail ? text.Length - n - 1 : n - 1])) n--;
            return tail ? "…" + text[^n..] : text[..n] + "…";
        }
        while (hi - lo > 1)
        {
            var mid = (lo + hi) / 2;
            if (ui.CalcTextSize(Part(mid)).X <= width) lo = mid;
            else hi = mid;
        }
        return Part(lo);
    }

    private static void Label(UiImmediateContext ui, string text, UiRect cell, UiColor color, bool right = false)
    {
        var visible = Elide(ui, text, cell.Width);
        ui.DrawTextAligned(cell, visible, color, right ? UiItemHorizontalAlign.Right : UiItemHorizontalAlign.Left,
            UiItemVerticalAlign.Center);
    }

    private void DrawHeaders(UiImmediateContext ui, CanopyLayout layout)
    {
        var d = layout.Style;
        var tree = layout.Tree;
        var map = layout.Map;
        var t = layout.Table;
        var theme = ui.GetStyle();
        var fg = theme.Text;
        var sub = theme.ForcedColors?.ButtonText ?? (theme.FluentColorScheme == UiFluentColorScheme.Dark
            ? new UiColor(198, 202, 207) : new UiColor(75, 80, 88));
        var draw = ui.GetWindowDrawList();
        var divider = Divider(ui);
        ui.PushFontSize(d.RowTextSize + 1);
        try
        {
            Label(ui, "Folders", new(tree.X + 5, layout.ColumnTop, tree.Width - 105, d.HeaderHeight), fg);
            Label(ui, _metric switch { Metric.Files => "Files", Metric.Logical => "Size", _ => "Allocated" },
                new(tree.X + tree.Width - 110, layout.ColumnTop, 101, d.HeaderHeight), sub, true);
            draw.AddRectFilled(new(tree.X, tree.Y - 1, tree.Width, 1), divider);
            var caption = _in3D ? $"3D treemap  ·  {_zoom.Factor:P0}" : "Treemap";
            Label(ui, caption, new(map.X + 4, layout.ColumnTop, 155, d.HeaderHeight), fg);
            float summary = 162;
            if (_in3D)
            {
                var picker = (_compact ? _compactTools : _normalTools).HeightPicker;
                ui.SetCursorScreenPos(new(map.X + summary, layout.ColumnTop + (d.HeaderHeight - d.InputHeight) / 2 - 3));
                picker.Render(ui);
                _listOpen |= picker.IsOpen;
                summary += picker.Options.Width + 8;
            }
            float room = map.Width - summary - 6;
            // Drop the item count before cutting it off.
            int part = _mapSummary.LastIndexOf("  ·  ", StringComparison.Ordinal);
            var total = part > 0 && ui.CalcTextSize(_mapSummary).X > room ? _mapSummary[..part] : _mapSummary;
            Label(ui, total, new(map.X + summary, layout.ColumnTop, room, d.HeaderHeight), sub, true);
            if (_details)
            {
                float y = t.Y - d.HeaderHeight;
                draw.AddRectFilled(new(t.X, t.Y - 1, t.Width, 1), divider);
                float x = t.X + t.Width - 9;
                void Header(string text, float width)
                {
                    Label(ui, text, new(x - width, y, width, d.HeaderHeight), sub, true);
                    x -= width + 5;
                }
                Header("Share", 68);
                Header("Files", 70);
                Header("File size", 98);
                Header("Allocated", 100);
                Label(ui, "Name", new(t.X + 8, y, x - t.X - 8, d.HeaderHeight), sub);
            }
        }
        finally { ui.PopFontSize(); }
    }

    private void DrawStatus(UiImmediateContext ui, CanopyLayout layout)
    {
        var s = layout.Status;
        var draw = ui.GetWindowDrawList();
        draw.AddRectFilled(new(layout.Area.X, s.Y, layout.Area.Width, 1), Divider(ui));
        var creditSize = _credit.Measure(ui, new(s.Width, s.Height));
        float creditWidth = MathF.Ceiling(creditSize.X) + 4;
        var creditLine = s;
        bool busy = IsScanning;
        if (busy)
        {
            _activity.Color = _waiting || _stop!.IsCancellationRequested ? UiProgressColor.Warning : UiProgressColor.Brand;
            _activity.Size = new(layout.Area.Width, 3);
            ui.SetCursorScreenPos(new(layout.Area.X, s.Y));
            _activity.Render(ui);
            // Keep the elapsed time honest even when motion is reduced and I/O blocks.
            ui.RequestFrameAt(ui.GetTime() + .25);
            float line = _compact ? 22 : 26;
            var path = new UiRect(s.X + 16, s.Y + s.Height - line - 2, s.Width - 29, line);
            creditLine = path;
            path = path with { Width = path.Width - creditWidth - 9 };
            ui.PushFontSize(12);
            try
            {
                var hint = _stop?.IsCancellationRequested == false ? "Esc to stop     |" : "";
                var text = Elide(ui, _lastPath, path.Width - ui.CalcTextSize(hint).X - 18, tail: true);
                var theme = ui.GetStyle();
                var secondary = theme.ForcedColors?.ButtonText ?? (theme.FluentColorScheme == UiFluentColorScheme.Dark
                    ? new UiColor(198, 202, 207) : new UiColor(75, 80, 88));
                Label(ui, text, path, secondary);
                Label(ui, hint, path, secondary, true);
            }
            finally { ui.PopFontSize(); }
            s = s with { Y = s.Y + 3, Height = s.Height - line - 3 };
        }
        ui.SetCursorScreenPos(new(s.X + s.Width - creditWidth, creditLine.Y + MathF.Floor((creditLine.Height - creditSize.Y) / 2)));
        _credit.Render(ui);
        bool error = _result is { ErrorCount: > 0 } || _result is { Cancelled: true };
        var dot = ui.GetStyle().ForcedColors?.ButtonText ?? (busy && !_waiting ? new UiColor(40, 146, 235)
            : error || busy ? new UiColor(206, 136, 48) : new UiColor(32, 158, 104));
        draw.AddRectFilled(new(s.X + 3, s.Y + s.Height / 2 - 3, 6, 6), dot);
        string view = _compact ? "Compact" : "Standard";
        string suffix = _in3D ? "Drag to turn   ·   Wheel to zoom   ·   F9 for height" : "Click to open   ·   Right-click for menu";
        string side = busy ? view : _folder != null && s.Width >= 1170
            ? $"{suffix}     |     {view}     |" : $"{view}     |";
        float space;
        ui.PushFontSize(12);
        try
        {
            var labelWidth = ui.CalcTextSize(side).X + 8;
            space = labelWidth + (busy ? 0 : creditWidth + 9);
            Label(ui, side, new(s.X + s.Width - space, s.Y + 1, labelWidth - 3, s.Height), ui.GetStyle().Text, true);
        }
        finally { ui.PopFontSize(); }
        var message = busy ? _statusText : _notice.Length != 0 ? _notice : _selectedText.Length != 0 ? _selectedText :
            _hoverText.Length != 0 ? _hoverText : _statusText;
        _visibleStatus = Elide(ui, DisplayText.Safe(message), s.Width - space - 20, tail: !busy && message != _statusText);
        ui.SetCursorScreenPos(new(s.X + 16, s.Y + (s.Height - 20) / 2));
        _selectionInfo.Render(ui);
    }
}
