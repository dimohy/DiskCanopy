using Duxel.App;
using Duxel.Core;
using Duxel.Fluent2;

namespace DiskCanopy;

[UiFluentIcon("weather_moon", UiFluentIconStyle.Regular, 20)] internal readonly partial struct MoonIcon;
[UiFluentIcon("weather_sunny", UiFluentIconStyle.Regular, 20)] internal readonly partial struct SunIcon;
[UiFluentIcon("desktop", UiFluentIconStyle.Regular, 20)] internal readonly partial struct SystemIcon;

internal enum ThemeMode { Dark, Light, System }

internal readonly struct ThemeCycle : IUiToggleValue<ThemeMode>
{
    public static bool? Checked(ThemeMode mode) => mode == ThemeMode.System ? null : mode == ThemeMode.Light;

    public static ThemeMode Activate(ThemeMode mode) => mode switch
    {
        ThemeMode.Dark => ThemeMode.Light,
        ThemeMode.Light => ThemeMode.System,
        ThemeMode.System => ThemeMode.Dark,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    public static UiCompiledDesign Design(ThemeMode mode, UiSystemColorScheme system) =>
        (Checked(mode) ?? (system == UiSystemColorScheme.Light)) ? Fluent2Theme.Light : Fluent2Theme.Dark;
}

internal static partial class FluentCommands
{
    public static UiTooltip<UiHoverFocusTooltipBehavior, UiFluentTooltipPresentation> ThemeButton(
        UiBinding<ThemeMode> state, bool compact)
    {
        UiWidget button = compact
            ? new UiToggle<ThemeMode, ThemeCycle, UiReleaseButtonBehavior, ThemeIcon<Small>>("Theme", state)
            : new UiToggle<ThemeMode, ThemeCycle, UiReleaseButtonBehavior, ThemeIcon<Normal>>("Theme", state);
        return new(button, "Theme", new() { ShowDelaySeconds = .4, UseShowDelayOnHandover = true });
    }

    private readonly struct ThemeIcon<TSize> : IUiTogglePresentation where TSize : ISide
    {
        public static UiAccessibilityRole AccessibilityRole => UiAccessibilityRole.Button;
        public static UiToggleLayout Measure(UiControlContext context, UiVector2 textSize, bool hasLabel) =>
            new(new(TSize.Side, TSize.Side), default, default);
        public static UiToggleLayout Arrange(UiControlContext context, UiToggleLayout layout, UiVector2 size) =>
            layout.CenterContent(size);
        public static void Paint(UiControlContext context, string text, UiVector2 textSize, UiRect bounds,
            UiToggleLayout layout, UiButtonInteraction interaction, bool? value)
        {
            var ink = UiFluentSubtleButtonAppearance.Paint(context, bounds, interaction);
            var icon = new UiRect(bounds.X + (bounds.Width - 20) / 2, bounds.Y + (bounds.Height - 20) / 2, 20, 20);
            if (value == true) SunIcon.Paint(context, icon, ink, interaction);
            else if (value == false) MoonIcon.Paint(context, icon, ink, interaction);
            else SystemIcon.Paint(context, icon, ink, interaction);
        }
    }
}

internal sealed partial class DiskDashboard
{
    internal ThemeMode Mode { get; private set; }

    internal void CycleTheme() => SetTheme(ThemeCycle.Activate(Mode));

    private void SetTheme(ThemeMode mode)
    {
        Mode = mode;
        DuxelApp.RequestFrame();
    }

    private void DrawThemeButton(UiImmediateContext ui, Tools tools, float x, float y, int side)
    {
        var button = tools.Theme;
        button.Target.AccessibleName = $"Theme · {Mode}";
        button.Text = $"Theme: {Mode}   ·   Switch to {ThemeCycle.Activate(Mode)}   Ctrl+T";
        ui.SetCursorScreenPos(new(x, y));
        button.Render(ui);
        var current = ui.GetStyle(includeRequested: true);
        if (current.ForcedColors.HasValue) return;
        var system = ui.SystemColorScheme ?? (current.FluentColorScheme == UiFluentColorScheme.Dark
            ? UiSystemColorScheme.Dark : UiSystemColorScheme.Light);
        bool light = ThemeCycle.Checked(Mode) ?? system == UiSystemColorScheme.Light;
        if (light == (current.FluentColorScheme == UiFluentColorScheme.Light)) return;
        var center = new UiVector2(x + side / 2f, y + side / 2f);
        ui.RequestTheme(ThemeCycle.Design(Mode, system).Theme, new UiThemeTransition(center));
    }
}
