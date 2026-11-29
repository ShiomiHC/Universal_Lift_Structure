namespace Universal_Lift_Structure;

internal static class ULS_RoofCollapsePrediction
{
    internal static HashSet<IntVec3> WouldCollapse(Map map, HashSet<IntVec3> lowerCells)
    {
        HashSet<IntVec3> result = new HashSet<IntVec3>();
        if (map == null || lowerCells == null || lowerCells.Count == 0)
        {
            return result;
        }

        bool HoldsRoofAt(IntVec3 cell)
        {
            return !lowerCells.Contains(cell) && ULS_RoofSupport.IsVanillaRoofHolder(cell, map);
        }

        using var visited = new PooledHashSet<IntVec3>(out var visitedCells);
        CheckFlyingRoofs(map, lowerCells, HoldsRoofAt, visitedCells, result);

        using var tooFar = new PooledList<IntVec3>(out var tooFarCells);
        foreach (IntVec3 position in lowerCells)
        {
            for (int i = 0; i < RoofCollapseUtility.RoofSupportRadialCellsCount; i++)
            {
                IntVec3 cell = position + GenRadial.RadialPattern[i];
                if (!cell.InBounds(map) || !map.roofGrid.Roofed(cell))
                {
                    continue;
                }

                RoofDef roof = map.roofGrid.RoofAt(cell);
                if (roof == null || !roof.canCollapse || map.roofCollapseBuffer.IsMarkedToCollapse(cell) ||
                    result.Contains(cell))
                {
                    continue;
                }

                if (!ULS_RoofSupport.WithinRangeOfRoofHolder(cell, map, false, HoldsRoofAt))
                {
                    result.Add(cell);
                    tooFarCells.Add(cell);
                }
            }
        }

        CheckFlyingRoofs(map, tooFarCells, HoldsRoofAt, visitedCells, result);
        return result;
    }

    private static void CheckFlyingRoofs(Map map, IEnumerable<IntVec3> roots, Func<IntVec3, bool> holdsRoofAt,
        HashSet<IntVec3> visitedCells, HashSet<IntVec3> result)
    {
        visitedCells.Clear();
        foreach (IntVec3 root in roots)
        {
            for (int i = 0; i < 5; i++)
            {
                IntVec3 neighbor = root + GenAdj.CardinalDirectionsAndInside[i];
                if (!neighbor.InBounds(map) || !neighbor.Roofed(map) || visitedCells.Contains(neighbor) ||
                    map.roofCollapseBuffer.IsMarkedToCollapse(neighbor) || result.Contains(neighbor) ||
                    ULS_RoofSupport.ConnectsToRoofHolder(neighbor, map, visitedCells, holdsRoofAt))
                {
                    continue;
                }

                map.floodFiller.FloodFill(neighbor, x => x.Roofed(map), x => result.Add(x));
            }
        }

        visitedCells.Clear();
    }
}
