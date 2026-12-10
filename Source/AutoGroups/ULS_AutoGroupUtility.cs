namespace Universal_Lift_Structure;

public enum ULS_GroupComposition
{
    Empty,
    Manual,
    Auto
}

public static class ULS_AutoGroupUtility
{
    public static int FindMergeGroupId(Map map, IntVec3 cell, bool auto, bool water, Building_LiftController incoming,
        List<Building_LiftController> leaving = null)
    {
        bool carries = leaving == null && (incoming is { HasAnyLowered: true } || incoming is { HasLegacyLowered: true });
        bool pinned = carries || (water && Comp_ULS_ControllerDeck.LowerWouldStrand(map, cell, incoming));
        ULS_RestPosition? carriedRest = pinned ? incoming?.RestPosition ?? ULS_RestPosition.Raised : null;
        int minNeighborGroupId = int.MaxValue;
        foreach (IntVec3 dir in GenAdj.CardinalDirections)
        {
            IntVec3 neighborCell = cell + dir;
            if (neighborCell.InBounds(map) &&
                ULS_Utility.TryGetControllerAt(map, neighborCell, out Building_LiftController neighborController) &&
                (leaving == null || !leaving.Contains(neighborController)))
            {
                int neighborGroupId = neighborController.ControllerGroupId;
                if (neighborGroupId >= 1 && neighborGroupId < minNeighborGroupId &&
                    ULS_GroupMembershipRules.CanJoinOnSpawn(map, auto, water, carriedRest, neighborGroupId))
                {
                    minNeighborGroupId = neighborGroupId;
                }
            }
        }

        return minNeighborGroupId != int.MaxValue ? minNeighborGroupId : 0;
    }

    public static bool IsAutoController(Building_LiftController controller)
    {
        return controller != null && IsAutoControllerDef(controller.def);
    }

    internal static bool IsSensorDriven(Building_LiftController controller)
    {
        return IsAutoController(controller) &&
               !(controller.Map?.GetComponent<ULS_AutoGroupMapComponent>() is { } autoComp &&
                 autoComp.TryGetGroupKind(controller.ControllerGroupId, out ULS_PassageGroupKind kind) &&
                 kind == ULS_PassageGroupKind.Manual);
    }

    public static bool IsAutoControllerDef(ThingDef def)
    {
        return def.HasComp<ULS_AutoGroupMarker>();
    }

    public static CellRect ScanSquare(Map map, IntVec3 center, int maxRadius)
    {
        return CellRect.CenteredOn(center, Math.Max(maxRadius, 0)).ClipInsideMap(map);
    }

    public static bool CanAssignControllersToGroup(Map map, IReadOnlyList<Building_LiftController> selectedControllers,
        int targetGroupId, out string rejectKey)
    {
        rejectKey = null;
        if (targetGroupId > ULS_ControllerGroupMapComponent.MaxGroupId)
        {
            throw new ArgumentOutOfRangeException(nameof(targetGroupId), targetGroupId,
                ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_GroupAssign_IdAboveMax", ULS_ControllerGroupMapComponent.MaxGroupId));
        }

        if (map == null || selectedControllers == null || selectedControllers.Count == 0 || targetGroupId < 1)
        {
            return true;
        }

        if (!ULS_GroupMembershipRules.CanJoin(map, selectedControllers, targetGroupId, out rejectKey))
        {
            return false;
        }

        if (SplitsLoweredFootprint(map, selectedControllers, targetGroupId))
        {
            rejectKey = "ULS_Message_GroupAssign_SplitsLowered";
            return false;
        }

        if (!SelectionReachesGroup(map, selectedControllers, targetGroupId))
        {
            rejectKey = "ULS_Message_GroupAssign_TooFar";
            return false;
        }

        return true;
    }

    public static bool CanMergeGroups(Map map, int targetGroupId, int sourceGroupId, out string rejectKey)
    {
        rejectKey = null;
        if (map == null || targetGroupId < 1 || sourceGroupId < 1 || targetGroupId == sourceGroupId)
        {
            return true;
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (!groupComp.TryGetGroupControllerCells(sourceGroupId, out ULS_ReadOnlyListView<IntVec3> sourceCells) ||
            sourceCells.Count == 0)
        {
            return true;
        }

        using var _ = new PooledList<Building_LiftController>(out var sourceMembers);
        foreach (IntVec3 cell in sourceCells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController member))
            {
                sourceMembers.Add(member);
            }
        }

        if (!ULS_GroupMembershipRules.CanJoin(map, sourceMembers, targetGroupId, out rejectKey))
        {
            return false;
        }

        if (!GroupsWithinReach(map, targetGroupId, sourceGroupId))
        {
            rejectKey = "ULS_Message_GroupAssign_TooFar";
            return false;
        }

        return true;
    }

    private static bool SplitsLoweredFootprint(Map map, IReadOnlyList<Building_LiftController> selectedControllers,
        int targetGroupId)
    {
        using var _1 = new PooledHashSet<Building_LiftController>(out var movers);
        foreach (Building_LiftController c in selectedControllers)
        {
            if (c != null && c.Map == map && c.ControllerGroupId != targetGroupId)
            {
                movers.Add(c);
            }
        }

        if (movers.Count == 0)
        {
            return false;
        }

        List<ULS_LoweredRecord> records = new List<ULS_LoweredRecord>();
        foreach (Building_LiftController mover in movers)
        {
            records.Clear();
            ULS_ControllerContainers.MultiCellRecordsCovering(map, mover.Position, records);
            foreach (ULS_LoweredRecord record in records)
            {
                foreach (IntVec3 cell in ULS_LoweredPlacement.Footprint(record))
                {
                    if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController other) &&
                        !movers.Contains(other))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    internal const int GroupReachCells = 6;

    private static bool WithinReach(IntVec3 a, IntVec3 b)
    {
        return Math.Abs(a.x - b.x) <= GroupReachCells && Math.Abs(a.z - b.z) <= GroupReachCells;
    }

    private static bool SelectionReachesGroup(Map map, IReadOnlyList<Building_LiftController> selectedControllers,
        int targetGroupId)
    {
        using var _1 = new PooledList<IntVec3>(out var reached);
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        groupComp.CopyGroupControllerCells(targetGroupId, reached);

        using var _2 = new PooledList<IntVec3>(out var pending);
        foreach (Building_LiftController controller in selectedControllers)
        {
            if (controller != null && controller.Map == map && controller.ControllerGroupId != targetGroupId)
            {
                pending.Add(controller.Position);
            }
        }

        if (reached.Count == 0 && pending.Count > 0)
        {
            reached.Add(pending[pending.Count - 1]);
            pending.RemoveAt(pending.Count - 1);
        }

        bool progressed = true;
        while (pending.Count > 0 && progressed)
        {
            progressed = false;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                IntVec3 cell = pending[i];
                if (reached.Any(r => WithinReach(r, cell)))
                {
                    reached.Add(cell);
                    pending.RemoveAt(i);
                    progressed = true;
                }
            }
        }

        return pending.Count == 0;
    }

    private static bool GroupsWithinReach(Map map, int targetGroupId, int sourceGroupId)
    {
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        using var _1 = new PooledList<IntVec3>(out var targetCells);
        using var _2 = new PooledList<IntVec3>(out var sourceCells);
        groupComp.CopyGroupControllerCells(targetGroupId, targetCells);
        groupComp.CopyGroupControllerCells(sourceGroupId, sourceCells);
        if (targetCells.Count == 0 || sourceCells.Count == 0)
        {
            return true;
        }

        foreach (IntVec3 source in sourceCells)
        {
            foreach (IntVec3 target in targetCells)
            {
                if (WithinReach(source, target))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public const int ExecutorRetryIntervalTicks = 45;

    public static int ReadAutoGroupIntervalTicks()
    {
        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        int interval = settings != null
            ? settings.detectCheckIntervalTicks
            : UniversalLiftStructureSettings.AutoGroupCheckIntervalTicksDefault;
        return Math.Clamp(interval,
            UniversalLiftStructureSettings.AutoGroupCheckIntervalTicksMin,
            UniversalLiftStructureSettings.AutoGroupCheckIntervalTicksMax);
    }
}
