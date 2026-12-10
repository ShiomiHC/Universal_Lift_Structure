namespace Universal_Lift_Structure;

internal static class ULS_RoofCollapseCause
{
    [ULS_ScratchBuffer, ThreadStatic] private static Map currentMap;

    private static HashSet<IntVec3> RecordOf(Map map)
    {
        return map?.GetComponent<ULS_ControllerGroupMapComponent>()?.loweredRoofCollapseCells;
    }

    internal static void RecordNewlyMarked(Map map, List<IntVec3> markedCells, int countBefore)
    {
        HashSet<IntVec3> recorded = RecordOf(map);
        if (recorded == null || markedCells == null)
        {
            return;
        }

        for (int i = countBefore; i < markedCells.Count; i++)
        {
            recorded.Add(markedCells[i]);
        }
    }

    internal static void BeginCollapse(Map map)
    {
        currentMap = map;
    }

    internal static void EndCollapse()
    {
        Map map = currentMap;
        currentMap = null;
        RecordOf(map)?.Clear();
    }

    internal static string CurrentKey()
    {
        return CurrentKeyForMap(currentMap);
    }

    internal static string CurrentKeyForMap(Map map)
    {
        return ShouldReportLowered(map) ? "ULS_Message_Roof_LoweredCollapse" : "RoofCollapsed";
    }

    internal static bool ShouldReportLowered(Map map)
    {
        HashSet<IntVec3> recorded = RecordOf(map);
        if (recorded == null || recorded.Count == 0)
        {
            return false;
        }

        List<IntVec3> marked = map.roofCollapseBuffer.CellsMarkedToCollapse;
        for (int i = 0; i < marked.Count; i++)
        {
            if (recorded.Contains(marked[i]))
            {
                return true;
            }
        }

        return false;
    }
}
