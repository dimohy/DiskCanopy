using Duxel.App;
using Duxel.Core;
using DriveButton = Duxel.Core.UiButton<Duxel.Core.UiReleaseButtonBehavior, DiskCanopy.DrivePresentation>;

namespace DiskCanopy;

internal sealed partial class DiskDashboard
{
    internal sealed record Volume(string Root, string Title, string Capacity, double? Used, bool Enabled = true);

    private readonly Func<IReadOnlyList<Volume>> _readDrives;
    private readonly List<(Volume Info, DriveButton Button)> _drives = [];
    private readonly UiState<bool> _drivesOpen = new(false);
    private Task<IReadOnlyList<Volume>>? _driveTask;
    private UiWidget? _driveMenu;
    private bool _driveMenuCompact;
    private string? _driveError;
    private string? _pendingDrive;
    private UiImageTexture? _logo;

    private static IReadOnlyList<Volume> ListDrives()
    {
        var volumes = new List<Volume>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            var letter = drive.Name.TrimEnd('\\');
            try
            {
                var kind = drive.DriveType;
                if (kind == DriveType.Network)
                {
                    // A mapped share may be offline. Contact it only after the user chooses it.
                    volumes.Add(new(drive.Name, $"{letter}  Network", "Mapped drive", null));
                    continue;
                }
                if (kind is not (DriveType.Fixed or DriveType.Removable or DriveType.Ram)) continue;
                var label = drive.VolumeLabel;
                var title = label.Length == 0 ? letter : $"{letter}  {label}";
                var capacity = drive.TotalSize;
                var free = drive.TotalFreeSpace;
                volumes.Add(new(drive.Name, title, $"{Bytes(free)} free of {Bytes(capacity)}",
                    capacity > 0 ? Math.Clamp(1 - (double)free / capacity, 0, 1) : null));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                volumes.Add(new(drive.Name, letter, "Unavailable", null, false));
            }
        }
        return volumes;
    }

    private void LoadDrives()
    {
        if (_driveTask != null) return;
        _driveTask = Task.Run(_readDrives);
        WakeWhenFinished(_driveTask);
    }

    private void UpdateDrives()
    {
        if (_driveTask is not { IsCompleted: true } task) return;
        _driveTask = null;
        _driveError = task.IsCompletedSuccessfully ? null : task.Exception?.GetBaseException().Message ?? "Unable to list drives.";
        _driveMenu?.Dispose();
        _driveMenu = null;
        foreach (var old in _drives) old.Button.Dispose();
        _drives.Clear();
        if (!task.IsCompletedSuccessfully) return;
        foreach (var drive in task.Result)
        {
            var button = new DriveButton(DisplayText.Safe(drive.Title), () => SwitchDrive(drive.Root))
            {
                AccessibleName = $"Scan {drive.Title}, {drive.Capacity}"
            };
            _drives.Add((drive, button));
        }
    }

    internal void ToggleDrives()
    {
        if (_pickerTask != null) return;
        _drivesOpen.Value = !_drivesOpen.Value;
        DuxelApp.RequestFrame();
    }

    private void SwitchDrive(string path)
    {
        _drivesOpen.Value = false;
        ClosePath();
        if (_scanTask == null) StartScan(path);
        else
        {
            // Do not publish the previous scan's partial results over the new selection.
            _pendingDrive = path;
            _stop!.Cancel();
            _statusText = $"Switching to {path}…";
        }
    }

    private UiWidget DriveMenu()
    {
        if (_driveMenu != null && _driveMenuCompact == _compact) return _driveMenu;
        _driveMenu?.Dispose();
        _driveMenuCompact = _compact;
        const string refresh = "refresh";
        var options = new List<UiMenuOption>();
        foreach (var (info, _) in _drives)
            options.Add(new(info.Root, DisplayText.Safe(info.Title), info.Enabled)
            {
                Icon = RowSymbols.Drive, SecondaryContent = info.Capacity
            });
        if (options.Count == 0)
            options.Add(new("empty", DisplayText.Safe(_driveError ??
                (_driveTask == null ? "No drives found" : "Reading drives…")), false));
        options.Add(UiMenuOption.Separator("divider"));
        options.Add(new(refresh, "Refresh drives") { Icon = UiMenuIcon.Create<RescanIcon, RescanIcon>() });
        var trigger = FluentCommands.Command<DriveIcon>("Switch drive", "Switch drive   Ctrl+G", ToggleDrives, Density.Command);
        return _driveMenu = Fluent.Menu("Drives", trigger, _drivesOpen.Binding, options.ToArray(),
            choice =>
            {
                if (choice == refresh)
                {
                    LoadDrives();
                    _drivesOpen.Value = true;
                }
                else SwitchDrive(choice);
            },
            onDismissRequest: () => _drivesOpen.Value = false, useWindowWorkArea: true,
            options: UiFluentMenuPresentation.DefaultOptions with
            {
                MinimumWidth = 370, MaximumWidth = 540, MaximumHeight = 440,
                ItemHeight = _compact ? 32 : 40, DismissOnBack = true
            });
    }

    private void DrawWelcome(UiImmediateContext ui, CanopyLayout layout)
    {
        bool scanning = _scanTask is not null;

        float width = Math.Min(layout.Status.Width - 32, 560);
        float rowHeight = _compact ? 56 : 68;
        float step = rowHeight + layout.Style.Gutter;
        float panelHeight = Math.Min(_drives.Count * step + 4, Math.Max(step, layout.Tree.Height - 154));
        float x = MathF.Round(layout.Area.X + (layout.Area.Width - width) / 2);
        float y = MathF.Round(layout.ColumnTop + Math.Max(16, (layout.Status.Y - layout.ColumnTop - 110 - panelHeight) * .4f));
        _logo ??= UiImageTexture.LoadFromFile(Path.Combine(AppContext.BaseDirectory, "Assets", "DiskCanopy.png"), new(1881));
        _logo.Prepare(ui, UiImageEffects.Default);
        ui.SetCursorScreenPos(new(x, y));
        ui.Image(_logo.TextureId, new(48, 48));
        var fg = ui.GetStyle().Text;
        ui.PushFontSize(23);
        try { Label(ui, scanning ? "Scanning folders…" : "Explore disk usage", new(x + 62, y, width - 68, 48), fg); }
        finally { ui.PopFontSize(); }

        string instruction = scanning ? DisplayText.Safe(_location.Value) : _driveError != null
            ? DisplayText.Safe(_driveError) : "Choose a folder above or select a drive to scan.";
        Label(ui, instruction, new(x + 4, y + 54, width - 8, 28), fg);
        if (scanning || _drives.Count == 0) return;

        ui.SetCursorScreenPos(new(x, y + 98));
        ui.BeginChild("##local-drives", new(width, panelHeight), false, true, false);
        try
        {
            float rowWidth = ui.GetContentRegionAvail().X;
            var theme = ui.GetStyle();
            var draw = ui.GetWindowDrawList();
            foreach (var (volume, button) in _drives)
            {
                var p = ui.GetCursorScreenPos();
                button.Size = new(rowWidth, rowHeight);
                ui.BeginDisabled(!volume.Enabled || _pickerTask != null);
                button.Render(ui);
                ui.EndDisabled();
                ui.PushFontSize(13);
                try { Label(ui, volume.Capacity, new(p.X + rowWidth - 218, p.Y - 2, 198, rowHeight - 8), fg, true); }
                finally { ui.PopFontSize(); }
                if (volume.Used is double used)
                {
                    var track = new UiRect(p.X + 54, p.Y + rowHeight - 15, rowWidth - 74, 4);
                    var accent = theme.ForcedColors?.Highlight ?? (used >= .9 ? new UiColor(216, 110, 36)
                        : theme.FluentColorScheme == UiFluentColorScheme.Dark ? new UiColor(97, 199, 254) : new UiColor(0, 106, 190));
                    draw.AddRectFilled(track, Divider(ui));
                    draw.AddRectFilled(track with { Width = MathF.Round(track.Width * (float)used) }, accent);
                }
                ui.Dummy(new(1, layout.Style.Gutter));
            }
        }
        finally { ui.EndChild(); }
    }
}

internal readonly struct DrivePresentation : IUiButtonPresentation
{
    public static UiControlTypographyScope BeginText(UiControlContext c, bool hasText) =>
        c.BeginTypography<UiSemiboldTypeface, UiFluentType300>(hasText);
    public static UiVector2 Measure(UiControlContext c, UiVector2 text, UiVector2 size) => size;

    public static void Paint(UiControlContext c, string text, UiVector2 size, UiRect bounds, UiButtonInteraction state)
    {
        var fg = UiFluentSecondaryButtonAppearance.Paint(c, bounds, state);
        SolidDrive.Paint(c, new(bounds.X + 16, bounds.Y + bounds.Height / 2 - 12, 24, 24), fg, state);
        var label = new UiRect(bounds.X + 54, bounds.Y - 5, bounds.Width - 280, bounds.Height);
        using var clip = c.Clip(label);
        c.TypographyButtonText(text, label with { Width = size.X }, size, fg);
    }
}
