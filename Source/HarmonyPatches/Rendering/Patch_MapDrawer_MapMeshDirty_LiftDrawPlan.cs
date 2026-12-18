namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(MapDrawer), nameof(MapDrawer.MapMeshDirty),
    new[] { typeof(IntVec3), typeof(ulong), typeof(bool), typeof(bool) })]
internal static class Patch_MapDrawer_MapMeshDirty_LiftDrawPlan
{
    internal static readonly AccessTools.FieldRef<MapDrawer, Map> DrawerMap =
        ULS_VisualBinding.FieldRef<MapDrawer, Map>("map",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_LiftDrawPlan_DrawerMapMissing",
                ULS_LogLocate.VanillaMember("MapDrawer.map")));

    private static ulong buildingsFlag;
    private static ulong thingsFlag;
    private static ulong groundCoverFlags;
    private static ulong terrainFlag;

    public static void Postfix(MapDrawer __instance, IntVec3 loc, ulong dirtyFlags, bool regenAdjacentCells,
        bool regenAdjacentSections)
    {
        if (DrawerMap == null)
        {
            return;
        }

        Map map = DrawerMap(__instance);
        if (map == null)
        {
            return;
        }

        if (Current.ProgramState != ProgramState.Playing)
        {
            if (map.GetComponent<ULS_ControllerGroupMapComponent>() is { } loading)
            {
                Report(loading, loc, dirtyFlags, regenAdjacentCells);
            }

            return;
        }

        if (!ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            return;
        }

        Report(groupComp, loc, dirtyFlags, regenAdjacentCells);
        groupComp.Dirty.CellChanged(__instance, loc, dirtyFlags, (dirtyFlags & thingsFlag) != 0, regenAdjacentCells,
            regenAdjacentSections);
    }

    internal static void Report(ULS_ControllerGroupMapComponent groupComp, IntVec3 loc, ulong dirtyFlags,
        bool regenAdjacentCells)
    {
        if (buildingsFlag == 0)
        {
            buildingsFlag = (ulong)MapMeshFlagDefOf.Buildings;
            thingsFlag = (ulong)MapMeshFlagDefOf.Things;
            groundCoverFlags = (ulong)MapMeshFlagDefOf.Snow | (ulong)MapMeshFlagDefOf.Sand |
                               (ulong)MapMeshFlagDefOf.Pollution;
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

        if ((dirtyFlags & terrainFlag) != 0)
        {
            kind |= ULS_CellChangeKind.Terrain;
        }

        if (kind == ULS_CellChangeKind.None)
        {
            return;
        }

        CellRect changed = regenAdjacentCells ? CellRect.SingleCell(loc).ExpandedBy(1) : CellRect.SingleCell(loc);

        groupComp.RenderView.CellIndex.Report(changed, kind);
    }
}

[HarmonyPatch(typeof(PowerNetManager), nameof(PowerNetManager.NotifyDrawersForWireUpdate))]
internal static class Patch_PowerNetManager_WireUpdate
{
    [ThreadStatic] private static int depth;
    internal static bool Active => depth > 0;
    public static void Prefix() => depth++;
    public static void Finalizer() => depth--;
}

[HarmonyPatch(typeof(MapDrawer), nameof(MapDrawer.WholeMapChanged))]
internal static class Patch_MapDrawer_WholeMapChanged
{
    public static void Postfix(MapDrawer __instance, ulong change)
    {
        if (Patch_MapDrawer_MapMeshDirty_LiftDrawPlan.DrawerMap?.Invoke(__instance) is { } map &&
            ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            groupComp.Dirty.WholeMapChanged(change);
        }
    }
}
