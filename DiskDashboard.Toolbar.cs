using Duxel.Fluent2;
using Duxel.App;
using Duxel.Core;
using static DiskCanopy.FluentCommands;

namespace DiskCanopy;

internal sealed partial class DiskDashboard
{
    private sealed class Tools : IDisposable
    {
        public readonly UiWidget Open, Scan, Stop, Back, Parent, Root, Reset, Views, Confirm, Dismiss;
        public readonly UiFluentSelect MetricPicker, HeightPicker;
        public readonly UiTooltip<UiHoverFocusTooltipBehavior, UiFluentTooltipPresentation> Theme;
        public readonly UiFluentSearchBox Filter;
        public readonly UiWidget Location;
        public readonly UiButton<UiReleaseButtonBehavior, RowNamePresentation<UiFluentType300>> PathButton;
        private readonly Action<float> _resize;
        public void SetInputWidth(float width) => _resize(width);

        public Tools(DiskDashboard owner, bool compact)
        {
            var size = compact ? Fluent2Density.Compact : Fluent2Density.Standard;
            var side = size.Command;
            Open = Command<OpenFolderIcon>("Choose folder", "Choose folder   Ctrl+O", owner.PickFolder, side, primary: true);
            Scan = Command<RescanIcon>("Scan", "Scan again   F5", owner.Rescan, side);
            Stop = Command<StopScanIcon>("Stop", "Stop and keep results   Esc", owner.CancelScan, side);
            Back = Command<BackIcon>("Back", "Previous view   Alt+Left", owner.Back, side);
            Parent = Command<ParentIcon>("Parent folder", "Parent folder   Alt+Up", () => owner.Navigate(owner._folder?.Parent), side);
            Root = Command<RootIcon>("Root", "Scan root   Alt+Home", () => owner.Navigate(owner._result?.Root), side);
            Reset = Command<ResetIcon>("Reset view", "Reset 3D camera", owner.ResetCamera, side);
            Confirm = Command<ConfirmIcon>("Scan path", "Scan this folder   Enter", owner.SubmitPath, side, true);
            Dismiss = Command<DismissIcon>("Cancel path", "Cancel   Esc", owner.ClosePath, side);
            Theme = ThemeButton(new(() => owner.Mode, owner.SetTheme), compact);
            Views = Fluent.Toolbar("View options",
            [
                Toggle<CubeIcon>("3D", "3D view   F8", new(() => owner._in3D, owner.ChangeProjection), compact),
                Toggle<TableIcon>("Show details", "Details table   Ctrl+D", new(() => owner._details, value => owner._details = value), compact),
                Toggle<DensityIcon>("Compact rows", "Compact mode   Ctrl+Shift+C",
                    new(() => owner._compact, owner.SetCompact), compact)
            ], size.Toolbar);
            MetricPicker = Fluent.Select("Measure by", new UiBinding<string?>(() => owner._metric.ToString(), value =>
            {
                if (Enum.TryParse<Metric>(value, out var metric))
                    owner.SetMetric(metric);
            }), [new("Allocated", "Allocated size"), new("Logical", "File size"), new("Files", "File count"), new("Name", "Name")],
                new(Width: compact ? 144 : 164, Size: size.DropdownSize,
                    Appearance: UiInputAppearance.FilledDarker));
            HeightPicker = Fluent.Select("Column height", new UiBinding<string?>(() => owner._height.ToString(), value =>
            {
                if (Enum.TryParse<HeightMeasure>(value, out var height)) owner.SetHeight(height);
            }), [new("Size", "Height: size"), new("Files", "Height: files"), new("Age", "Height: last change")],
                new(Width: compact ? 172 : 204, Size: size.DropdownSize, Appearance: UiInputAppearance.FilledDarker));
            Filter = Fluent.SearchBox("Filter current folder", new UiBinding<string>(() => owner._query, owner.FilterFolder),
                options: new UiSearchBoxOptions(Width: 176, Size: size.SearchBoxSize,
                    Appearance: UiInputAppearance.FilledDarker, Placeholder: "Filter folder")
                {
                    DisplayTransformation = DisplayText.EditorGlyphs
                });
            Filter.EscapePressed = () => owner.FilterFolder("");
            PathButton = new("", owner.EditPath) { AccessibleName = "Edit folder path" };
            var editor = new UiInputOptions(Placeholder: "Enter a folder or drive")
            {
                DisplayTransformation = DisplayText.EditorGlyphs,
                KeyboardOptions = new(UiTextImeAction.Go) { OnAction = owner.SubmitPath }
            };
            if (compact)
            {
                var input = new UiInput<UiFluentTextInputBehavior,
                    UiFluentInputPresentation<UiFluentSmallInputSize, UiFluentOutlineInput>>("##location-small", owner._location.Binding, 32767, 320);
                input.Options = editor;
                Location = input;
                _resize = w => input.Width = w;
            }
            else
            {
                var input = Fluent.Input("##location", owner._location.Binding, 32767, 320);
                input.Options = editor;
                Location = input;
                _resize = w => input.Width = w;
            }
            Location.AccessibleName = "Folder path";
        }

        public void Dispose()
        {
            foreach (var item in new UiWidget[] { Open, Scan, Stop, Back, Parent, Root, Views, MetricPicker, HeightPicker, Filter,
                PathButton, Location, Confirm, Dismiss, Reset, Theme })
                item.Dispose();
        }
    }

    private void SetCompact(bool value)
    {
        if (_compact == value) return;
        _nextCompact = value;
        DuxelApp.RequestFrame();
    }

    private void SetMetric(Metric metric)
    {
        if (_metric == metric) return;
        _metric = metric;
        _needsProjection = _needsOutline = _needsChart = true;
    }

    private void FilterFolder(string value)
    {
        _query = value;
        _selectedText = "";
        _needsProjection = _needsChart = true;
    }

    private void ResetCamera()
    {
        _angle = MapCamera.DefaultAngle;
        _pitch = MapCamera.DefaultPitch;
        _zoom = MapZoom.Default;
        DuxelApp.RequestFrame();
    }

    private void ChangeProjection(bool value)
    {
        _in3D = value;
        _hot = null;
        DuxelApp.RequestFrame();
    }

    private void EditPath()
    {
        if (_scanTask != null || _pickerTask != null) return;
        if (_folder is not null) _location.Value = _folder.FullPath;
        _editing = _focusPath = true;
        DuxelApp.RequestFrame();
    }

    private void SubmitPath()
    {
        if (string.IsNullOrWhiteSpace(_location.Value)) return;
        StartScan(_location.Value);
        if (_scanTask != null) ClosePath();
    }

    private void ClosePath()
    {
        _editing = _focusPath = false;
        DuxelApp.RequestFrame();
    }

    private void Rescan()
    {
        if (_result != null) StartScan(_result.Root.FullPath);
        else SubmitPath();
    }

    private void HandleShortcuts(UiImmediateContext ui)
    {
        var keys = ui.GetKeyModifiers();
        bool Key(UiKey key) => ui.IsKeyPressed(key, repeat: false);
        if (keys == KeyModifiers.Ctrl && Key(UiKey.G)) { ToggleDrives(); return; }
        if (_drivesOpen.Value || OverlayOpen) return;
        if (keys == KeyModifiers.Ctrl)
        {
            if (Key(UiKey.O)) PickFolder();
            if (Key(UiKey.L)) EditPath();
            if (Key(UiKey.F) && _folder != null) { ClosePath(); _focusFilter = true; }
            if (Key(UiKey.D)) _details = !_details;
            if (Key(UiKey.T)) CycleTheme();
        }
        if (keys == (KeyModifiers.Ctrl | KeyModifiers.Shift) && Key(UiKey.C)) SetCompact(!_compact);
        if (keys == KeyModifiers.Alt)
        {
            if (Key(UiKey.LeftArrow)) Back();
            if (Key(UiKey.UpArrow)) Navigate(_folder?.Parent);
            if (Key(UiKey.Home)) Navigate(_result?.Root);
        }
        if (keys == KeyModifiers.None && Key(UiKey.F8)) ChangeProjection(!_in3D);
        if (keys == KeyModifiers.None && Key(UiKey.F9) && _in3D)
            SetHeight((HeightMeasure)(((int)_height + 1) % 3));
        if (keys == KeyModifiers.None && Key(UiKey.F5)) Rescan();
        if (Key(UiKey.Escape))
        {
            if (_editing) ClosePath();
            else if (_scanTask != null) CancelScan();
            else _selectedText = "";
        }
    }

    private static string PathCaption(UiImmediateContext ui, string path, float width)
    {
        if (ui.CalcTextSize(path).X <= width) return path;
        var tail = Elide(ui, path, width, tail: true);
        int slash = tail.IndexOf(Path.DirectorySeparatorChar);
        if (slash < 0) return tail;
        var shortened = "…" + tail[slash..];
        var root = Path.GetPathRoot(path);
        if (root is null || root.Length <= 1) return shortened;
        var withRoot = root + shortened;
        return ui.CalcTextSize(withRoot).X <= width ? withRoot : shortened;
    }

    private void DrawToolbar(UiImmediateContext ui, CanopyLayout layout)
    {
        var tools = _compact ? _compactTools : _normalTools;
        var area = layout.Area;
        var size = layout.Style;
        var side = size.Command;
        float x = area.X + size.WindowPadding;
        float right = area.X + area.Width - size.WindowPadding;
        float top = area.Y + (size.ToolbarHeight - side) / 2;
        var draw = ui.GetWindowDrawList();
        var divider = Divider(ui);
        bool busy = _scanTask != null || _pickerTask != null;
        void Show(UiWidget control, bool enabled = true)
        {
            ui.SetCursorScreenPos(new(x, top));
            ui.BeginDisabled(!enabled);
            control.Render(ui);
            ui.EndDisabled();
            x += side + size.CommandGap;
        }
        void Sep()
        {
            draw.AddRectFilled(new(x + 5, top + 5, 1, side - 10), divider);
            x += 14;
        }
        Show(tools.Open, !busy);
        Show(DriveMenu(), _pickerTask == null);
        if (_scanTask != null) Show(tools.Stop, _pendingDrive != null || _stop?.IsCancellationRequested != true);
        else Show(tools.Scan, !busy && (_result != null || _location.Value.Length > 0));
        Sep();
        Show(tools.Back, _history.Count != 0);
        Show(tools.Parent, _folder?.Parent != null);
        Show(tools.Root, _folder?.Parent != null);
        Sep();

        var padding = UiFluentToolbarPresentation.Padding(size.Toolbar);
        float themeX = right - side;
        float optionsX = themeX - 14 - side * 3 - padding.Left - size.CommandGap * 2;
        float selectX = optionsX - tools.MetricPicker.Options.Width - 8;
        float resetX = selectX - (_in3D ? side + 6 : 0);
        bool editable = _editing || _folder == null;
        float filterWidth = _folder != null && !editable ? Math.Clamp((resetX - x) * .34f, 118, 228) : 0;
        float pathWidth = Math.Max(70, resetX - x - filterWidth - (filterWidth > 0 ? 16 : 8));
        var centerY = top + (side - size.InputHeight) / 2;
        if (editable)
        {
            var width = Math.Max(50, pathWidth - (side + size.CommandGap) * (_folder == null ? 1 : 2));
            tools.SetInputWidth(width);
            ui.SetCursorScreenPos(new(x, centerY));
            ui.BeginDisabled(busy);
            if (_focusPath) { ui.RequestFocus(tools.Location); _focusPath = false; }
            tools.Location.Render(ui);
            ui.EndDisabled();
            x += width + size.CommandGap;
            Show(tools.Confirm, !busy && _location.Value.Length != 0);
            if (_folder != null) Show(tools.Dismiss);
        }
        else
        {
            tools.PathButton.Size = new(pathWidth, side);
            tools.PathButton.Label = PathCaption(ui, _headingText, pathWidth - 28);
            ui.SetCursorScreenPos(new(x, top));
            tools.PathButton.Render(ui);
            if (ui.IsItemHovered()) ui.SetTooltip(_headingText + "    ·    Ctrl+L");
            tools.Filter.Options = tools.Filter.Options with
            {
                Width = filterWidth, Placeholder = filterWidth < 144 ? "Filter" : "Filter folder"
            };
            ui.SetCursorScreenPos(new(resetX - filterWidth - 8, centerY));
            if (_focusFilter) { ui.RequestFocus(tools.Filter); _focusFilter = false; }
            tools.Filter.Render(ui);
        }
        if (_in3D)
        {
            x = resetX;
            Show(tools.Reset);
        }
        ui.SetCursorScreenPos(new(selectX, centerY));
        tools.MetricPicker.Render(ui);
        _listOpen |= tools.MetricPicker.IsOpen;
        ui.SetCursorScreenPos(new(optionsX, top - padding.Top));
        tools.Views.Render(ui);
        draw.AddRectFilled(new(themeX - 7, top + 5, 1, side - 10), divider);
        DrawThemeButton(ui, tools, themeX, top, side);
        draw.AddRectFilled(new(area.X, layout.ColumnTop - 1, area.Width, 1), divider);
    }
}
