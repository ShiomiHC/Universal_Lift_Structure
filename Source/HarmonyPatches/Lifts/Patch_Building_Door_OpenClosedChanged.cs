namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Building_Door), "CheckClearReachabilityCacheBecauseOpenedOrClosed")]
internal static class Patch_Building_Door_OpenClosedChanged
{
    public static void Postfix(Building_Door __instance)
    {
        Map map = __instance?.Map;
        if (map == null)
        {
            return;
        }

        foreach (IntVec3 cell in __instance.OccupiedRect())
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
            {
                controller.InvalidateGizmoCache();
                return;
            }
        }
    }
}
