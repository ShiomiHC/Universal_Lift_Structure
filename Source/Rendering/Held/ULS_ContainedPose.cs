namespace Universal_Lift_Structure;

internal readonly ref struct ULS_ContainedPose
{
    private static readonly Action ReportMissing = () => ULS_LogText.Report(
        "ULS_Log_Warning_Visual_ContainedPose_FieldsMissing",
        ULS_LogLocate.VanillaMember("Thing.mapIndexOrState / positionInt / rotationInt"));

    private static readonly AccessTools.FieldRef<Thing, sbyte> MapIndexOrState =
        ULS_VisualBinding.FieldRef<Thing, sbyte>("mapIndexOrState", ReportMissing);

    private static readonly AccessTools.FieldRef<Thing, IntVec3> PositionInt =
        ULS_VisualBinding.FieldRef<Thing, IntVec3>("positionInt", ReportMissing);

    private static readonly AccessTools.FieldRef<Thing, Rot4> RotationInt =
        ULS_VisualBinding.FieldRef<Thing, Rot4>("rotationInt", ReportMissing);

    internal static bool Available => MapIndexOrState != null && PositionInt != null && RotationInt != null;

    private readonly Thing thing;
    private readonly sbyte mapIndexOrState;
    private readonly IntVec3 position;
    private readonly Rot4 rotation;

    internal ULS_ContainedPose(Thing thing, Map map, IntVec3 cell, Rot4 rot)
    {
        this.thing = thing;
        mapIndexOrState = MapIndexOrState(thing);
        position = PositionInt(thing);
        rotation = RotationInt(thing);
        MapIndexOrState(thing) = (sbyte)map.Index;
        PositionInt(thing) = cell;
        RotationInt(thing) = rot;
    }

    public void Dispose()
    {
        if (thing == null)
        {
            return;
        }

        MapIndexOrState(thing) = mapIndexOrState;
        PositionInt(thing) = position;
        RotationInt(thing) = rotation;
    }
}
