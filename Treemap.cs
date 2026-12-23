using Duxel.Core;

namespace DiskCanopy;

// The layout is independent of the camera. Traversing the split planes from
// far to near gives the same visibility order for drawing and pointer picking.
internal sealed class Treemap
{
    internal sealed record Tile(UiRect Bounds, DiskEntry? Entry, long Value, int Color, int Depth, int Count, int Shade, bool Nested)
    {
        public string Name => Entry?.Name ?? $"{Count:N0} smaller items";
        /// <summary>Column height from 0 to 1, and the height that the current animation started from.</summary>
        public float Level { get; set; }
        public float From { get; set; }
        /// <summary>Height above the foot as last drawn, and at the start of the animation.</summary>
        public float Rise { get; set; }
        public float RiseFrom { get; set; }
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

    /// <summary>Sets the column heights. Relative heights compare an item with the largest one in the same folder.</summary>
    public void Raise(Func<DiskEntry, double> measure, bool relative)
    {
        var folders = new Stack<Node>();
        if (_root != null) folders.Push(_root);
        while (folders.TryPop(out var folder))
        {
            var siblings = new List<Tile>();
            var branches = new Stack<Node>([folder]);
            while (branches.TryPop(out var branch))
            {
                if (branch.Tile is { } tile)
                {
                    siblings.Add(tile);
                    // A tile's only branch holds the contents of its folder.
                    if (branch.A != null) folders.Push(branch.A);
                    continue;
                }
                branches.Push(branch.A!);
                branches.Push(branch.B!);
            }
            // Combined small items stay flat. Their total says nothing about any one of them.
            double top = relative ? siblings.Max(tile => tile.Entry is { } entry ? measure(entry) : 0) : 1;
            foreach (var tile in siblings)
                tile.Level = tile.Entry is { } entry && top > 0 ? (float)Math.Clamp(measure(entry) / top, 0, 1) : 0;
        }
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
