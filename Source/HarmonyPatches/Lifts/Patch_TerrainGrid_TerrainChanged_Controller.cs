namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(TerrainGrid), "DoTerrainChangedEffects")]
internal static class Patch_TerrainGrid_TerrainChanged_Controller
{
    private static readonly AccessTools.FieldRef<TerrainGrid, Map> GridMap =
        AccessTools.FieldRefAccess<TerrainGrid, Map>("map");

    public static void Postfix(TerrainGrid __instance, IntVec3 c, TerrainDef oldFoundation)
    {
        Map map = GridMap(__instance);
        if (map == null || !ULS_Utility.TryGetControllerAt(map, c, out Building_LiftController controller))
        {
            return;
        }

        if (oldFoundation is { IsSubstructure: true } && __instance.FoundationAt(c) == null &&
            controller.GetComp<Comp_ULS_ControllerDeck>() is { } deck)
        {
            deck.SyncToLoweredState(map);
        }

        if (controller.ControllerGroupId >= 1)
        {
            controller.InvalidateGizmoCache();
        }

        if (ModsConfig.OdysseyActive &&
            (oldFoundation?.IsSubstructure ?? false) != (__instance.FoundationAt(c)?.IsSubstructure ?? false))
        {
            map.GetComponent<ULS_ControllerGroupMapComponent>()?.NotifyControllerConnectivityChanged(c);
        }
    }
}
