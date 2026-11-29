namespace Universal_Lift_Structure;

internal static class ULS_DeckTerrainRender
{
    internal static bool PresentsDeckAbsent(Map map, IntVec3 c, out Comp_ULS_ControllerDeck deck)
    {
        deck = null;
        return c.InBounds(map) && map.terrainGrid.FoundationAt(c) == ULS_TerrainDefOf.ULS_LiftBase &&
               PresentsDeckAbsentOnDeck(map, c, out deck);
    }

    private static bool PresentsDeckAbsentOnDeck(Map map, IntVec3 c, out Comp_ULS_ControllerDeck deck)
    {
        deck = null;
        if (ULS_LiftPresentation.AnimationActive ||
            !ULS_Utility.TryGetControllerAt(map, c, out Building_LiftController controller) ||
            !controller.InLiftProcess || controller.PresentedPhase != ULS_LiftPhase.Lowered)
        {
            return false;
        }

        deck = controller.TryGetComp<Comp_ULS_ControllerDeck>();
        return deck is { ExposesWaterWhenLowered: true };
    }

    internal static TerrainDef RenderTerrainAt(TerrainGrid grid, IntVec3 c, Map map)
    {
        if (!IsDeckCell(grid, c))
        {
            return grid.TerrainAt(c);
        }

        if (PresentsDeckAbsentOnDeck(map, c, out Comp_ULS_ControllerDeck deck))
        {
            return TerrainAfterLower(grid, c, deck);
        }

        return DisplacedAt(map, c)?.floor ?? SurfaceOver(grid.TopTerrainAt(c));
    }

    private static TerrainDef SurfaceOver(TerrainDef top)
    {
        return top.exposesToVacuum ? ULS_TerrainDefOf.ULS_LiftBase : top;
    }

    internal static ColorDef RenderColorAt(TerrainGrid grid, IntVec3 c, Map map)
    {
        return IsDeckCell(grid, c) ? DisplacedAt(map, c)?.floorColor : grid.ColorAt(c);
    }

    private static TerrainDef TerrainAfterLower(TerrainGrid grid, IntVec3 c, Comp_ULS_ControllerDeck deck)
    {
        return deck.Displaced?.floor ?? grid.TopTerrainAt(c);
    }

    internal static TerrainDef RenderNeighborTerrainAt(TerrainGrid grid, IntVec3 c, Map map)
    {
        if (IsDeckCell(grid, c) && PresentsDeckAbsentOnDeck(map, c, out Comp_ULS_ControllerDeck deck))
        {
            return TerrainAfterLower(grid, c, deck);
        }

        return grid.TerrainAt(c);
    }

    internal static ColorDef RenderNeighborColorAt(TerrainGrid grid, IntVec3 c, Map map)
    {
        if (IsDeckCell(grid, c) && PresentsDeckAbsentOnDeck(map, c, out Comp_ULS_ControllerDeck deck))
        {
            return deck.Displaced?.floorColor;
        }

        return grid.ColorAt(c);
    }

    internal static TerrainDef RenderFoundationAt(TerrainGrid grid, IntVec3 c, Map map)
    {
        TerrainDef foundation = grid.FoundationAt(c);
        if (foundation == ULS_TerrainDefOf.ULS_LiftBase &&
            PresentsDeckAbsentOnDeck(map, c, out _))
        {
            return null;
        }

        return foundation;
    }

    internal static bool PresentedOpenWaterAt(Map map, IntVec3 c)
    {
        if (!c.InBounds(map))
        {
            return false;
        }

        if (PresentsDeckAbsent(map, c, out Comp_ULS_ControllerDeck deck))
        {
            if (deck.Displaced?.floor != null)
            {
                return false;
            }

            TerrainDef top = map.terrainGrid.TopTerrainAt(c);
            return top.passability == Traversability.Impassable ||
                   top.affordances.Contains(TerrainDefOf.Bridge.terrainAffordanceNeeded);
        }

        if (map.terrainGrid.FoundationAt(c) != null)
        {
            return false;
        }

        return map.terrainGrid.TerrainAt(c).passability == Traversability.Impassable ||
               c.SupportsStructureType(map, TerrainDefOf.Bridge.terrainAffordanceNeeded);
    }

    private static ULS_DisplacedTerrain DisplacedAt(Map map, IntVec3 c)
    {
        return ULS_Utility.TryGetControllerAt(map, c, out Building_LiftController controller)
            ? controller.TryGetComp<Comp_ULS_ControllerDeck>()?.Displaced
            : null;
    }

    private static bool IsDeckCell(TerrainGrid grid, IntVec3 c)
    {
        return grid.FoundationAt(c) == ULS_TerrainDefOf.ULS_LiftBase;
    }
}
