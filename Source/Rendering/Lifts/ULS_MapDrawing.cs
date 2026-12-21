namespace Universal_Lift_Structure;

public partial class ULS_ControllerGroupMapComponent
{
    internal object projectedFrame;
}

internal static class ULS_MapDrawing
{
    internal static Func<Map, bool, IDisposable> Enter;
    internal static Func<Map, bool> Drawn;
    internal static Func<Map> Mouse;
    internal static Func<Map, float> RestLift;
    internal static Action<Map, Section, SectionLayer> Wake;
    internal static Func<Rot4> PrintRotation;
    internal static Rot4 Print => PrintRotation?.Invoke() ?? Rot4.North;
    internal static Func<Vector3, Vector3> ProjectPoint;
    internal static Action<List<IntVec3>, Color> FieldEdges;
    [ULS_ScratchBuffer] internal static Map projectedMap;

    internal static float RestLiftFor(Map map) => RestLift?.Invoke(map) ?? 0f;
    internal static Map MouseMap => Mouse?.Invoke() ?? Find.CurrentMap;
    internal static Vector3 Point(Vector3 point) => ProjectPoint?.Invoke(point) ?? point;
    internal static CellRect View => projectedMap == null ? Find.CameraDriver.CurrentViewRect.ExpandedBy(1) : CellRect.WholeMap(projectedMap);
}
