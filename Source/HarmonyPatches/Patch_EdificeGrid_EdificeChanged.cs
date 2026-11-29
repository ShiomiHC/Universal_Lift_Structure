namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(EdificeGrid), nameof(EdificeGrid.Register))]
internal static class Patch_EdificeGrid_Register
{
    internal static readonly AccessTools.FieldRef<EdificeGrid, Map> GridMap =
        AccessTools.FieldRefAccess<EdificeGrid, Map>("map");

    public static void Postfix(Building ed, EdificeGrid __instance)
    {
        InvalidateGroupsUnder(GridMap(__instance), ed);
    }

    internal static void InvalidateGroupsUnder(Map map, Building building)
    {
        if (map == null || building == null)
        {
            return;
        }

        using var _ = new PooledHashSet<int>(out var groupIds);
        Func<Map, IntVec3, bool, IntVec3> stacked = ULS_FloorCompatHooks.StackedCell;
        foreach (IntVec3 cell in building.OccupiedRect())
        {
            InvalidateGroupAt(map, cell, groupIds);
            if (stacked != null)
            {
                IntVec3 above = stacked(map, cell, true);
                if (above.IsValid && above.InBounds(map))
                {
                    InvalidateGroupAt(map, above, groupIds);
                }
            }
        }
    }

    private static void InvalidateGroupAt(Map map, IntVec3 cell, HashSet<int> groupIds)
    {
        if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) &&
            controller.ControllerGroupId >= 1 && groupIds.Add(controller.ControllerGroupId))
        {
            controller.InvalidateGizmoCache();
        }
    }
}

[HarmonyPatch(typeof(EdificeGrid), nameof(EdificeGrid.DeRegister))]
internal static class Patch_EdificeGrid_DeRegister
{
    public static void Prefix(Building ed, EdificeGrid __instance)
    {
        Patch_EdificeGrid_Register.InvalidateGroupsUnder(
            Patch_EdificeGrid_Register.GridMap(__instance), ed);
    }
}

