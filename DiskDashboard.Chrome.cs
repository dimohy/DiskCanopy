using Duxel.Fluent2;
using Duxel.App;
using Duxel.Core;

namespace DiskCanopy;

internal sealed partial class DiskDashboard
{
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
            var caption = _in3D ? "3D treemap" : "Treemap";
            Label(ui, caption, new(map.X + 4, layout.ColumnTop, 120, d.HeaderHeight), fg);
            Label(ui, _mapSummary, new(map.X + 126, layout.ColumnTop, map.Width - 132, d.HeaderHeight), sub, true);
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
        bool busy = _scanTask is not null;
        bool error = _result is { ErrorCount: > 0 } || _result is { Cancelled: true };
        var dot = ui.GetStyle().ForcedColors?.ButtonText ?? (busy ? new UiColor(40, 146, 235)
            : error ? new UiColor(206, 136, 48) : new UiColor(32, 158, 104));
        draw.AddRectFilled(new(s.X + 3, s.Y + s.Height / 2 - 3, 6, 6), dot);
        string view = _compact ? "Compact" : "Standard";
        string suffix = _in3D ? "Drag to orbit   ·   Right-click to go back" : "Click to open   ·   Right-click to go back";
        const string credit = "Made by dimohy   ·   Apache 2.0";
        string side = _folder != null && s.Width >= 1170 ? $"{suffix}     |     {view}     |     {credit}" : $"{view}     |     {credit}";
        float space;
        ui.PushFontSize(12);
        try
        {
            space = ui.CalcTextSize(side).X + 8;
            Label(ui, side, new(s.X + s.Width - space, s.Y + 1, space - 3, s.Height), ui.GetStyle().Text, true);
        }
        finally { ui.PopFontSize(); }
        var message = busy ? _statusText : _selectedText.Length != 0 ? _selectedText :
            _hoverText.Length != 0 ? _hoverText : _statusText;
        _visibleStatus = Elide(ui, DisplayText.Safe(message), s.Width - space - 20, tail: !busy && message != _statusText);
        ui.SetCursorScreenPos(new(s.X + 16, s.Y + (s.Height - 20) / 2));
        _selectionInfo.Render(ui);
    }
}
