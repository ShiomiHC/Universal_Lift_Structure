namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(MapDrawer), nameof(MapDrawer.MapMeshDirty),
    new[] { typeof(IntVec3), typeof(ulong), typeof(bool), typeof(bool) })]
internal static class Patch_MapDrawer_MapMeshDirty_LiftDrawPlan
{
    private static readonly AccessTools.FieldRef<MapDrawer, Map> DrawerMap =
        AccessTools.FieldRefAccess<MapDrawer, Map>("map");

    private static ulong relevantFlags;

    public static void Postfix(MapDrawer __instance, IntVec3 loc, ulong dirtyFlags, bool regenAdjacentCells)
    {
        if (relevantFlags == 0)
        {
            relevantFlags = (ulong)MapMeshFlagDefOf.Buildings | (ulong)MapMeshFlagDefOf.Things |
                            (ulong)MapMeshFlagDefOf.Snow | (ulong)MapMeshFlagDefOf.Sand |
                            (ulong)MapMeshFlagDefOf.Pollution | (ulong)ULS_MapMeshFlagDefOf.ULS_ControllerGlow;
        }

        if ((dirtyFlags & relevantFlags) == 0)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = DrawerMap(__instance)?.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp is not { HasAnyLiftRun: true })
        {
            return;
        }

        foreach (ULS_GroupLiftRun run in groupComp.InFlightLiftRuns)
        {
            run.drawPlan.NoteMapMeshDirty(loc, regenAdjacentCells);
        }
    }
}
