namespace Universal_Lift_Structure;

internal enum ULS_TrayScope
{
    Current,
    All
}

internal static class ULS_ControllerContainers
{
    internal static void RecordsAnchoredAt(Map map, IntVec3 cell, ULS_TrayScope scope, List<ULS_LoweredRecord> outRecords)
    {
        if (ULS_ControllerContainerMapComponent.For(map) is not { } component)
        {
            return;
        }

        AppendAnchored(component, component.CoveringAt(cell), cell, outRecords);
        if (scope == ULS_TrayScope.All)
        {
            AppendAnchored(component, component.StowedAt(cell), cell, outRecords);
        }
    }

    internal static bool AnyRecordAnchoredAt(Map map, IntVec3 cell, ULS_TrayScope scope)
    {
        if (ULS_ControllerContainerMapComponent.For(map) is not { } component)
        {
            return false;
        }

        return AnyAnchored(component, component.CoveringAt(cell), cell) ||
               (scope == ULS_TrayScope.All && AnyAnchored(component, component.StowedAt(cell), cell));
    }

    internal static void RecordsCovering(Map map, IntVec3 cell, ULS_TrayScope scope, List<ULS_LoweredRecord> outRecords)
    {
        if (ULS_ControllerContainerMapComponent.For(map) is not { } component)
        {
            return;
        }

        if (component.CoveringAt(cell) is { } current)
        {
            outRecords.AddRange(current);
        }

        if (scope == ULS_TrayScope.All && component.StowedAt(cell) is { } stowed)
        {
            outRecords.AddRange(stowed);
        }
    }

    internal static bool AnyRecordCovering(Map map, IntVec3 cell, ULS_TrayScope scope) =>
        ULS_ControllerContainerMapComponent.For(map) is { } component &&
        (component.CoveringAt(cell) is { Count: > 0 } ||
         (scope == ULS_TrayScope.All && component.StowedAt(cell) is { Count: > 0 }));

    internal static void MultiCellRecordsCovering(Map map, IntVec3 cell, ULS_TrayScope scope, List<ULS_LoweredRecord> outRecords)
    {
        if (ULS_ControllerContainerMapComponent.For(map) is not { } component)
        {
            return;
        }

        AppendMultiCell(component.CoveringAt(cell), outRecords);
        if (scope == ULS_TrayScope.All)
        {
            AppendMultiCell(component.StowedAt(cell), outRecords);
        }
    }

    private static void AppendAnchored(ULS_ControllerContainerMapComponent component, List<ULS_LoweredRecord> list,
        IntVec3 cell, List<ULS_LoweredRecord> outRecords)
    {
        if (list == null)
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

    private static bool AnyAnchored(ULS_ControllerContainerMapComponent component, List<ULS_LoweredRecord> list, IntVec3 cell)
    {
        if (list == null)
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

    private static void AppendMultiCell(List<ULS_LoweredRecord> list, List<ULS_LoweredRecord> outRecords)
    {
        if (list == null)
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
