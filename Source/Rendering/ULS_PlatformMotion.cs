namespace Universal_Lift_Structure;

internal readonly record struct ULS_PlatformMotion(Vector3 offset, bool southSink, bool shaftClip, bool viewCarriesPawns = false)
{
    internal static readonly ULS_PlatformMotion Flat = new(Vector3.zero, southSink: true, shaftClip: true);

    internal float SinkOf(float sink)
    {
        return southSink ? sink : 0f;
    }
}
