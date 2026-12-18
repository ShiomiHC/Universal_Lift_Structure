namespace Universal_Lift_Structure;

internal static class ULS_WellClip
{
    internal enum Line { South, West, East, BandTop }

    internal readonly record struct Plane(bool alongX, Line line, bool greater)
    {
        internal float Value(in ULS_LiftClipLines lines) => line switch
        {
            Line.South => lines.south,
            Line.West => lines.west,
            Line.East => lines.east,
            _ => lines.bandTop
        };

        internal bool Contains(float min, float max, in ULS_LiftClipLines lines) =>
            greater ? min >= Value(lines) : max <= Value(lines);

        internal bool Contains(Vector3 point, in ULS_LiftClipLines lines)
        {
            float v = alongX ? point.x : point.z;
            return Contains(v, v, lines) && (line != Line.BandTop || v != Value(lines));
        }

        internal string Expression => $"p.{(alongX ? 'x' : 'y')} {(greater ? ">=" : "<=")} limits.{"xyzw"[(int)line]}";
    }

    internal static readonly Plane South = new(false, Line.South, true);
    internal static readonly Plane North = new(false, Line.BandTop, true);
    internal static readonly Plane Band = North with { greater = !North.greater };
    internal static readonly Plane West = new(true, Line.West, true);
    internal static readonly Plane East = new(true, Line.East, false);

    internal static int Count(bool upper) => upper ? 2 : 4;

    internal static Plane At(bool upper, int index) => index switch
    {
        0 => South,
        1 => upper ? North : Band,
        2 => West,
        _ => East
    };

    internal static string Expression => string.Join(" || ", new[] { true, false }.Select(upper =>
        "(" + string.Join(" && ", Enumerable.Range(0, Count(upper)).Select(i => At(upper, i).Expression)) + ")"));

    internal static bool Inside(Bounds box, in ULS_LiftClipLines lines) =>
        South.Contains(box.min.z, box.max.z, lines) && (North.Contains(box.min.z, box.max.z, lines) ||
        West.Contains(box.min.x, box.max.x, lines) && East.Contains(box.min.x, box.max.x, lines));

    internal static bool Outside(Bounds box, in ULS_LiftClipLines lines) =>
        !South.Contains(box.max.z, box.min.z, lines) || !North.Contains(box.max.z, box.min.z, lines) &&
        (!West.Contains(box.max.x, box.min.x, lines) || !East.Contains(box.max.x, box.min.x, lines));
}
