namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(MapDrawer), nameof(MapDrawer.MapMeshDirty),
    new[] { typeof(IntVec3), typeof(ulong), typeof(bool), typeof(bool) })]
internal static class Patch_MapDrawer_MapMeshDirty_LiftDrawPlan
{
    private static readonly AccessTools.FieldRef<MapDrawer, Map> DrawerMap =
        ULS_VisualBinding.FieldRef<MapDrawer, Map>("map",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_LiftDrawPlan_DrawerMapMissing",
                ULS_LogLocate.VanillaMember("MapDrawer.map")));

    private static ulong buildingsFlag;
    private static ulong thingsFlag;
    private static ulong groundCoverFlags;
    private static ulong controllerGlowFlag;
    private static ulong terrainFlag;

    public static void Postfix(MapDrawer __instance, IntVec3 loc, ulong dirtyFlags, bool regenAdjacentCells)
    {
        if (DrawerMap == null)
        {
            return;
        }

        if (buildingsFlag == 0)
        {
            buildingsFlag = (ulong)MapMeshFlagDefOf.Buildings;
            thingsFlag = (ulong)MapMeshFlagDefOf.Things;
            groundCoverFlags = (ulong)MapMeshFlagDefOf.Snow | (ulong)MapMeshFlagDefOf.Sand |
                               (ulong)MapMeshFlagDefOf.Pollution;
            controllerGlowFlag = (ulong)ULS_MapMeshFlagDefOf.ULS_ControllerGlow;
            terrainFlag = (ulong)MapMeshFlagDefOf.Terrain;
        }

        ULS_CellChangeKind kind = ULS_CellChangeKind.None;
        if ((dirtyFlags & buildingsFlag) != 0)
        {
            kind |= ULS_CellChangeKind.Buildings;
        }

        if ((dirtyFlags & thingsFlag) != 0)
        {
            kind |= ULS_CellChangeKind.Things;
        }

        if ((dirtyFlags & groundCoverFlags) != 0)
        {
            kind |= ULS_CellChangeKind.GroundCover;
        }

        if ((dirtyFlags & controllerGlowFlag) != 0)
        {
            kind |= ULS_CellChangeKind.ControllerGlow;
        }

        if ((dirtyFlags & terrainFlag) != 0)
        {
            kind |= ULS_CellChangeKind.Terrain;
        }

        if (kind == ULS_CellChangeKind.None)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = DrawerMap(__instance)?.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null)
        {
            return;
        }

        CellRect changed = regenAdjacentCells ? CellRect.SingleCell(loc).ExpandedBy(1) : CellRect.SingleCell(loc);

        groupComp.RenderView.CellIndex.Report(changed, kind);
    }
}
