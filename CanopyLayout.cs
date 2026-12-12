using Duxel.Core;
using Duxel.Fluent2;

namespace DiskCanopy;

internal readonly record struct CanopyLayout(UiRect Area, UiRect Tree, UiRect Map, UiRect Table, UiRect Status,
    UiRect Splitter, UiRect TableSplitter, float ColumnTop, Fluent2Density Style)
{
    internal const float DefaultMap = .66f;

    public static CanopyLayout Create(UiImmediateContext ui, UiRect content, Fluent2Density style, bool ready,
        ref float? treeFraction, ref float mapFraction, bool details, bool scanning)
    {
        float x = content.X + style.WindowPadding;
        float width = Math.Max(1, content.Width - 2 * style.WindowPadding);
        float top = content.Y + style.ToolbarHeight;
        float footer = style.IsCompact ? 28 : 36;
        if (scanning) footer += style.IsCompact ? 22 : 26;
        var status = new UiRect(x, content.Y + content.Height - footer, width, footer);
        var body = new UiRect(x, top, width, Math.Max(1, status.Y - top - 4));
        if (!ready) return new(content, body, default, default, status, default, default, top, style);

        // Only the initial width adapts to the monitor. A deliberate resize
        // keeps its proportion across window and density changes until reset.
        float span = Math.Max(1, width - style.Gutter);
        float initial = Math.Min(1, Math.Clamp(span * .28f, style.IsCompact ? 264 : 304, 500) / span);
        float before = treeFraction ?? initial;
        float preferred = before;
        var columns = ui.Splitter("Folder pane width", body, ref preferred,
            new(UiSplitDirection.Columns, 236, 490, style.Gutter, initial));
        if (preferred != before) treeFraction = preferred == initial ? null : preferred;
        UiRect WithHeader(UiRect panel) => panel with
        {
            Y = panel.Y + style.HeaderHeight, Height = Math.Max(1, panel.Height - style.HeaderHeight)
        };
        var tree = WithHeader(columns.First);
        var view = WithHeader(columns.Second);
        if (!details) return new(content, tree, view, default, status, columns.Grip, default, top, style);

        var rows = ui.Splitter("Treemap height", view, ref mapFraction,
            new(UiSplitDirection.Rows, 128, style.HeaderHeight + 3 * style.RowHeight, style.Gutter, DefaultMap));
        return new(content, tree, rows.First, WithHeader(rows.Second), status, columns.Grip, rows.Grip, top, style);
    }
}
