namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(MapDrawer), nameof(MapDrawer.MapMeshDrawerUpdate_First))]
internal static class Patch_MapDrawer_MapMeshDrawerUpdate_First_HeldDirectDrive
{
    private static readonly AccessTools.FieldRef<MapDrawer, Map> DrawerMap =
        ULS_VisualBinding.FieldRef<MapDrawer, Map>("map",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_HeldLayer_DrawerMapMissing",
                ULS_LogLocate.VanillaMember("MapDrawer.map")));

    private static void Prefix(MapDrawer __instance)
    {
        if (DrawerMap != null && ULS_MapComps.TryGet(DrawerMap(__instance), out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            groupComp.HeldReprint.FlushHeldReprints();
        }
    }
}
