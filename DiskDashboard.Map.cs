using Duxel.App;
using Duxel.Core;

namespace DiskCanopy;

internal sealed partial class DiskDashboard
{
    private readonly UiIcon _mapFolder = new(RowSymbols.Closed, new(16, 16), new(255, 255, 255))
    {
        ThemeTint = static theme => theme.ForcedColors.HasValue ? theme.Text : new(255, 255, 255)
    };

    private static readonly UiColor[] Palette =
    [
        new(23, 93, 185), new(4, 123, 118), new(107, 74, 179), new(188, 74, 42),
        new(21, 121, 160), new(168, 57, 110), new(62, 120, 68), new(69, 86, 160),
        new(160, 98, 14), new(81, 101, 122)
    ];

    private static UiColor Tint(UiColor c, float scale)
    {
        byte Channel(int shift) => (byte)Math.Clamp(((c.Rgba >> shift) & 255) * scale, 0, 255);
        return new(Channel(0), Channel(8), Channel(16));
    }

    private string MeasureLabel(long value) => _metric == Metric.Files ? value.ToString("N0") : Bytes(value);

    private void DrawMap(UiImmediateContext ui, UiRect bounds)
    {
        ui.Dummy(new(bounds.Width, bounds.Height));
        bool raise = _raise;
        if (_map is null || _mapBounds != bounds)
        {
            raise = true;
            _mapBounds = bounds;
            if (_map is null)
            {
                var metric = _metric;
                _map = new(_tableRows.Items.Select(row => row.Entry), entry => Value(entry, metric), bounds);
            }
            else _map.Resize(bounds);
            _hot = null;
        }
        if (_lift.Target != (_in3D ? 1 : 0)) _lift.To(_in3D ? 1 : 0);
        if (raise) RaiseColumns();
        bool still = ui.HostPrefersReducedMotion || ui.GetStyle().ForcedColors.HasValue;
        if (_lift.Step(ui.GetTime(), .55, still) | _grow.Step(ui.GetTime(), .45, still)) DuxelApp.RequestFrame();
        bool raised = _lift.Value > 0;
        var draw = ui.GetWindowDrawList();
        var theme = ui.GetStyle();
        bool forced = theme.ForcedColors.HasValue;
        var ink = forced ? theme.Text : new UiColor(255, 255, 255);
        var pointer = ui.GetMousePos();
        bool over = !_drivesOpen.Value && !OverlayOpen && !_dismissRightClick && ui.IsMouseHoveringRect(new(bounds.X, bounds.Y),
            new(bounds.X + bounds.Width, bounds.Y + bounds.Height)) && ui.IsWindowHovered();
        var gesture = ui.CaptureLeftPointer("##disk-map", bounds, coalesceMoves: true);
        if (gesture.Pressed)
        {
            _press = pointer;
            _startAngle = _angle;
            _startPitch = _pitch;
            _dragged = false;
            _grab = default;
        }
        if (gesture.Held || gesture.Released)
        {
            float dx = pointer.X - _press.X, dy = pointer.Y - _press.Y;
            _dragged |= dx * dx + dy * dy > 16;
            if (_dragged && _in3D) (_angle, _pitch) = _grab.Drag(_startAngle, _startPitch, dx, dy);
        }

        float wheel = over ? ui.ConsumeMouseWheel(bounds) : 0;
        if (_in3D && wheel != 0)
        {
            _zoom = _zoom.At(bounds, pointer, wheel, _pitch);
            DuxelApp.RequestFrame();
        }
        var camera = new MapCamera(bounds, _angle, _pitch, _zoom, _lift.Value);
        Treemap.Tile? hit = null;
        var scene = raised ? new Scene(camera, draw, over ? pointer : null, forced) : null;
        draw.PushClipRect(bounds);
        bool dark = theme.FluentColorScheme == UiFluentColorScheme.Dark;
        draw.AddRectFilled(bounds, forced ? theme.Header : dark ? new UiColor(17, 30, 51) : new UiColor(229, 236, 245));
        if (_map.Total == 0)
        {
            ui.DrawTextAligned(new(bounds.X + 18, bounds.Y + 18, bounds.Width - 36, 28),
                IsScanning && _query.Length == 0 ? "Reading folders…" :
                _tableRows.Items.Length == 0 ? "No items in this view." : "No usage for this measure. Try File count.", theme.Text);
        }

        if (scene != null && _map.Total != 0) PaintBase(scene, bounds, theme);
        void Paint(Treemap.Tile tile)
        {
            var b = tile.Bounds;
            float gap = tile.Depth == 0 ? 3 : 1.5f;
            if (b.Width <= gap || b.Height <= gap) return;
            b = new(b.X + gap / 2, b.Y + gap / 2, b.Width - gap, b.Height - gap);
            var entry = tile.Entry;
            var color = entry == null ? new UiColor(77, 94, 119) : Palette[tile.Color % Palette.Length];
            float shade = tile.Depth == 0 ? 1f : .81f + .09f * tile.Shade;
            bool highlighted = tile == _hot;
            color = forced ? theme.Header : Tint(color, shade * (highlighted ? 1.17f : 1));
            var share = (double)tile.Value / _map.Total;
            var name = DisplayText.Safe(tile.Name);
            var value = MeasureLabel(tile.Value);
            if (raised)
            {
                PaintColumn(ui, scene!, tile, b, color, highlighted, ink);
                return;
            }

            if (over && pointer.X >= b.X && pointer.X < b.X + b.Width && pointer.Y >= b.Y && pointer.Y < b.Y + b.Height)
                hit = tile;
            if (forced) draw.AddRectFilled(b, color);
            else draw.AddRectFilledMultiColor(b, Tint(color, 1.14f), Tint(color, 1.02f), Tint(color, .79f), Tint(color, .93f));
            if (highlighted || forced) draw.AddRect(b, ink, 0, 2);
            if (b.Width < 38 || b.Height < 21) return;

            float x = b.X + 8, y = b.Y + 3;
            float nameWidth = ui.CalcTextSize(name).X;
            float valueWidth = ui.CalcTextSize(value).X;
            bool folderIcon = entry?.IsDirectory == true && b.Width >= 95;
            bool inline = nameWidth + valueWidth + (folderIcon ? 54 : 36) < b.Width;
            if (folderIcon)
            {
                ui.SetCursorScreenPos(new(x, y + 2));
                _mapFolder.Render(ui);
                x += 20;
            }
            float textRight = b.X + b.Width - 8;
            var nameBox = new UiRect(x, y, textRight - x - (inline ? valueWidth + 12 : 0), Math.Min(21, b.Height - 4));
            Label(ui, name, nameBox, ink);
            if (inline) Label(ui, value, new(textRight - valueWidth - 3, y, valueWidth + 3, nameBox.Height), ink, true);
            else if (!tile.Nested && b.Height > 46 && valueWidth + 16 < b.Width)
                Label(ui, value, new(b.X + 8, y + 21, b.Width - 16, 21), ink);
            if (!tile.Nested && b.Height >= 74 && b.Width >= 68)
                Label(ui, $"{share:P1}", new(b.X + 8, b.Y + b.Height - 28, b.Width - 16, 22), ink);
        }

        _map.Visit(raised && camera.ReverseX, raised && camera.ReverseY, Paint);
        if (scene != null)
        {
            hit = scene.Hit;
            _hotHeight = scene.HitHeight;
            // Use this frame's tile. A touch has no earlier frame that hovers it.
            if (gesture.Pressed) _grab = new MapCamera(bounds, _startAngle, _startPitch, _zoom).Grab(pointer, hit == null ? 0 : _hotHeight);
            if (_map.Total != 0) PaintLabels(ui, scene, bounds, theme);
        }
        draw.PopClipRect();

        if (_hot != hit)
        {
            _hot = hit;
            DuxelApp.RequestFrame();
        }
        _hoverText = "";
        if (hit is not null && !gesture.Held)
        {
            var changed = _in3D && hit.Entry is { Modified: > 0 } known ? $"    ·    Changed {Ago(known.Modified)}" : "";
            _hoverText = $"{hit.Entry?.FullPath ?? hit.Name}    ·    {MeasureLabel(hit.Value)}    ·    {(double)hit.Value / _map.Total:P2} of view{changed}";
            if (!IsScanning && hit.Entry is not null) ui.SetMouseCursor(UiMouseCursor.Hand);
            if (_in3D || _selectedText.Length != 0 || hit.Bounds.Width < 100 || hit.Bounds.Height < 45)
                ui.SetTooltip($"{DisplayText.Safe(hit.Name)}    ·    {MeasureLabel(hit.Value)}    ·    {(double)hit.Value / _map.Total:P2}{changed}");
        }
        if (gesture.Held && _in3D) ui.SetMouseCursor(UiMouseCursor.ResizeAll);
        if (over && ui.IsMouseClicked(1))
        {
            if (!IsScanning && hit?.Entry is { } target) OpenItemMenu(target, pointer, fromMap: true);
            else Back();
        }
        else if (!_in3D && wheel < 0) Back();
        else if (hit?.Entry is { } entry && ((gesture.Released && !_dragged) || (!_in3D && wheel > 0 && entry.IsDirectory)))
            Activate(entry);
    }
}
