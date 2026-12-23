using Duxel.App;
using Duxel.Core;

namespace DiskCanopy;

// The base shows one measure. The height shows a second one, which the flat map cannot do.
internal sealed partial class DiskDashboard
{
    internal enum HeightMeasure { Size, Files, Age }

    /// <summary>The age at full height, and the number of lines that divide it.</summary>
    internal readonly record struct AgeScale(double Days, int Lines, string Name);
    private static readonly AgeScale[] AgeScales =
    [
        new(28, 4, "4 weeks. One line per week."), new(365.25, 4, "1 year. One line per 3 months."),
        new(3 * 365.25, 3, "3 years. One line per year.")
    ];
    private AgeScale _ageScale = AgeScales[^1];
    private HeightMeasure _height;
    private Glide _lift, _grow = new(1);
    private bool _raise;
    private float _hotHeight;
    private MapGrab _grab;

    internal HeightMeasure Rises => _height;
    internal float MapLift => _lift.Value;
    internal float[] Heights
    {
        get
        {
            List<float> heights = [];
            _map?.Visit(false, false, tile => heights.Add(tile.Rise));
            return [.. heights];
        }
    }
    internal (Treemap.Tile Tile, float Height)? Hot => _hot == null ? null : (_hot, _hotHeight);

    private sealed class Scene(MapCamera camera, UiDrawListBuilder draw, UiVector2? pointer, bool forced)
    {
        internal readonly record struct Face(int Column, UiVector2 A, UiVector2 B, UiVector2 C, UiVector2 D);
        internal sealed class Flag(Treemap.Tile tile, int face)
        {
            public readonly Treemap.Tile Tile = tile;
            // Faces from this index on were painted later, so they can cover the column.
            public readonly int Face = face;
            public float Top;
        }

        public readonly MapCamera Camera = camera;
        public readonly UiDrawListBuilder Draw = draw;
        public readonly bool Forced = forced;
        public readonly UiVector2? Pointer = pointer;
        public readonly float[] Heights = new float[3];
        public readonly List<Face> Faces = [];
        public readonly Dictionary<int, Flag> Columns = [];
        public readonly List<(string Text, UiRect Area, int Face)> Names = [];
        public Treemap.Tile? Hit;
        public bool Combined;
        public float HitFoot, HitTop, HitHeight;

        public void Fill(int column, UiVector2 a, UiVector2 b, UiVector2 c, UiVector2 d, UiColor color)
        {
            Draw.AddQuadFilled(a, b, c, d, color);
            Faces.Add(new(column, a, b, c, d));
        }

        /// <summary>Returns true when a face painted later covers the point.</summary>
        public bool Covered(UiVector2 at, int from, int? except = null)
        {
            for (int i = from; i < Faces.Count; i++)
                if (Faces[i] is var face && face.Column != except && MapCamera.Contains(at, face.A, face.B, face.C, face.D)) return true;
            return false;
        }

        public bool Under(UiVector2 a, UiVector2 b, UiVector2 c, UiVector2 d) =>
            Pointer is { } at && MapCamera.Contains(at, a, b, c, d);
    }

    internal void SetHeight(HeightMeasure value)
    {
        if (_height == value) return;
        _height = value;
        _raise = true;
        DuxelApp.RequestFrame();
    }

    /// <summary>Age in days, or null when the scan has no date for the item.</summary>
    private static double? AgeInDays(long modified) => modified <= 0 ? null
        : Math.Max(0, (DateTime.UtcNow.ToFileTimeUtc() - modified) / (double)TimeSpan.TicksPerDay);

    internal static string Ago(long modified)
    {
        if (modified <= 0 || modified > DateTime.MaxValue.ToFileTimeUtc()) return "at an unknown time";
        // Count calendar days, so that last evening is yesterday.
        return (DateTime.Today - DateTime.FromFileTimeUtc(modified).ToLocalTime().Date).Days switch
        {
            <= 0 => "today",
            1 => "yesterday",
            < 61 and var days => $"{days} days ago",
            < 731 and var days => $"{(int)(days / 30.44)} months ago",
            var days => $"{(int)(days / 365.25)} years ago"
        };
    }

    /// <summary>Picks the shortest scale that holds nine tenths of the usage, so recent folders do not all look flat.</summary>
    internal static AgeScale PickScale(List<(double Days, long Weight)> ages)
    {
        double total = ages.Sum(age => (double)age.Weight);
        foreach (var scale in AgeScales)
            if (ages.Sum(age => age.Days <= scale.Days ? (double)age.Weight : 0) >= .9 * total) return scale;
        return AgeScales[^1];
    }

    private void RaiseColumns()
    {
        var height = _height;
        bool logical = _metric == Metric.Logical;
        // A new view grows from the base. A new measure continues from the heights on screen.
        bool morph = _raise;
        _raise = false;
        float grown = _grow.Value;
        _map!.Visit(false, false, tile =>
        {
            tile.From = float.Lerp(tile.From, tile.Level, grown);
            tile.RiseFrom = tile.Rise;
        });
        if (height == HeightMeasure.Age)
        {
            var ages = new List<(double Days, long Weight)>();
            _map.Visit(false, false, tile =>
            {
                if (!tile.Nested && tile.Entry is { } entry && AgeInDays(entry.Modified) is { } days) ages.Add((days, tile.Value));
            });
            _ageScale = PickScale(ages);
        }
        _map.Raise(entry => height switch
        {
            HeightMeasure.Files => entry.FileCount,
            HeightMeasure.Age => (AgeInDays(entry.Modified) ?? 0) / _ageScale.Days,
            _ => logical ? entry.LogicalBytes : entry.AllocatedBytes
        }, height != HeightMeasure.Age);
        if (morph && _in3D && !IsScanning) _grow.To(1, from: 0);
        else _grow = new(1);
    }

    private static void PaintBase(Scene scene, UiRect bounds, UiTheme theme)
    {
        var camera = scene.Camera;
        const float rim = 12;
        float drop = -7 * Math.Min(1, camera.Lift);
        UiVector2 Corner(bool right, bool front, float z) => camera.Project(
            right ? bounds.X + bounds.Width + rim : bounds.X - rim, front ? bounds.Y + bounds.Height + rim : bounds.Y - rim, z);
        bool dark = theme.FluentColorScheme == UiFluentColorScheme.Dark;
        var top = scene.Forced ? theme.Header : dark ? new UiColor(30, 46, 72) : new UiColor(207, 218, 232);
        var side = scene.Forced ? theme.Header : dark ? new UiColor(9, 18, 34) : new UiColor(168, 183, 203);
        bool right = !camera.ReverseX, front = !camera.ReverseY;
        scene.Draw.AddQuadFilled(Corner(right, false, 0), Corner(right, true, 0), Corner(right, true, drop), Corner(right, false, drop), side);
        scene.Draw.AddQuadFilled(Corner(false, front, 0), Corner(true, front, 0), Corner(true, front, drop), Corner(false, front, drop), side);
        scene.Draw.AddQuadFilled(Corner(false, false, 0), Corner(true, false, 0), Corner(true, true, 0), Corner(false, true, 0), top);
    }

    private void PaintColumn(UiImmediateContext ui, Scene scene, Treemap.Tile tile, UiRect b, UiColor color, bool highlighted, UiColor ink)
    {
        var camera = scene.Camera;
        var draw = scene.Draw;
        bool forced = scene.Forced, absolute = _height == HeightMeasure.Age;
        float foot = tile.Depth == 0 ? 0 : scene.Heights[tile.Depth - 1];
        float level = float.Lerp(tile.From, tile.Level, _grow.Value);
        // Blend the drawn heights. The same level means another height on the time scale.
        tile.Rise = float.Lerp(tile.RiseFrom, (camera.Top(foot, tile.Depth, tile.Level, absolute) - foot) / camera.Unit, _grow.Value);
        float top = scene.Heights[tile.Depth] = foot + tile.Rise * camera.Unit * camera.Lift;
        if (!forced) color = Tint(color, .88f + .24f * level);

        scene.Combined |= tile.Entry == null;
        if (tile.Depth == 0) scene.Columns[tile.Color] = new(tile, scene.Faces.Count);
        var flag = scene.Columns[tile.Color];
        // Stand the label on whatever is at the middle of the column.
        float middleX = flag.Tile.Bounds.X + flag.Tile.Bounds.Width / 2, middleY = flag.Tile.Bounds.Y + flag.Tile.Bounds.Height / 2;
        if (middleX >= b.X && middleX <= b.X + b.Width && middleY >= b.Y && middleY <= b.Y + b.Height) flag.Top = top;

        void Hit(float height)
        {
            scene.Hit = tile;
            (scene.HitFoot, scene.HitTop, scene.HitHeight) = (foot, top, height);
        }
        void Wall(UiVector2 from, UiVector2 to, float normalX, float normalY)
        {
            var u = camera.Project(from.X, from.Y, top);
            var v = camera.Project(to.X, to.Y, top);
            float height = camera.Height(top - foot);
            UiVector2 Down(UiVector2 p, float part) => new(p.X, p.Y + height * part);
            float light = camera.Light(normalX, normalY);
            // Darken toward the foot in thin bands. The draw list has no gradient for a slanted quad.
            int bands = forced || float.Hypot(u.X - v.X, u.Y - v.Y) < 9 ? 1 : (int)Math.Clamp(height / 5, 1, 16);
            for (int i = 0; i < bands; i++)
            {
                float a = (float)i / bands, z = (float)(i + 1) / bands;
                draw.AddQuadFilled(Down(u, a), Down(v, a), Down(v, z), Down(u, z),
                    forced ? color : Tint(color, light * (1.08f - .34f * (a + z) / 2)));
            }
            scene.Faces.Add(new(tile.Color, u, v, Down(v, 1), Down(u, 1)));
            if (scene.Under(u, v, Down(v, 1), Down(u, 1)))
            {
                // Dragging needs the exact height under the pointer, or a wall can turn the wrong way.
                float across = u.X == v.X ? 0 : (scene.Pointer!.Value.X - u.X) / (v.X - u.X);
                Hit(top - (scene.Pointer!.Value.Y - float.Lerp(u.Y, v.Y, across)) / camera.Height(1));
            }
            if (absolute && camera.Lift >= 1 && MathF.Abs(u.X - v.X) > 5)
                for (int line = 1; line <= _ageScale.Lines; line++)
                {
                    float z = camera.Mark((float)line / _ageScale.Lines);
                    if (z > foot && z < top - 1)
                        draw.AddLine(camera.Project(from.X, from.Y, z), camera.Project(to.X, to.Y, z), forced ? ink : new(255, 255, 255, 120));
                }
        }

        UiVector2 near = new(b.X, b.Y), east = new(b.X + b.Width, b.Y), far = new(b.X + b.Width, b.Y + b.Height), south = new(b.X, b.Y + b.Height);
        if (camera.Lift > .02f)
        {
            if (camera.ReverseX) Wall(near, south, -1, 0); else Wall(east, far, 1, 0);
            if (camera.ReverseY) Wall(near, east, 0, -1); else Wall(south, far, 0, 1);
        }
        UiVector2 At(UiVector2 p) => camera.Project(p.X, p.Y, top);
        var (p, q, r, s) = (At(near), At(east), At(far), At(south));
        scene.Fill(tile.Color, p, q, r, s, color);
        var edge = highlighted || forced ? ink : new UiColor(255, 255, 255, 88);
        draw.AddLine(p, q, edge);
        draw.AddLine(q, r, edge);
        draw.AddLine(r, s, edge);
        draw.AddLine(s, p, edge);
        if (scene.Under(p, q, r, s)) Hit(top);
        if (tile.Depth == 0 || tile.Nested || (double)tile.Value / _map!.Total <= .022 || camera.Lift < 1) return;
        var name = DisplayText.Safe(tile.Name);
        var size = ui.CalcTextSize(name);
        var center = new UiVector2((p.X + r.X) / 2, (p.Y + r.Y) / 2);
        bool Fits(float x, float y) => MapCamera.Contains(new(center.X + x, center.Y + y), p, q, r, s);
        float halfWidth = size.X / 2 + 1, halfHeight = size.Y / 2 + 1;
        if (Fits(-halfWidth, -halfHeight) && Fits(halfWidth, -halfHeight) && Fits(-halfWidth, halfHeight) && Fits(halfWidth, halfHeight))
            scene.Names.Add((name, new(center.X - halfWidth, center.Y - halfHeight, size.X + 2, size.Y + 2), scene.Faces.Count));
    }

    private string HeightLabel(DiskEntry entry) => _height switch
    {
        HeightMeasure.Files => entry.FileCount == 1 ? "1 file" : $"{entry.FileCount:N0} files",
        HeightMeasure.Age => Ago(entry.Modified),
        _ => Bytes(_metric == Metric.Logical ? entry.LogicalBytes : entry.AllocatedBytes)
    };

    private void PaintLabels(UiImmediateContext ui, Scene scene, UiRect bounds, UiTheme theme)
    {
        var camera = scene.Camera;
        var draw = scene.Draw;
        if (camera.Lift < 1) return;
        bool dark = theme.FluentColorScheme == UiFluentColorScheme.Dark;
        var ink = scene.Forced ? theme.Text : new UiColor(255, 255, 255);
        if (scene.Hit is { } hit)
        {
            // Trace the whole column, including the parts behind others.
            var b = hit.Bounds;
            UiVector2[] corners = [new(b.X, b.Y), new(b.X + b.Width, b.Y), new(b.X + b.Width, b.Y + b.Height), new(b.X, b.Y + b.Height)];
            var trace = scene.Forced ? theme.Text : dark ? new UiColor(255, 255, 255, 210) : new UiColor(12, 24, 44, 210);
            for (int i = 0; i < 4; i++)
            {
                var (p, q) = (corners[i], corners[(i + 1) % 4]);
                draw.AddLine(camera.Project(p.X, p.Y, scene.HitTop), camera.Project(q.X, q.Y, scene.HitTop), trace, 1.5f);
                draw.AddLine(camera.Project(p.X, p.Y, scene.HitTop), camera.Project(p.X, p.Y, scene.HitFoot), trace, 1.5f);
            }
        }

        List<UiRect> placed = [];
        ui.PushFontSize(12);
        try
        {
            var legend = _height switch
            {
                HeightMeasure.Files => "Height: file count, compared within each folder",
                HeightMeasure.Age => $"Height: time since the last change, up to {_ageScale.Name}",
                _ => "Height: size, compared within each folder"
            };
            if (scene.Combined) legend += "   ·   Gray: small items combined, no height";
            var quiet = scene.Forced ? theme.Text : dark ? new UiColor(190, 202, 220) : new UiColor(62, 74, 94);
            var note = new UiRect(bounds.X + 4, bounds.Y + 4, Math.Min(ui.CalcTextSize(legend).X + 20, bounds.Width - 8), 21);
            draw.AddRectFilled(note, scene.Forced ? theme.Header : dark ? new UiColor(17, 30, 51, 225) : new UiColor(229, 236, 245, 225));
            Label(ui, legend, new(note.X + 8, note.Y, note.Width - 12, note.Height), quiet);
            placed.Add(note);

            bool Free(UiRect rect) => !placed.Any(other => rect.X < other.X + other.Width + 3 && other.X < rect.X + rect.Width + 3 &&
                rect.Y < other.Y + other.Height + 3 && other.Y < rect.Y + rect.Height + 3);
            var fill = scene.Forced ? theme.Header : new UiColor(12, 20, 36, 225);
            foreach (var flag in scene.Columns.Values.Where(flag => flag.Tile.Entry != null &&
                (flag.Tile == scene.Hit || (double)flag.Tile.Value / _map!.Total > .012))
                .OrderByDescending(flag => flag.Tile == scene.Hit).ThenByDescending(flag => flag.Tile.Value).Take(12))
            {
                var area = flag.Tile.Bounds;
                var anchor = camera.Project(area.X + area.Width / 2, area.Y + area.Height / 2, flag.Top);
                if (scene.Covered(anchor, flag.Face, except: flag.Tile.Color) || anchor.X < bounds.X || anchor.X > bounds.X + bounds.Width) continue;
                var name = Elide(ui, DisplayText.Safe(flag.Tile.Name), 150);
                var value = HeightLabel(flag.Tile.Entry!);
                float nameWidth = ui.CalcTextSize(name).X, width = nameWidth + ui.CalcTextSize(value).X + 28;
                float x = Math.Clamp(anchor.X - width / 2, bounds.X + 4, Math.Max(bounds.X + 4, bounds.X + bounds.Width - width - 4));
                var box = new UiRect(x, anchor.Y - 34, width, 20);
                bool Clear(UiRect rect) => rect.Y >= bounds.Y + 26 && rect.Y + rect.Height <= bounds.Y + bounds.Height - 2 && Free(rect);
                for (int i = 0; i < 3 && !Clear(box); i++) box = box with { Y = box.Y - 23 };
                if (!Clear(box)) continue;
                placed.Add(box);
                draw.AddLine(new(anchor.X, box.Y + box.Height), anchor, scene.Forced ? ink : fill, 1.5f);
                draw.AddRectFilled(new(anchor.X - 2, anchor.Y - 2, 4, 4), ink);
                draw.AddRectFilled(box, fill);
                draw.AddRectFilled(box with { Width = 3 }, scene.Forced ? ink : Palette[flag.Tile.Color % Palette.Length]);
                Label(ui, name, new(box.X + 10, box.Y, nameWidth + 4, box.Height), ink);
                Label(ui, value, new(box.X + 18 + nameWidth, box.Y, width - nameWidth - 22, box.Height), scene.Forced ? ink : new(176, 200, 232));
            }
        }
        finally { ui.PopFontSize(); }

        // Names lie on the tiles, so labels and nearer columns take precedence.
        foreach (var (text, area, face) in scene.Names)
            if (!placed.Any(label => label.X < area.X + area.Width && area.X < label.X + label.Width && label.Y - 2 < area.Y + area.Height && area.Y < label.Y + label.Height + 14)
                && !scene.Covered(new(area.X + 2, area.Y + area.Height / 2), face)
                && !scene.Covered(new(area.X + area.Width - 2, area.Y + area.Height / 2), face))
                ui.DrawTextAligned(area, text, ink);
    }
}
