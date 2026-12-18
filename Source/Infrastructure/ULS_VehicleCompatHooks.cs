namespace Universal_Lift_Structure;

internal static class ULS_VehicleCompatHooks
{
    internal static Action<Map, IntVec3> DirtyPathCost;

    internal static Func<Map, IntVec3, string> ReconcileRegionTypeAt;

    internal static Action<Map> ClearReachability;

    internal static Func<Pawn, bool> IsVehicle;

    internal static Func<Pawn, ThingDef, bool> Impassable;

    internal static Func<object, int, IntVec3> PathPeek;

    internal static Func<object, int> PathNodesLeft;

    internal static Func<Pawn, IntVec3, IntVec3, bool, List<IntVec3>, bool> StepCells;

    internal static Func<Pawn, HashSet<IntVec3>, bool> RosterCells;
}
