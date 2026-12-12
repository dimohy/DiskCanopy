using Duxel.Core;

namespace DiskCanopy;

[UiFluentIcon("folder", UiFluentIconStyle.Filled, 20)] internal readonly partial struct SolidFolder;
[UiFluentIcon("folder_open", UiFluentIconStyle.Filled, 20)] internal readonly partial struct SolidOpenFolder;
[UiFluentIcon("hard_drive", UiFluentIconStyle.Filled, 20)] internal readonly partial struct SolidDrive;

internal static class RowSymbols
{
    public static readonly UiMenuIcon Closed = UiMenuIcon.Create<SolidFolder, SolidFolder>();
    public static readonly UiMenuIcon Open = UiMenuIcon.Create<SolidOpenFolder, SolidOpenFolder>();
    public static readonly UiMenuIcon File = UiMenuIcon.Create<FileIcon, FileIcon>();
    public static readonly UiMenuIcon Drive = UiMenuIcon.Create<SolidDrive, SolidDrive>();
    public static readonly UiMenuIcon Selected = Open.WithContentVersion(1);
    public static readonly UiMenuIcon SelectedDrive = Drive.WithContentVersion(1);
}

internal readonly struct BranchPresentation : IUiButtonPresentation
{
    public static UiControlTypographyScope BeginText(UiControlContext c, bool hasText) => default;
    public static UiVector2 Measure(UiControlContext c, UiVector2 text, UiVector2 size) => size;
    public static void Paint(UiControlContext c, string text, UiVector2 textSize, UiRect bounds, UiButtonInteraction state)
    {
        var options = new UiTreeOptions(bounds.Height <= 26 ? UiTreeSize.Small : UiTreeSize.Medium);
        UiFluentTreePresentation.PaintRow(c, bounds, bounds, state, true,
            c.ButtonIcon == RowSymbols.Open, false, options);
        if (state.FocusVisible) UiFluentTreePresentation.PaintFocus(c, bounds, options);
    }
}

internal readonly struct RowNamePresentation<TMetrics> : IUiButtonPresentation where TMetrics : IUiTypographyMetrics
{
    public static bool CanRetainMeasurement => true;
    public static UiControlTypographyScope BeginText(UiControlContext context, bool hasText) =>
        context.BeginTypography<UiRegularTypeface, TMetrics>(hasText);

    public static UiVector2 Measure(UiControlContext context, UiVector2 textSize, UiVector2 requestedSize) =>
        new(requestedSize.X > 0 ? requestedSize.X : textSize.X + (context.ButtonIcon.IsEmpty ? 16 : 38),
            requestedSize.Y > 0 ? requestedSize.Y : textSize.Y + 6);

    public static void Paint(UiControlContext context, string text, UiVector2 textSize, UiRect bounds,
        UiButtonInteraction interaction)
    {
        using var clip = context.Clip(bounds);
        var icon = context.ButtonIcon;
        bool selected = icon == RowSymbols.Selected || icon == RowSymbols.SelectedDrive;
        bool dark = context.FluentColorScheme == UiFluentColorScheme.Dark;
        var forced = context.Theme.ForcedColors;
        var color = context.Theme.Text;
        if (selected)
        {
            var fill = forced?.Highlight ?? (dark ? new UiColor(42, 66, 85) : new UiColor(218, 235, 249));
            var accent = forced?.HighlightText ?? (dark ? new UiColor(111, 203, 255) : new UiColor(0, 101, 181));
            context.Frame(bounds, fill, interaction.Hovered ? accent : default, 4, 1);
            context.Frame(new(bounds.X, bounds.Y + 4, 3, bounds.Height - 8), accent, default, 2, 0);
            color = forced?.HighlightText ?? color;
        }
        else
        {
            UiFluentTreePresentation.PaintRow(context, bounds, default, interaction, false, false, false, new());
            if (forced != null && (interaction.Held || interaction.Hovered)) color = forced.Value.HighlightText;
        }

        if (interaction.FocusVisible) context.FocusOutline(bounds, 4);
        float x = bounds.X + 7;
        if (!icon.IsEmpty)
        {
            float edge = bounds.Height > 26 ? 20 : 17;
            var tint = forced != null ? color :
                icon == RowSymbols.Drive || icon == RowSymbols.SelectedDrive ? (dark ? new UiColor(105, 202, 250) : new UiColor(0, 102, 185)) :
                icon == RowSymbols.File ? (dark ? new UiColor(192, 205, 222) : new UiColor(83, 105, 128)) :
                dark ? new UiColor(255, 204, 92) : new UiColor(205, 135, 12);
            icon.Paint(context, new(x, bounds.Y + (bounds.Height - edge) / 2, edge, edge), tint, interaction);
            x += edge + 7;
        }

        float width = bounds.X + bounds.Width - x - 5;
        if (textSize.X > width)
        {
            int min = 0, max = text.Length;
            while (max - min > 1)
            {
                int mid = (min + max) / 2;
                int end = char.IsHighSurrogate(text[mid - 1]) ? mid - 1 : mid;
                if (context.MeasureText(text[..end] + "…").X <= width) min = mid;
                else max = mid;
            }
            if (min > 0 && char.IsHighSurrogate(text[min - 1])) min--;
            text = text[..min] + "…";
            textSize = context.MeasureText(text);
        }
        context.TypographyButtonText(text, new(x, bounds.Y, textSize.X, bounds.Height), textSize, color);
    }
}
