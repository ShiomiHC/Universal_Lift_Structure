namespace Universal_Lift_Structure;

internal static class ULS_HeldSet
{
    internal static bool IsHeld(Thing thing)
    {
        if (thing is not Building { Spawned: true } building || !ULS_LiftPresentation.AnimationActive(building.Map))
        {
            return false;
        }

        if (building is Building_LiftController)
        {
            return true;
        }

        Map map = building.Map;
        return map.edificeGrid[building.Position] == building &&
               ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _) &&
               groupComp.HasControllerAt(building.Position) &&
               (ULS_LoweredContents.WouldCollectDef(building.def) || groupComp.RenderView.IsInFlightStructure(building));
    }

    internal static bool PrintsInHeldLayer(ULS_ControllerGroupMapComponent groupComp, Building building)
    {
        return building is Building_LiftController ||
               !groupComp.RenderView.IsInFlightStructure(building) && !ULS_DrawSuppression.PillarRider(building);
    }

    internal static bool PassesThingsLayerFilter(Thing thing, Map map, bool requireAddToMapMesh)
    {
        ThingDef def = thing.def;
        IntVec3 position = thing.Position;
        return (def.seeThroughFog || !map.fogGrid.IsFogged(position)) &&
               def.drawerType != DrawerType.None &&
               (def.drawerType != DrawerType.RealtimeOnly || !requireAddToMapMesh) &&
               (!(def.hideAtSnowOrSandDepth < 1f) ||
                !(Math.Max(map.snowGrid.GetDepth(position), position.GetSandDepth(map)) > def.hideAtSnowOrSandDepth)) &&
               (def.plant == null || def.plant.showInFrozenWater || position.GetTerrain(map) != TerrainDefOf.ThinIce);
    }

    internal static bool CellsHaveUnheldPrint(Map map, CellRect cells)
    {
        foreach (IntVec3 cell in cells)
        {
            if (!cell.InBounds(map))
            {
                continue;
            }

            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int i = 0; i < things.Count; i++)
            {
                if (PassesThingsLayerFilter(things[i], map, requireAddToMapMesh: true) && !IsHeld(things[i]))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
