using Duxel.Fluent2;
using Duxel.Core;

namespace DiskCanopy;

[UiFluentIcon("folder_open", UiFluentIconStyle.Regular, 20)] internal readonly partial struct OpenFolderIcon;
[UiFluentIcon("hard_drive", UiFluentIconStyle.Regular, 20)] internal readonly partial struct DriveIcon;
[UiFluentIcon("arrow_clockwise", UiFluentIconStyle.Regular, 20)] internal readonly partial struct RescanIcon;
[UiFluentIcon("stop", UiFluentIconStyle.Regular, 20)] internal readonly partial struct StopScanIcon;
[UiFluentIcon("arrow_left", UiFluentIconStyle.Regular, 20)] internal readonly partial struct BackIcon;
[UiFluentIcon("arrow_up", UiFluentIconStyle.Regular, 20)] internal readonly partial struct ParentIcon;
[UiFluentIcon("home", UiFluentIconStyle.Regular, 20)] internal readonly partial struct RootIcon;
[UiFluentIcon("cube", UiFluentIconStyle.Regular, 20)] internal readonly partial struct CubeIcon;
[UiFluentIcon("arrow_reset", UiFluentIconStyle.Regular, 20)] internal readonly partial struct ResetIcon;
[UiFluentIcon("text_density", UiFluentIconStyle.Regular, 20)] internal readonly partial struct DensityIcon;
[UiFluentIcon("panel_bottom", UiFluentIconStyle.Regular, 20)] internal readonly partial struct TableIcon;
[UiFluentIcon("document", UiFluentIconStyle.Regular, 20)] internal readonly partial struct FileIcon;
[UiFluentIcon("checkmark", UiFluentIconStyle.Regular, 20)] internal readonly partial struct ConfirmIcon;
[UiFluentIcon("delete", UiFluentIconStyle.Regular, 20)] internal readonly partial struct RecycleIcon;
[UiFluentIcon("dismiss", UiFluentIconStyle.Regular, 20)] internal readonly partial struct DismissIcon;

internal static partial class FluentCommands
{
    public static UiWidget Command<TIcon>(string name, string help, Action action, float side, bool primary = false)
        where TIcon : IUiButtonIcon
    {
        UiWidget button = primary
            ? new UiButton<UiReleaseButtonBehavior, UiFluentIconButtonPresentation<UiFluentMediumButtonIconSize,
                UiFluentPrimaryButtonAppearance, TIcon, UiButtonIconBefore>>("", action) { Size = new(side, side) }
            : new UiButton<UiReleaseButtonBehavior, UiFluentIconButtonPresentation<UiFluentMediumButtonIconSize,
                UiFluentSubtleButtonAppearance, TIcon, UiButtonIconBefore>>("", action) { Size = new(side, side) };
        button.AccessibleName = name;
        return Hint(button, help);
    }

    public static UiWidget Toggle<TIcon>(string name, string help, UiBinding<bool> state, bool compact)
        where TIcon : IUiButtonIcon
    {
        UiWidget button = compact
            ? new UiToggle<bool, UiBooleanToggleValue, UiReleaseButtonBehavior, IconToggle<TIcon, Small>>("", state)
            : new UiToggle<bool, UiBooleanToggleValue, UiReleaseButtonBehavior, IconToggle<TIcon, Normal>>("", state);
        button.AccessibleName = name;
        return Hint(button, help);
    }

    public static UiWidget Hint(UiWidget widget, string help) =>
        Fluent.Tooltip(widget, help, new UiTooltipOptions { ShowDelaySeconds = .45, UseShowDelayOnHandover = true });

    private interface ISide { static abstract float Side { get; } }
    private readonly struct Small : ISide { public static float Side => Fluent2Density.Compact.Command; }
    private readonly struct Normal : ISide { public static float Side => Fluent2Density.Standard.Command; }

    private readonly struct IconToggle<TIcon, TSize> : IUiTogglePresentation
        where TIcon : IUiButtonIcon where TSize : ISide
    {
        public static UiAccessibilityRole AccessibilityRole => UiAccessibilityRole.Button;
        public static UiToggleLayout Measure(UiControlContext context, UiVector2 textSize, bool hasLabel) =>
            new(new(TSize.Side, TSize.Side), default, default);
        public static UiToggleLayout Arrange(UiControlContext context, UiToggleLayout layout, UiVector2 size) =>
            layout.CenterContent(size);
        public static void Paint(UiControlContext context, string text, UiVector2 textSize, UiRect bounds,
            UiToggleLayout layout, UiButtonInteraction interaction, bool? value)
        {
            var color = UiFluentSubtleButtonAppearance.Paint(context, bounds, interaction);
            if (value == true && context.IsEnabled)
            {
                var colors = context.Theme.ForcedColors;
                var dark = context.FluentColorScheme == UiFluentColorScheme.Dark;
                var fill = dark ? new UiColor(35, 70, 95) : new UiColor(218, 236, 253);
                color = colors?.HighlightText ?? (dark ? new UiColor(134, 209, 255) : new UiColor(0, 83, 154));
                context.Frame(bounds, colors?.Highlight ?? fill, interaction.Hovered ? color : default, 4, 1);
                if (interaction.FocusVisible) context.FocusOutline(bounds, 4);
            }
            TIcon.Paint(context, new(bounds.X + (bounds.Width - 20) / 2, bounds.Y + (bounds.Height - 20) / 2,
                20, 20), color, interaction);
        }
    }
}
