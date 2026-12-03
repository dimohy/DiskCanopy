using Duxel.Core;

namespace DiskCanopy;

/// <summary>Paints a compact, left-aligned action with Fluent typography and live theme colors.</summary>
internal readonly struct RowNamePresentation : IUiButtonPresentation
{
    public static bool CanRetainMeasurement => true;

    public static UiControlTypographyScope BeginText(UiControlContext context, bool hasText) =>
        context.BeginTypography<UiRegularTypeface, UiFluentType200>(hasText);

    public static UiVector2 Measure(UiControlContext context, UiVector2 textSize, UiVector2 requestedSize) =>
        new(requestedSize.X > 0 ? requestedSize.X : textSize.X + 16,
            requestedSize.Y > 0 ? requestedSize.Y : textSize.Y + 6);

    public static void Paint(UiControlContext context, string text, UiVector2 textSize, UiRect bounds,
        UiButtonInteraction interaction)
    {
        using var clip = context.Clip(bounds);
        var theme = context.Theme;
        if (interaction.Hovered || interaction.Held)
            context.Frame(bounds, interaction.Held ? theme.HeaderActive : theme.HeaderHovered, default, 4, 0);
        if (interaction.FocusVisible)
            context.FocusOutline(bounds, 4);
        var textBounds = new UiRect(bounds.X + 8, bounds.Y, textSize.X, bounds.Height);
        context.TypographyButtonText(text, textBounds, textSize, theme.Text);
    }
}
