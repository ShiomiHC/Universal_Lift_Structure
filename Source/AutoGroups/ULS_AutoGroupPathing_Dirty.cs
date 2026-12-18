using System.Reflection;

namespace Universal_Lift_Structure;

public static partial class ULS_AutoGroupPathing
{
    private static readonly MethodInfo s_RegionSetRegionDirty =
        AccessTools.Method(typeof(RegionDirtyer), "SetRegionDirty")
        ?? throw new MissingMethodException(nameof(RegionDirtyer), "SetRegionDirty");

    private static readonly FieldInfo s_RegionUpdaterWorking =
        AccessTools.Field(typeof(RegionAndRoomUpdater), "working")
        ?? throw new MissingFieldException(nameof(RegionAndRoomUpdater), "working");

    public static void DirtyRegionAt(Map map, IntVec3 cell, bool forceRing = false)
    {
        if (map == null || !cell.InBounds(map))
        {
            return;
        }

        if ((bool)s_RegionUpdaterWorking.GetValue(map.regionAndRoomUpdater))
        {
            ULS_LogText.Report("ULS_Log_Error_Internal_AutoGroup_DirtyDuringRegionRebuild", cell);
            return;
        }

        bool ring = forceRing || RegionTypeUtility.GetExpectedRegionType(cell, map) != RegionType.Portal;
        foreach (IntVec3 c in CellRect.CenteredOn(cell, ring ? 1 : 0).ClipInsideMap(map))
        {
            Region region = map.regionGrid.GetValidRegionAt_NoRebuild(c);
            if (region != null)
            {
                SetRegionDirty(map, region);
            }
        }
    }

    private static void SetRegionDirty(Map map, Region region)
    {
        foreach (IntVec3 c in region.Cells)
        {
            map.TemperatureVacuumCache.TryCacheRegionTempInfo(c, region);
        }

        s_RegionSetRegionDirty.Invoke(map.regionDirtyer, new object[] { region, true });
    }

    public static void FlushDirtyRegions(Map map)
    {
        if (map != null && map.regionDirtyer.AnyDirty)
        {
            map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
        }
    }

    [ULS_ScratchBuffer]
    private static Map s_DeferMap;
    [ULS_ScratchBuffer] private static readonly Dictionary<IntVec3, bool> s_DeferredCells = new();
    [ULS_ScratchBuffer] private static readonly List<IntVec3> s_DeferredOrder = new();
    [ULS_ScratchBuffer] private static readonly HashSet<IntVec3> s_DeferredStructureCells = new();
    private static bool s_DeferredClearReachability;

    public readonly struct DeferredDirtyScope : IDisposable
    {
        private readonly Map map;

        internal DeferredDirtyScope(Map map)
        {
            this.map = map;
        }

        public void Dispose()
        {
            if (map != null && map == s_DeferMap)
            {
                FlushDeferredDirty(map);
            }
        }
    }

    public static DeferredDirtyScope DeferDirty(Map map)
    {
        if (map == null)
        {
            return default;
        }

        if (s_DeferMap != null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Internal_AutoGroup_NestedDeferredDirty", s_DeferMap.uniqueID, map.uniqueID);
            return default;
        }

        s_DeferMap = map;
        return new DeferredDirtyScope(map);
    }

    public static DeferredDirtyScope JoinDeferDirty(Map map) =>
        map != null && map == s_DeferMap ? default : DeferDirty(map);

    private static bool TryDeferCell(Map map, IntVec3 cell, bool full)
    {
        if (map != s_DeferMap)
        {
            return false;
        }

        if (s_DeferredCells.TryGetValue(cell, out bool wasFull))
        {
            if (full && !wasFull)
            {
                s_DeferredCells[cell] = true;
            }
        }
        else
        {
            s_DeferredCells.Add(cell, full);
            s_DeferredOrder.Add(cell);
        }

        return true;
    }

    internal static bool TryDeferPortalStructure(Thing thing)
    {
        Map map = thing.Map;
        if (s_DeferMap == null || map != s_DeferMap)
        {
            return false;
        }

        CellRect rect = thing.OccupiedRect();
        foreach (IntVec3 cell in rect)
        {
            if (!cell.InBounds(map) ||
                map.regionGrid.GetValidRegionAt_NoRebuild(cell) is not { type: RegionType.Portal, door: null })
            {
                return false;
            }
        }

        foreach (IntVec3 cell in rect)
        {
            TryDeferCell(map, cell, full: true);
            s_DeferredStructureCells.Add(cell);
        }

        return true;
    }

    private static void FlushDeferredDirty(Map map)
    {
        s_DeferMap = null;
        bool clear = s_DeferredClearReachability;
        s_DeferredClearReachability = false;
        try
        {
            for (int i = 0; i < s_DeferredOrder.Count; i++)
            {
                IntVec3 cell = s_DeferredOrder[i];
                if (s_DeferredCells[cell])
                {
                    DirtyPathingAt(map, cell);
                }
                else
                {
                    DirtyPathCostAt(map, cell);
                }
            }

            if (s_DeferredStructureCells.Count > 0)
            {
                RefreshWallEqualizeAround(map, s_DeferredStructureCells);
            }
        }
        finally
        {
            s_DeferredStructureCells.Clear();
            s_DeferredOrder.Clear();
            s_DeferredCells.Clear();
        }

        if (clear)
        {
            ClearReachability(map);
        }
    }

    private static void RefreshWallEqualizeAround(Map map, HashSet<IntVec3> cells)
    {
        FlushDirtyRegions(map);
        using var pooled = new PooledHashSet<Room>(out var rooms);
        foreach (IntVec3 cell in cells)
        {
            foreach (IntVec3 direction in GenAdj.CardinalDirections)
            {
                IntVec3 beside = cell + direction;
                if (beside.InBounds(map) && beside.GetRoom(map) is { } room && rooms.Add(room))
                {
                    room.TempTracker.RoofChanged();
                }
            }
        }
    }

    private static bool RegionTypeUnchanged(Map map, IntVec3 cell)
    {
        Region region = map.regionGrid.GetValidRegionAt_NoRebuild(cell);
        RegionType expected = cell.GetExpectedRegionType(map);
        if (region == null)
        {
            return expected == RegionType.None;
        }

        return region.type == expected && (expected != RegionType.Portal || region.door == cell.GetDoor(map));
    }

    public static void DirtyPathingAtLeaving(Map map, IntVec3 cell)
    {
        DirtyPathingAtNow(map, cell);
        DirtyRegionAt(map, cell, forceRing: true);
        ClearReachabilityNow(map);
    }

    public static void DirtyPathingAt(Map map, IntVec3 cell)
    {
        if (map == null || !cell.InBounds(map) || TryDeferCell(map, cell, full: true))
        {
            return;
        }

        DirtyPathingAtNow(map, cell);
    }

    private static void DirtyPathingAtNow(Map map, IntVec3 cell)
    {
        if (map == null || !cell.InBounds(map))
        {
            return;
        }

        Patch_PathFinderMapData_CostOnlyDelta.Recalculate(map, cell, keepFacts: false);
        DirtyRegionAtIfRetyped(map, cell);
        ULS_VehicleCompatHooks.DirtyPathCost?.Invoke(map, cell);
    }

    private static void DirtyRegionAtIfRetyped(Map map, IntVec3 cell)
    {
        if (!RegionTypeUnchanged(map, cell))
        {
            DirtyRegionAt(map, cell);
            return;
        }

        if (map.Biome.inVacuum &&
            map.regionGrid.GetValidRegionAt_NoRebuild(cell) is { type: RegionType.Portal, door: null })
        {
            map.GetComponent<VacuumComponent>().Dirty();
        }
    }

    public static void DirtyPathCostAt(Map map, IntVec3 cell)
    {
        if (map == null || !cell.InBounds(map) || TryDeferCell(map, cell, full: false))
        {
            return;
        }

        map.pathing.RecalculatePerceivedPathCostAt(cell);
        ULS_VehicleCompatHooks.DirtyPathCost?.Invoke(map, cell);
    }

    public static void DirtyPathingForController(Map map, Building_LiftController controller)
    {
        if (map == null || controller == null)
        {
            return;
        }

        foreach (IntVec3 cell in controller.OccupiedRect())
        {
            DirtyPathingAt(map, cell);
        }
    }

    public static void DirtyPathingForControllerLeaving(Map map, Building_LiftController controller)
    {
        if (map == null || controller == null)
        {
            return;
        }

        foreach (IntVec3 cell in controller.OccupiedRect())
        {
            DirtyPathingAtLeaving(map, cell);
        }
    }

    public static void DirtyPathCostForController(Map map, Building_LiftController controller)
    {
        if (map == null || controller == null)
        {
            return;
        }

        foreach (IntVec3 cell in controller.OccupiedRect())
        {
            if (!cell.InBounds(map) || TryDeferCell(map, cell, full: false))
            {
                continue;
            }

            Patch_PathFinderMapData_CostOnlyDelta.Recalculate(map, cell, keepFacts: true);
            ULS_VehicleCompatHooks.DirtyPathCost?.Invoke(map, cell);
        }
    }

    public static void NotifyPassageChangedForController(Map map, Building_LiftController controller)
    {
        DirtyPathingForController(map, controller);
        ClearReachability(map);
    }

    public static void DirtyPathingForGroup(Map map, int groupId)
    {
        if (map == null || groupId < 1)
        {
            return;
        }

        if (!ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            return;
        }

        using var pooled = new PooledList<IntVec3>(out var cells);
        groupComp.CopyGroupControllerCells(groupId, cells);
        for (int i = 0; i < cells.Count; i++)
        {
            DirtyPathingAt(map, cells[i]);
        }
    }

    public static void ClearReachability(Map map)
    {
        if (map != null && map == s_DeferMap)
        {
            s_DeferredClearReachability = true;
            return;
        }

        ClearReachabilityNow(map);
    }

    private static void ClearReachabilityNow(Map map)
    {
        if (map == null)
        {
            return;
        }

        ClearReachabilityCaches(map);

        if (map.listerBuildings.allBuildingsAnimalPenMarkers.Count > 0)
        {
            map.animalPenManager.RebuildAllPens();
        }
    }

    private static void ClearReachabilityCaches(Map map)
    {
        map.reachability?.ClearCache();
        map.GetComponent<ULS_ControllerGroupMapComponent>()?.TrayExpansion.ExpireReach();
        ULS_VehicleCompatHooks.ClearReachability?.Invoke(map);
    }

    public static void NotifyDraftedChanged(Pawn pawn)
    {
        if (pawn is { Spawned: true } &&
            ULS_MapComps.TryGet(pawn.Map, out _, out ULS_AutoGroupMapComponent autoComp) &&
            autoComp is { AnyDoorGroup: true })
        {
            ClearReachabilityCaches(pawn.Map);
        }
    }

    public static void NotifyPassageChanged(Map map, int groupId)
    {
        DirtyPathingForGroup(map, groupId);
        ClearReachability(map);
    }

    public static void NotifyPassageChangedAt(Map map, IntVec3 cell)
    {
        DirtyPathingAt(map, cell);
        ClearReachability(map);
    }
}
