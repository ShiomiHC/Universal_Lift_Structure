namespace Universal_Lift_Structure;

public static class ULS_Utility
{
    public static bool TryGetControllerAt(Map map, IntVec3 cell, out Building_LiftController controller)
    {
        controller = null;
        if (map == null)
        {
            return false;
        }

        List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
        for (int i = 0; i < things.Count; i++)
        {
            if (things[i] is Building_LiftController found)
            {
                controller = found;
                return true;
            }
        }

        return false;
    }

    public static bool ShowsLiftToggleOn(Thing thing) =>
        thing is { Spawned: true } && ULS_LoweredContents.WouldCollectDef(thing.def) &&
        UniversalLiftStructureMod.Settings.ShowsLiftButton(ULS_LoweredContents.ClassifyLoweringCategory(thing.def));

    public static bool TryGetAnyControllerUnderThing(Thing thing, out Building_LiftController controller,
        out IntVec3 controllerCell)
    {
        controller = null;
        controllerCell = IntVec3.Invalid;

        Map map = thing?.Map;
        if (map == null)
        {
            return false;
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        CellRect rect = thing.OccupiedRect();
        foreach (IntVec3 cell in rect)
        {
            if (groupComp != null && !groupComp.HasControllerAt(cell))
            {
                continue;
            }

            if (TryGetControllerAt(map, cell, out controller))
            {
                controllerCell = cell;
                return true;
            }
        }

        return false;
    }

    internal static void DestroyForced(Thing thing, DestroyMode mode)
    {
        if (thing.def.destroyable)
        {
            thing.Destroy(mode);
            return;
        }

        bool previous = Thing.allowDestroyNonDestroyable;
        Thing.allowDestroyNonDestroyable = true;
        try
        {
            thing.Destroy(mode);
        }
        finally
        {
            Thing.allowDestroyNonDestroyable = previous;
        }
    }

    public static bool TryGetStructureHolderAt(Map map, IntVec3 rootCell,
        out Building_LiftController controller)
    {
        controller = null;
        if (map == null || !rootCell.IsValid)
        {
            return false;
        }

        if (TryGetControllerAt(map, rootCell, out Building_LiftController atRoot) && atRoot.HasLoweredEdifice)
        {
            controller = atRoot;
            return true;
        }

        return false;
    }

    public static bool IsMultiCellBuildingCrossGroup(Map map, Building building)
    {
        if (!TryGetControllerAt(map, building.Position, out Building_LiftController rootController))
        {
            return false;
        }

        int rootGroupId = rootController.GetControllerGroupId();
        foreach (IntVec3 cell in GenAdj.OccupiedRect(building.Position, building.Rotation, building.def.size))
        {
            if (!cell.InBounds(map) || !TryGetControllerAt(map, cell, out Building_LiftController controller))
            {
                continue;
            }

            int groupId = controller.GetControllerGroupId();
            if (groupId >= 1 && groupId != rootGroupId)
            {
                return true;
            }
        }

        return false;
    }
}
