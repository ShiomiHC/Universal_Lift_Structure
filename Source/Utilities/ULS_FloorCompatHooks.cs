namespace Universal_Lift_Structure;

internal static class ULS_FloorCompatHooks
{
    internal static Func<Map, IntVec3, bool> IsLiftColumn;

    internal static Func<Map, IntVec3, bool, IntVec3> StackedCell;
}
