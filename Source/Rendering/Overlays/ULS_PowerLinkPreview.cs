namespace Universal_Lift_Structure;

internal static class ULS_PowerLinkPreview
{
    [ULS_ScratchBuffer]
    private static readonly List<Thing> TmpTargets = new();

    [ULS_ScratchBuffer]
    private static readonly List<IntVec3> TmpRadiusCells = new();

    internal static void CollectForController(Map map, CellRect footprint, Thing ignore, List<Thing> into)
    {
        ULS_PowerSupplyMapComponent power = map.GetComponent<ULS_PowerSupplyMapComponent>();
        power.FlushIfDirty();
        foreach (Comp_ULS_LiftDrive supply in power.Supplies)
        {
            if (supply.parent.Spawned && Reaches(supply, footprint))
            {
                into.Add(supply.parent);
            }
        }

        if (into.Count > 0)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        foreach (IntVec3 ownCell in footprint)
        {
            foreach (IntVec3 offset in GenAdj.CardinalDirections)
            {
                IntVec3 cell = ownCell + offset;
                if (!footprint.Contains(cell) && cell.InBounds(map) &&
                    groupComp.PassageControllerAt(cell) is { Spawned: true, powerBlock.supplies.Count: > 0 } neighbor &&
                    neighbor != ignore && !into.Contains(neighbor))
                {
                    into.Add(neighbor);
                }
            }
        }
    }

    internal static void CollectForDrive(Map map, CellRect footprint, float radius, Thing ignore, List<Thing> into)
    {
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        TmpRadiusCells.Clear();
        ULS_PowerRange.CollectRadiusCells(footprint, radius, map, TmpRadiusCells);
        foreach (IntVec3 cell in TmpRadiusCells)
        {
            if (groupComp.PassageControllerAt(cell) is { Spawned: true } controller && !into.Contains(controller))
            {
                into.Add(controller);
            }
        }

        TmpRadiusCells.Clear();
        foreach (Comp_ULS_LiftDrive supply in map.GetComponent<ULS_PowerSupplyMapComponent>().Supplies)
        {
            Thing drive = supply.parent;
            if (drive.Spawned && drive != ignore && !into.Contains(drive) &&
                (Reaches(supply, footprint) || Reaches(footprint, radius, drive.OccupiedRect())))
            {
                into.Add(drive);
            }
        }
    }

    private static bool Reaches(Comp_ULS_LiftDrive supply, CellRect target)
    {
        return Reaches(supply.parent.OccupiedRect(), supply.Props.radius, target);
    }

    private static bool Reaches(CellRect footprint, float radius, CellRect target)
    {
        foreach (IntVec3 cell in target)
        {
            if (ULS_PowerRange.InRadius(footprint, radius, cell))
            {
                return true;
            }
        }

        return false;
    }

    internal static void DrawForController(Map map, ThingDef def, IntVec3 center, Rot4 rot, Thing ignore)
    {
        TmpTargets.Clear();
        CollectForController(map, GenAdj.OccupiedRect(center, rot, def.size), ignore, TmpTargets);
        DrawLines(def, center, rot);
    }

    internal static void DrawForDrive(Map map, ThingDef def, float radius, IntVec3 center, Rot4 rot, Thing ignore)
    {
        TmpTargets.Clear();
        CollectForDrive(map, GenAdj.OccupiedRect(center, rot, def.size), radius, ignore, TmpTargets);
        DrawLines(def, center, rot);
    }

    private static void DrawLines(ThingDef def, IntVec3 center, Rot4 rot)
    {
        Vector3 from = GenThing.TrueCenter(center, rot, def.size, def.Altitude);
        foreach (Thing target in TmpTargets)
        {
            GenDraw.DrawLineBetween(ULS_MapDrawing.Point(from), ULS_MapDrawing.Point(target.TrueCenter()));
        }

        TmpTargets.Clear();
    }
}
