namespace Universal_Lift_Structure;

internal static class ULS_LinkedRangeOverlay
{
    [ULS_ScratchBuffer]
    private static readonly HashSet<Building_LiftController> TmpDrawn = new();
    [ULS_ScratchBuffer]
    private static readonly HashSet<Building_LiftController> TmpBuilt = new();
    [ULS_ScratchBuffer]
    private static readonly HashSet<IntVec3> TmpObjectCellSet = new();
    [ULS_ScratchBuffer]
    private static readonly ULS_LinkedRange TmpRange = new();
    [ULS_ScratchBuffer]
    private static readonly ULS_LinkedRangeCache.Entry TmpEntry = new();

    internal static void Draw(Map map, bool allControllers, bool selected, bool hovered)
    {
        if (!allControllers && !selected && !hovered)
        {
            return;
        }

        TmpDrawn.Clear();
        if (selected)
        {
            List<object> selectedObjects = Find.Selector.SelectedObjects;
            for (int i = 0; i < selectedObjects.Count; i++)
            {
                if (selectedObjects[i] is Building_LiftController controller)
                {
                    DrawFresh(map, controller);
                }
            }
        }

        if (hovered)
        {
            IntVec3 cell = UI.MouseCell();
            if (cell.InBounds(map) && ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
            {
                DrawFresh(map, controller);
            }
        }

        if (allControllers)
        {
            DrawCached(map.GetComponent<ULS_ControllerGroupMapComponent>());
        }

        TmpDrawn.Clear();
    }

    private static void DrawFresh(Map map, Building_LiftController controller)
    {
        if (controller.Map != map || !controller.Spawned || TmpDrawn.Contains(controller))
        {
            return;
        }

        if (BuildEntry(controller, TmpEntry, TmpDrawn) &&
            Find.CameraDriver.CurrentViewRect.ExpandedBy(1).Overlaps(TmpEntry.bounds))
        {
            DrawEntry(TmpEntry);
        }

        ClearEntry(TmpEntry);
    }

    private static void DrawCached(ULS_ControllerGroupMapComponent groupComp)
    {
        ULS_LinkedRangeCache cache = groupComp.linkedRangeCache;
        if (cache.revision != groupComp.linkedRangeRevision)
        {
            cache.revision = groupComp.linkedRangeRevision;
            cache.gate.Expire();
        }

        if (cache.gate.Due(fast: false))
        {
            Rebuild(groupComp, cache);
        }

        if (cache.count == 0)
        {
            return;
        }

        CellRect view = Find.CameraDriver.CurrentViewRect.ExpandedBy(1);
        for (int i = 0; i < cache.count; i++)
        {
            ULS_LinkedRangeCache.Entry entry = cache.entries[i];
            if (view.Overlaps(entry.bounds) && !AnyDrawn(entry.controllers))
            {
                DrawEntry(entry);
            }
        }
    }

    private static void Rebuild(ULS_ControllerGroupMapComponent groupComp, ULS_LinkedRangeCache cache)
    {
        cache.count = 0;
        TmpBuilt.Clear();
        foreach (Building_LiftController controller in groupComp.GetAllControllers())
        {
            if (!controller.Spawned || TmpBuilt.Contains(controller))
            {
                continue;
            }

            if (cache.count == cache.entries.Count)
            {
                cache.entries.Add(new ULS_LinkedRangeCache.Entry());
            }

            if (BuildEntry(controller, cache.entries[cache.count], TmpBuilt))
            {
                cache.count++;
            }
        }

        for (int i = cache.count; i < cache.entries.Count; i++)
        {
            ClearEntry(cache.entries[i]);
        }

        TmpBuilt.Clear();
    }

    private static bool AnyDrawn(List<Building_LiftController> controllers)
    {
        for (int i = 0; i < controllers.Count; i++)
        {
            if (TmpDrawn.Contains(controllers[i]))
            {
                return true;
            }
        }

        return false;
    }

    private static bool BuildEntry(Building_LiftController origin, ULS_LinkedRangeCache.Entry entry,
        HashSet<Building_LiftController> visited)
    {
        ClearEntry(entry);
        ULS_LinkedRange range = TmpRange;
        ULS_LinkedRange.ComputeInto(origin, range, loweredOnly: true);
        for (int i = 0; i < range.controllers.Count; i++)
        {
            visited.Add(range.controllers[i]);
        }

        if (range.Count <= 1)
        {
            range.Clear();
            return false;
        }

        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
        for (int i = 0; i < range.controllers.Count; i++)
        {
            Building_LiftController controller = range.controllers[i];
            IntVec3 cell = controller.Position;
            entry.controllers.Add(controller);
            entry.controllerCells.Add(cell);
            minX = Math.Min(minX, cell.x);
            minZ = Math.Min(minZ, cell.z);
            maxX = Math.Max(maxX, cell.x);
            maxZ = Math.Max(maxZ, cell.z);
        }

        TmpObjectCellSet.Clear();
        for (int i = 0; i < range.records.Count; i++)
        {
            AddCells(entry.objectCells, ULS_LoweredPlacement.Footprint(range.records[i]), ref minX, ref minZ, ref maxX, ref maxZ);
        }

        for (int i = 0; i < range.onMapObjects.Count; i++)
        {
            AddCells(entry.objectCells, range.onMapObjects[i].OccupiedRect(), ref minX, ref minZ, ref maxX,
                ref maxZ);
        }

        TmpObjectCellSet.Clear();
        entry.bounds = CellRect.FromLimits(minX, minZ, maxX, maxZ);
        range.Clear();
        return true;
    }

    private static void ClearEntry(ULS_LinkedRangeCache.Entry entry)
    {
        entry.controllers.Clear();
        entry.controllerCells.Clear();
        entry.objectCells.Clear();
        entry.bounds = CellRect.Empty;
    }

    private static void DrawEntry(ULS_LinkedRangeCache.Entry entry)
    {
        Color controllerColor = ULS_Palette.LinkedRangeControllers;
        controllerColor.a = ULS_OverlayDraw.SelectedOutlineAlpha;
        ULS_OverlayDraw.DrawOutline(entry.controllerCells, controllerColor, ULS_OverlayDraw.AltProblemCell,
            shader: ShaderDatabase.MetaOverlay);
        if (entry.objectCells.Count > 0)
        {
            Color objectColor = ULS_Palette.LinkedRangeObjects;
            objectColor.a = ULS_OverlayDraw.SelectedOutlineAlpha;
            ULS_OverlayDraw.DrawOutline(entry.objectCells, objectColor, ULS_OverlayDraw.AltOverhangBand,
                shader: ShaderDatabase.MetaOverlay);
        }
    }

    private static void AddCells(List<IntVec3> into, CellRect rect, ref int minX, ref int minZ, ref int maxX,
        ref int maxZ)
    {
        foreach (IntVec3 cell in rect)
        {
            if (TmpObjectCellSet.Add(cell))
            {
                into.Add(cell);
            }
        }

        minX = Math.Min(minX, rect.minX);
        minZ = Math.Min(minZ, rect.minZ);
        maxX = Math.Max(maxX, rect.maxX);
        maxZ = Math.Max(maxZ, rect.maxZ);
    }
}
