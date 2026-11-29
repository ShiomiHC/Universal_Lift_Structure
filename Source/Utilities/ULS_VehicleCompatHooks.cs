namespace Universal_Lift_Structure;

internal static class ULS_VehicleCompatHooks
{
    internal static Action<Map, IntVec3> DirtyPathCost;

    internal static Func<Map, IntVec3, string> ReconcileRegionTypeAt;

    internal static Action<Map> ClearReachability;

    internal static Func<object, int, IntVec3> PathPeek;

    internal static Func<object, int> PathNodesLeft;
}
