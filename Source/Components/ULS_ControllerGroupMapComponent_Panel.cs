namespace Universal_Lift_Structure;

public partial class ULS_ControllerGroupMapComponent
{
    private static readonly int[] PanelSidePriority = { 2, 3, 1, 0 };

    private readonly Dictionary<int, (IntVec3 cell, int side)> panelPlacementByGroupId = new();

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

    private void NotifyPanelCellChanged(IntVec3 cell, int oldGroupId, int newGroupId)
    {
        if (rebuildInProgress || Current.ProgramState != ProgramState.Playing)
        {
            panelPlacementByGroupId.Clear();
            groupUsableById.Clear();
            return;
        }

        using var _ = new PooledHashSet<int>(out var touched);
        if (oldGroupId >= 1)
        {
            touched.Add(oldGroupId);
        }

        if (newGroupId >= 1)
        {
            touched.Add(newGroupId);
        }

        for (int i = 0; i < 4; i++)
        {
            if (groupIdByControllerCell.TryGetValue(cell + GenAdj.CardinalDirections[i], out int neighborGroupId))
            {
                touched.Add(neighborGroupId);
            }
        }

        RefreshGroupUsable(oldGroupId);
        RefreshGroupUsable(newGroupId);

        foreach (int groupId in touched)
        {
            bool had = panelPlacementByGroupId.Remove(groupId, out (IntVec3 cell, int side) before);
            if (!controllerCellsByGroupId.ContainsKey(groupId))
            {
                DirtyPanelCell(had ? before.cell : IntVec3.Invalid);
                continue;
            }

            (IntVec3 cell, int side) after = ComputePanelPlacement(groupId);
            panelPlacementByGroupId[groupId] = after;
            if (had && before == after)
            {
                continue;
            }

            if (had)
            {
                DirtyPanelCell(before.cell);
            }

            DirtyPanelCell(after.cell);
        }
    }

    private void DirtyPanelCell(IntVec3 cell)
    {
        if (cell.IsValid && cell.InBounds(map))
        {
            map.mapDrawer.MapMeshDirty(cell, MapMeshFlagDefOf.Things);
        }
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
        return EvaluateGroupLevel(groupId).ok;
    }

    internal void NotifyGroupLookChanged(int groupId)
    {
        InvalidateGroupVerdicts(groupId);
        groupUsableById.Remove(groupId);
        DirtyGroupCells(groupId);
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
            DirtyGroupCells(groupId);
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
        verdictsByGroupId[groupId] = (EvaluateCommand(groupId, ULS_LiftActionRequest.Raise),
            EvaluateCommand(groupId, ULS_LiftActionRequest.Lower));
    }

    internal void InvalidateGroupVerdicts(int groupId)
    {
        verdictsByGroupId.Remove(groupId);
    }

    private void DirtyGroupCells(int groupId)
    {
        if (rebuildInProgress || Current.ProgramState != ProgramState.Playing ||
            !controllerCellsByGroupId.TryGetValue(groupId, out List<IntVec3> cells))
        {
            return;
        }

        foreach (IntVec3 cell in cells)
        {
            map.mapDrawer.MapMeshDirty(cell, MapMeshFlagDefOf.Things);
        }
    }
}
