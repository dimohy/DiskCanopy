using Duxel.Core;

namespace DiskCanopy;

// Pan is expressed in viewport fractions so resizing the panes keeps the same focus.
internal readonly record struct MapZoom(float Factor, float X, float Y)
{
    public static MapZoom Default => new(1, 0, 0);

    public MapZoom At(UiRect frame, UiVector2 pointer, float wheel, float pitch)
    {
        if (wheel == 0 || frame.Width <= 0 || frame.Height <= 0) return this;
        float next = Math.Clamp(Factor * MathF.Pow(1.16f, wheel), .35f, 8f);
        if (next == Factor) return this;
        if (MathF.Abs(next - 1) < .0001f) return Default;
        float ratio = next / Factor, center = MapCamera.CenterY(pitch);
        // Scale the displacement from the pointer as well as the model itself.
        float x = X * ratio + ((pointer.X - frame.X) / frame.Width - .5f) * (1 - ratio);
        float y = Y * ratio + ((pointer.Y - frame.Y) / frame.Height - center) * (1 - ratio);
        float limit = MathF.Abs(next - 1);
        return new(next, Math.Clamp(x, -.5f * limit, .5f * limit), Math.Clamp(y, -center * limit, center * limit));
    }
}

/// <summary>Projects the map. Lift runs from the flat 2D map at 0 to the full 3D view at 1.</summary>
internal readonly record struct MapCamera(UiRect Frame, float Angle, float Pitch, MapZoom Zoom, float Lift = 1)
{
    public const float DefaultAngle = .54f;
    public const float DefaultPitch = .56f;
    // Sine of the camera elevation, from about 12 to 76 degrees.
    public const float MinPitch = .2f, MaxPitch = .97f;
    private const float SlabHeight = .02f;

    private float Cos { get; } = MathF.Cos(Turned(Angle, Lift));
    private float Sin { get; } = MathF.Sin(Turned(Angle, Lift));
    private float Tilt { get; } = Lift >= 1 ? Pitch : float.Lerp(1, Pitch, Lift);
    // Fit every turn at once so that turning never changes the scale. Step back a little for a view from above.
    private float Scale { get; } = float.Lerp(1, Zoom.Factor * Math.Min(Frame.Width * .95f, Frame.Height * 1.34f)
        * MathF.Sqrt(Math.Min(1, .62f / Pitch))
        / Math.Max(1, float.Hypot(Frame.Width, Frame.Height)), Lift);
    private float Vertical { get; } = MathF.Sqrt(1 - MathF.Pow(Lift >= 1 ? Pitch : float.Lerp(1, Pitch, Lift), 2));
    private UiVector2 Center { get; } = new(Frame.X + Frame.Width * (.5f + Zoom.X * Lift),
        Frame.Y + Frame.Height * float.Lerp(.5f, CenterY(Pitch) + Zoom.Y, Lift));
    public bool ReverseX => Sin < 0;
    public bool ReverseY => Cos < 0;
    /// <summary>The length that column heights are based on.</summary>
    public float Unit => Math.Max(1, Math.Min(Frame.Height, Frame.Width * .5f));
    public float Height(float z) => z * Vertical * Scale;

    // Tall columns need more room above the base as the view gets lower.
    public static float CenterY(float pitch) => .5f + .18f * MathF.Sqrt(1 - pitch * pitch);
    private static float Turned(float angle, float lift) => lift >= 1 ? angle : MathF.IEEERemainder(angle, MathF.Tau) * lift;

    public UiVector2 Project(float x, float y, float z)
    {
        float sx = x - Frame.X - Frame.Width / 2;
        float sy = y - Frame.Y - Frame.Height / 2;
        return new(Center.X + Scale * (sx * Cos - sy * Sin), Center.Y + Scale * Tilt * (sx * Sin + sy * Cos) - Height(z));
    }

    /// <summary>Returns the top of a column that stands on <paramref name="foot"/>.</summary>
    public float Top(float foot, int depth, float level, bool absolute)
    {
        float unit = Unit;
        float slab = foot + unit * (depth == 0 ? SlabHeight : SlabHeight / 2);
        return absolute ? Math.Max(slab, Mark(level)) : slab + unit * level * (depth switch { 0 => .36f, 1 => .13f, _ => .07f });
    }

    /// <summary>Returns the height of a level on the absolute scale.</summary>
    public float Mark(float level) => Unit * (SlabHeight + .48f * level);

    /// <summary>Shades a wall by the direction it faces on the screen. The light comes from the front left.</summary>
    public float Light(float normalX, float normalY)
    {
        float right = normalX * Cos - normalY * Sin, front = normalX * Sin + normalY * Cos;
        return .4f + .42f * Math.Max(0, .8f * front - .6f * right);
    }

    // Position on the horizontal plane at a height: right, and toward the viewer.
    private (float Right, float Near) Plane(UiVector2 pointer, float z) =>
        ((pointer.X - Center.X) / Scale, (pointer.Y - Center.Y + Height(z)) / (Scale * Tilt));

    /// <summary>Reverses <see cref="Project"/> for a known height.</summary>
    public UiVector2 Unproject(UiVector2 pointer, float z)
    {
        var (right, near) = Plane(pointer, z);
        return new(Frame.X + Frame.Width / 2 + right * Cos + near * Sin, Frame.Y + Frame.Height / 2 - right * Sin + near * Cos);
    }

    /// <summary>
    /// Maps a drag to a turn so that the point under the pointer moves the way the pointer does.
    /// The result is linear in the drag, so returning the pointer restores the view.
    /// </summary>
    public MapGrab Grab(UiVector2 pointer, float z)
    {
        var (right, near) = Plane(pointer, z);
        float radius = float.Hypot(Frame.Width, Frame.Height) / 2;
        // Close to the pivot, a point barely moves however far the map turns. Limit the speed there,
        // and treat a press just behind the pivot like one in front so the middle turns predictably.
        float least = .45f * radius;
        float Lever(float value) => MathF.CopySign(Math.Max(MathF.Abs(value), least), value >= -.1f * radius ? 1 : -1);
        float side = Tilt * right;
        float reach = side * side + near * near + least * least;
        // A vertical drag at the left or right edge turns the map. Elsewhere it tilts the view.
        float share = side * side / reach;
        return new((share / 2 - 1) / (Scale * Lever(near)), side / (Scale * reach),
            (1 - share) / (Scale * Lever(near * Vertical + z * Tilt)));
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

/// <summary>Radians per pixel of a drag: turn from each axis, and tilt from the vertical axis.</summary>
internal readonly record struct MapGrab(float TurnX, float TurnY, float TiltY)
{
    public (float Angle, float Pitch) Drag(float angle, float pitch, float x, float y) =>
        (angle + x * TurnX + y * TurnY, MathF.Sin(Math.Clamp(MathF.Asin(pitch) + y * TiltY,
            MathF.Asin(MapCamera.MinPitch), MathF.Asin(MapCamera.MaxPitch))));
}

/// <summary>Moves a value to its target with an ease-in-out curve.</summary>
internal struct Glide(float value)
{
    private float _from = value;
    private double? _start;
    public float Value { get; private set; } = value;
    public float Target { get; private set; } = value;

    public void To(float target, float? from = null)
    {
        Value = _from = from ?? Value;
        Target = target;
        _start = null;
    }

    /// <summary>Returns true while the value still moves.</summary>
    public bool Step(double now, double seconds, bool instant)
    {
        if (Value == Target) return false;
        _start ??= now;
        float t = instant ? 1 : (float)Math.Clamp((now - _start.Value) / seconds, 0, 1);
        Value = t >= 1 ? Target : float.Lerp(_from, Target, t * t * (3 - 2 * t));
        return Value != Target;
    }
}
