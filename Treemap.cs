using Duxel.Core;

namespace DiskCanopy;

// The layout is independent of the camera. Traversing the split planes from
// far to near gives the same visibility order for drawing and pointer picking.
internal sealed class Treemap
{
    internal sealed record Tile(UiRect Bounds, DiskEntry? Entry, long Value, int Color, int Depth, int Count, int Shade, bool Nested)
    {
        public string Name => Entry?.Name ?? $"{Count:N0} smaller items";
    }

    private sealed class Node
    {
        public Tile? Tile;
        public bool SplitX;
        public Node? A, B;
    }

    private readonly record struct Part(DiskEntry? Entry, long Value, int Count);
    private const int MaxTiles = 1200;
    private sealed record Distribution(Part[] Largest, long Total, int Count);
    private readonly Distribution _data;
    private readonly Dictionary<DiskEntry, Distribution> _nested = [];
    private readonly Func<DiskEntry, long> _measure;
    private Node? _root;
    public long Total => _data.Total;

    public Treemap(IEnumerable<DiskEntry> entries, Func<DiskEntry, long> measure, UiRect bounds)
    {
        _measure = measure;
        _data = Rank(entries);
        Resize(bounds);
    }

    // Resizing and orbiting must not revisit every file in a large folder.
    // A filter, scan, metric or folder change creates a new treemap.
    public void Resize(UiRect bounds) => _root = Group(_data, bounds, 0, 0);

    public void Visit(bool reverseX, bool reverseY, Action<Tile> paint)
    {
        void Walk(Node? branch)
        {
            if (branch == null) return;
            if (branch.Tile is { } tile) paint(tile);
            var reverse = branch.SplitX ? reverseX : reverseY;
            Walk(reverse ? branch.B : branch.A);
            Walk(reverse ? branch.A : branch.B);
        }
        Walk(_root);
    }

    private Distribution Rank(IEnumerable<DiskEntry> entries)
    {
        var top = new PriorityQueue<DiskEntry, long>();
        long total = 0;
        int count = 0;
        foreach (var entry in entries)
        {
            long v = _measure(entry);
            if (v <= 0) continue;
            total += v;
            count++;
            if (top.Count < MaxTiles) top.Enqueue(entry, v);
            else top.EnqueueDequeue(entry, v);
        }
        var sorted = top.UnorderedItems.OrderByDescending(x => x.Priority)
            .ThenBy(x => x.Element.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Element.Name, StringComparer.Ordinal)
            .Select(x => new Part(x.Element, x.Priority, 1)).ToArray();
        return new(sorted, total, count);
    }

    private Node? Group(Distribution data, UiRect area, int depth, int color)
    {
        var (largest, total, count) = data;
        if (total == 0 || area.Width <= 0 || area.Height <= 0) return null;
        // Preserve the entire tail's weight, including items too small for an individual tile.
        int budget = Math.Min(largest.Length, Math.Clamp((int)(area.Width * area.Height / 310), 4, MaxTiles));
        var parts = new List<Part>(budget + 1);
        long rest = total;
        foreach (var (entry, value, _) in largest.AsSpan(0, budget))
        {
            if (parts.Count != 0 && (double)value / total * area.Width * area.Height < 45) break;
            parts.Add(new(entry, value, 1));
            rest -= value;
        }
        if (rest > 0) parts.Add(new(null, rest, count - parts.Count));

        Node Split(int start, int end, long weight, UiRect rect)
        {
            if (end - start == 1)
            {
                var part = parts[start];
                int tint = depth == 0 ? start : color;
                var node = new Node();
                if (depth < 2 && rect.Width >= 100 && rect.Height >= 80 &&
                    part.Entry?.Children is { Count: > 0 } children && part.Entry.FolderCount > 0)
                {
                    var inset = new UiRect(rect.X + 4, rect.Y + 29, rect.Width - 8, rect.Height - 33);
                    if (!_nested.TryGetValue(part.Entry, out var distribution))
                        _nested.Add(part.Entry, distribution = Rank(children));
                    node.A = Group(distribution, inset, depth + 1, tint);
                }
                node.Tile = new(rect, part.Entry, weight, tint, depth, part.Count, start % 4, node.A is not null);
                return node;
            }
            int mid = start + 1;
            long first = parts[start].Value;
            while (mid < end - 1 && first + parts[mid].Value / 2.0 < weight / 2.0)
                first += parts[mid++].Value;
            bool x = rect.Width >= rect.Height;
            float span = (float)((x ? rect.Width : rect.Height) * ((double)first / weight));
            var a = x ? rect with { Width = span } : rect with { Height = span };
            var b = x ? rect with { X = rect.X + span, Width = rect.Width - span }
                      : rect with { Y = rect.Y + span, Height = rect.Height - span };
            return new Node { SplitX = x, A = Split(start, mid, first, a), B = Split(mid, end, weight - first, b) };
        }
        return Split(0, parts.Count, total, area);
    }
}

// Pan is expressed in viewport fractions so resizing the panes keeps the same focus.
internal readonly record struct MapZoom(float Factor, float X, float Y)
{
    public static MapZoom Default => new(1, 0, 0);

    public MapZoom At(UiRect frame, UiVector2 pointer, float wheel)
    {
        if (wheel == 0 || frame.Width <= 0 || frame.Height <= 0) return this;
        float next = Math.Clamp(Factor * MathF.Pow(1.16f, wheel), .35f, 8f);
        if (next == Factor) return this;
        if (MathF.Abs(next - 1) < .0001f) return Default;
        float ratio = next / Factor;
        // Scale the displacement from the pointer as well as the model itself.
        float x = X * ratio + ((pointer.X - frame.X) / frame.Width - .5f) * (1 - ratio);
        float y = Y * ratio + ((pointer.Y - frame.Y) / frame.Height - MapCamera.CenterY) * (1 - ratio);
        float limit = MathF.Abs(next - 1);
        return new(next, Math.Clamp(x, -.5f * limit, .5f * limit),
            Math.Clamp(y, -MapCamera.CenterY * limit, MapCamera.CenterY * limit));
    }
}

internal readonly record struct MapCamera(UiRect Frame, float Angle, float Pitch, MapZoom Zoom)
{
    public const float DefaultAngle = .54f;
    public const float DefaultPitch = .56f;
    public const float CenterY = .57f;
    private float Cos { get; } = MathF.Cos(Angle);
    private float Sin { get; } = MathF.Sin(Angle);
    // Fit the full rotation once. Never refit the projected bounding box during a drag.
    private float Scale { get; } = Zoom.Factor * Math.Min(Frame.Width * .95f, Frame.Height * .8f / DefaultPitch)
        / Math.Max(1, float.Hypot(Frame.Width, Frame.Height));
    private float Vertical { get; } = MathF.Sqrt(1 - Pitch * Pitch);
    public bool ReverseX => Sin < 0;
    public bool ReverseY => Cos < 0;
    public float Height(float z) => z * Vertical * Scale;

    public UiVector2 Project(float x, float y, float z)
    {
        float sx = x - Frame.X - Frame.Width / 2;
        float sy = y - Frame.Y - Frame.Height / 2;
        return new(Frame.X + Frame.Width * (.5f + Zoom.X) + Scale * (sx * Cos - sy * Sin),
            Frame.Y + Frame.Height * (CenterY + Zoom.Y) + Scale * Pitch * (sx * Sin + sy * Cos) - Height(z));
    }

    public static bool Contains(UiVector2 p, UiVector2 a, UiVector2 b, UiVector2 c, UiVector2 d)
    {
        static float Cross(UiVector2 p, UiVector2 a, UiVector2 b) =>
            (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
        float u = Cross(p, a, b), v = Cross(p, b, c), w = Cross(p, c, d), t = Cross(p, d, a);
        return (u >= 0 && v >= 0 && w >= 0 && t >= 0 && u + v + w + t > 0)
            || (u <= 0 && v <= 0 && w <= 0 && t <= 0 && u + v + w + t < 0);
    }
}
