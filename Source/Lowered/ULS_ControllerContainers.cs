namespace Universal_Lift_Structure;

internal static class ULS_ControllerContainers
{
    internal static void RecordsAnchoredAt(Map map, IntVec3 cell, List<ULS_LoweredRecord> outRecords)
    {
        if (ULS_ControllerContainerMapComponent.For(map) is not { } component || component.CoveringAt(cell) is not { } list)
        {
            return;
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (component.TryGetPlacement(list[i], out IntVec3 anchor, out _) && anchor == cell)
            {
                outRecords.Add(list[i]);
            }
        }
    }

    internal static bool AnyRecordAnchoredAt(Map map, IntVec3 cell)
    {
        if (ULS_ControllerContainerMapComponent.For(map) is not { } component || component.CoveringAt(cell) is not { } list)
        {
            return false;
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (component.TryGetPlacement(list[i], out IntVec3 anchor, out _) && anchor == cell)
            {
                return true;
            }
        }

        return false;
    }

    internal static void RecordsCovering(Map map, IntVec3 cell, List<ULS_LoweredRecord> outRecords)
    {
        if (ULS_ControllerContainerMapComponent.For(map)?.CoveringAt(cell) is { } list)
        {
            outRecords.AddRange(list);
        }
    }

    internal static bool AnyRecordCovering(Map map, IntVec3 cell) =>
        ULS_ControllerContainerMapComponent.For(map)?.CoveringAt(cell) is { Count: > 0 };

    internal static void MultiCellRecordsCovering(Map map, IntVec3 cell, List<ULS_LoweredRecord> outRecords)
    {
        if (ULS_ControllerContainerMapComponent.For(map)?.CoveringAt(cell) is not { } list)
        {
            return;
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].thing is { } lowered && ULS_LoweredContents.IsMultiCell(lowered.def))
            {
                outRecords.Add(list[i]);
            }
        }
    }

    internal static ULS_LoweredRecord EdificeRecordAnchoredAt(Map map, IntVec3 cell)
    {
        if (ULS_ControllerContainerMapComponent.For(map) is not { } component || component.CoveringAt(cell) is not { } list)
        {
            return null;
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].thing is { } lowered && ULS_LoweredContents.IsEdificeThing(lowered) &&
                component.TryGetPlacement(list[i], out IntVec3 anchor, out _) && anchor == cell)
            {
                return list[i];
            }
        }

        return null;
    }

    internal static ULS_LoweredRecord EdificeRecordCovering(Map map, IntVec3 cell)
    {
        if (ULS_ControllerContainerMapComponent.For(map)?.CoveringAt(cell) is not { } list)
        {
            return null;
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].thing is { } lowered && ULS_LoweredContents.IsEdificeThing(lowered))
            {
                return list[i];
            }
        }

        return null;
    }

    internal static Thing_ULS_ControllerContainer ContainerOf(ULS_LoweredRecord record) =>
        record.ParentHolder as Thing_ULS_ControllerContainer;

    internal static void RefreshCoverage(Map map, CellRect footprint)
    {
        foreach (IntVec3 cell in footprint)
        {
            if (cell.InBounds(map) && ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
            {
                controller.NotifyPassageCoverageChanged();
            }
        }
    }
}
