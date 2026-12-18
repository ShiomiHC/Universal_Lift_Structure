namespace Universal_Lift_Structure;

public partial class ULS_ControllerGroupMapComponent
{
    private static readonly int[] PanelSidePriority = { 2, 3, 1, 0 };

    private readonly Dictionary<int, (IntVec3 cell, int side)> panelPlacementByGroupId = new();

    internal bool HasPrintedPanelAt(int groupId, IntVec3 cell) =>
        panelPlacementByGroupId.TryGetValue(groupId, out (IntVec3 cell, int side) placement) && placement.cell == cell;

    internal bool TryGetPanelPlacement(int groupId, out IntVec3 cell, out int side)
    {
        if (!panelPlacementByGroupId.TryGetValue(groupId, out (IntVec3 cell, int side) placement))
        {
            placement = ComputePanelPlacement(groupId);
            panelPlacementByGroupId[groupId] = placement;
        }

        cell = placement.cell;
        side = placement.side;
        return cell.IsValid;
    }

    private (IntVec3 cell, int side) ComputePanelPlacement(int groupId)
    {
        using var pooled = new PooledList<IntVec3>(out var cells);
        CopyGroupControllerCells(groupId, cells);
        if (cells.Count == 0)
        {
            return (IntVec3.Invalid, 0);
        }

        foreach (int side in PanelSidePriority)
        {
            IntVec3 best = IntVec3.Invalid;
            foreach (IntVec3 cell in cells)
            {
                if (ULS_ControllerFrame.TryGetControllerGroupAt(map, this, cell,
                        cell + GenAdj.CardinalDirections[side], out _))
                {
                    continue;
                }

                if (!best.IsValid || PanelCellPrecedes(side, cell, best))
                {
                    best = cell;
                }
            }

            if (best.IsValid)
            {
                return (best, side);
            }
        }

        return (IntVec3.Invalid, 0);
    }

    internal void NotifyControllerConnectivityChanged(IntVec3 cell)
    {
        if (rebuildInProgress || Current.ProgramState != ProgramState.Playing)
        {
            panelPlacementByGroupId.Clear();
            return;
        }

        using var _g = new PooledHashSet<int>(out var groups);
        using var _p = new PooledHashSet<IntVec3>(out var panelCells);
        if (groupIdByControllerCell.TryGetValue(cell, out int own))
        {
            groups.Add(own);
        }

        for (int i = 0; i < 4; i++)
        {
            if (groupIdByControllerCell.TryGetValue(cell + GenAdj.CardinalDirections[i], out int neighbor))
            {
                groups.Add(neighbor);
            }
        }

        foreach (int groupId in groups)
        {
            bool known = panelPlacementByGroupId.TryGetValue(groupId, out (IntVec3 cell, int side) before);
            (IntVec3 cell, int side) after = ComputePanelPlacement(groupId);
            panelPlacementByGroupId[groupId] = after;
            if (known && before != after && before.cell.IsValid)
            {
                panelCells.Add(before.cell);
            }

            if ((!known || before != after) && after.cell.IsValid)
            {
                panelCells.Add(after.cell);
            }
        }

        for (int i = -1; i < 8; i++)
        {
            IntVec3 near = i < 0 ? cell : cell + GenAdj.AdjacentCells[i];
            if (groupIdByControllerCell.ContainsKey(near))
            {
                Dirty.Look(near, ULS_LookEvent.Membership);
                ULS_LiftPresenter.NotifyControllerLinksChanged(map, near);
            }
        }

        foreach (IntVec3 panelCell in panelCells)
        {
            Dirty.Look(panelCell, ULS_LookEvent.Panel);
        }
    }

    private static bool PanelCellPrecedes(int side, IntVec3 a, IntVec3 b)
    {
        return side switch
        {
            2 => a.z != b.z ? a.z < b.z : a.x < b.x,
            3 => a.x != b.x ? a.x < b.x : a.z < b.z,
            1 => a.x != b.x ? a.x > b.x : a.z < b.z,
            _ => a.z != b.z ? a.z > b.z : a.x < b.x
        };
    }

    private readonly Dictionary<int, bool> groupUsableById = new();

    internal bool IsGroupUsable(int groupId)
    {
        if (!groupUsableById.TryGetValue(groupId, out bool usable))
        {
            usable = ComputeGroupUsable(groupId);
            groupUsableById[groupId] = usable;
        }

        return usable;
    }

    private bool ComputeGroupUsable(int groupId)
    {
        return Commands.EvaluateGroupLevel(groupId).ok;
    }

    internal void NotifyGroupLookChanged(int groupId, ULS_LookEvent change = ULS_LookEvent.Mode)
    {
        InvalidateGroupVerdicts(groupId);
        if (change != ULS_LookEvent.Color)
        {
            groupUsableById.Remove(groupId);
        }
        if (groupIdBatchDepth > 0)
        {
            if (!batchGroupBefore.ContainsKey(groupId))
            {
                batchLookUnsnapshotted.Add(groupId);
            }

            return;
        }

        DirtyGroupCells(groupId, change);
    }

    internal void RefreshGroupUsable(int groupId)
    {
        InvalidateGroupVerdicts(groupId);
        if (groupId < 1 || !groupUsableById.Remove(groupId, out bool before) ||
            !controllerCellsByGroupId.ContainsKey(groupId) ||
            rebuildInProgress || Current.ProgramState != ProgramState.Playing)
        {
            return;
        }

        bool after = ComputeGroupUsable(groupId);
        groupUsableById[groupId] = after;
        if (after != before)
        {
            DirtyGroupCells(groupId, ULS_LookEvent.Availability);
        }
    }

    private readonly Dictionary<int, (ULS_GroupLiftVerdict raise, ULS_GroupLiftVerdict lower)> verdictsByGroupId = new();

    internal bool TryGetGroupVerdicts(int groupId, out ULS_GroupLiftVerdict raise, out ULS_GroupLiftVerdict lower)
    {
        bool found = verdictsByGroupId.TryGetValue(groupId,
            out (ULS_GroupLiftVerdict raise, ULS_GroupLiftVerdict lower) verdicts);
        raise = verdicts.raise;
        lower = verdicts.lower;
        return found;
    }

    internal void RefreshGroupVerdicts(int groupId)
    {
        verdictsByGroupId[groupId] = (Commands.EvaluateCommand(groupId, ULS_LiftActionRequest.Raise),
            Commands.EvaluateCommand(groupId, ULS_LiftActionRequest.Lower));
    }

    internal ULS_GroupLiftVerdict GetGroupLowerVerdict(int groupId)
    {
        return TryGetGroupVerdicts(groupId, out _, out ULS_GroupLiftVerdict lower)
            ? lower
            : Commands.EvaluateCommand(groupId, ULS_LiftActionRequest.Lower);
    }

    internal void InvalidateGroupVerdicts(int groupId)
    {
        verdictsByGroupId.Remove(groupId);
        AutoComp?.DoorVerdicts.MarkDoorVerdictDirty(groupId);
    }

    private void DirtyGroupCells(int groupId, ULS_LookEvent change = ULS_LookEvent.Membership)
    {
        if (rebuildInProgress || Current.ProgramState != ProgramState.Playing ||
            !controllerCellsByGroupId.TryGetValue(groupId, out List<IntVec3> cells))
        {
            return;
        }

        foreach (IntVec3 cell in cells)
        {
            Dirty.Look(cell, change);
        }
    }
}
