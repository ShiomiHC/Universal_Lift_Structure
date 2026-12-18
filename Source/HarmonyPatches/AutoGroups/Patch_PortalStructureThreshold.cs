using Verse.AI;

namespace Universal_Lift_Structure;

[HarmonyPatch]
public static class Patch_PortalStructureThreshold
{
    [HarmonyPatch(typeof(RegionDirtyer), "DirtyRegionForThing")]
    [HarmonyPrefix]
    public static bool DirtyRegionForThing_Prefix(Thing b) => !ULS_AutoGroupPathing.TryDeferPortalStructure(b);

    [HarmonyPatch(typeof(Pathing), nameof(Pathing.RecalculatePerceivedPathCostUnderThing))]
    [HarmonyPrefix]
    public static bool RecalculatePerceivedPathCostUnderThing_Prefix(Thing thing)
    {
        if (!ULS_AutoGroupPathing.TryDeferPortalStructure(thing))
        {
            return true;
        }

        thing.Map.pathFinder.MapData.Notify_CellDelta(thing.OccupiedRect());
        return false;
    }
}
