namespace Universal_Lift_Structure;

internal static class ULS_RoofSupport
{
    internal static bool IsVanillaRoofHolder(IntVec3 cell, Map map)
    {
        Building edifice = cell.GetEdifice(map);
        return edifice != null && edifice.def.holdsRoof;
    }

    internal static bool OnlyLiftStructureSupports(IntVec3 c, Map map, HashSet<IntVec3> plannedExtra = null)
    {
        if (!c.InBounds(map) || c.Fogged(map) || c.Roofed(map))
        {
            return false;
        }

        Area_BuildRoof buildRoof = map.areaManager.BuildRoof;
        bool liftStructure = false;
        bool supported = WithinRangeOfRoofHolder(c, map, false,
            cell =>
            {
                if (!IsVanillaRoofHolder(cell, map))
                {
                    return false;
                }

                if (HoldsRoofForBuilding(cell, map))
                {
                    return true;
                }

                liftStructure = true;
                return false;
            },
            cell => buildRoof[cell] || plannedExtra?.Contains(cell) == true);
        return !supported && liftStructure;
    }

    internal static bool HoldsRoofForBuilding(IntVec3 cell, Map map)
    {
        Building edifice = cell.GetEdifice(map);
        if (edifice == null || !edifice.def.holdsRoof)
        {
            return false;
        }

        if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
        {
            return true;
        }

        return map.GetComponent<ULS_ControllerGroupMapComponent>()
            ?.IsGroupDisabled(controller.ControllerGroupId) == true;
    }

    internal static bool WithinRangeOfRoofHolder(IntVec3 c, Map map, bool assumeNonNoRoofCellsAreRoofed,
        Func<IntVec3, bool> holdsRoofAt, Func<IntVec3, bool> plannedAt = null)
    {
        bool connected = false;
        map.floodFiller.FloodFill(c,
            (IntVec3 x) => (x.Roofed(map) || x == c || plannedAt?.Invoke(x) == true ||
                            (assumeNonNoRoofCellsAreRoofed && !map.areaManager.NoRoof[x])) &&
                           x.InHorDistOf(c, RoofCollapseUtility.RoofMaxSupportDistance),
            delegate(IntVec3 x)
            {
                for (int i = 0; i < 5; i++)
                {
                    IntVec3 c2 = x + GenAdj.CardinalDirectionsAndInside[i];
                    if (c2.InBounds(map) && c2.InHorDistOf(c, RoofCollapseUtility.RoofMaxSupportDistance) &&
                        holdsRoofAt(c2))
                    {
                        connected = true;
                        return true;
                    }
                }

                return false;
            });
        return connected;
    }

    internal static bool ConnectedToRoofHolder(IntVec3 c, Map map, bool assumeRoofAtRoot,
        Func<IntVec3, bool> holdsRoofAt)
    {
        bool connected = false;
        map.floodFiller.FloodFill(c,
            (IntVec3 x) => (x.Roofed(map) || ((x == c) & assumeRoofAtRoot)) && !connected,
            delegate(IntVec3 x)
            {
                for (int i = 0; i < 5; i++)
                {
                    IntVec3 c2 = x + GenAdj.CardinalDirectionsAndInside[i];
                    if (c2.InBounds(map) && holdsRoofAt(c2))
                    {
                        connected = true;
                        break;
                    }
                }
            });
        return connected;
    }

    internal static bool ConnectsToRoofHolder(IntVec3 c, Map map, HashSet<IntVec3> visitedCells,
        Func<IntVec3, bool> holdsRoofAt)
    {
        bool connected = false;
        map.floodFiller.FloodFill(c, (IntVec3 x) => x.Roofed(map) && !connected, delegate(IntVec3 x)
        {
            if (visitedCells.Contains(x))
            {
                connected = true;
            }
            else
            {
                visitedCells.Add(x);
                for (int i = 0; i < 5; i++)
                {
                    IntVec3 c2 = x + GenAdj.CardinalDirectionsAndInside[i];
                    if (c2.InBounds(map) && holdsRoofAt(c2))
                    {
                        connected = true;
                        return;
                    }
                }
            }
        });
        return connected;
    }
}
