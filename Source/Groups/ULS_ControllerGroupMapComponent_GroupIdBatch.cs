namespace Universal_Lift_Structure;

public partial class ULS_ControllerGroupMapComponent
{
    private int groupIdBatchDepth;

    private readonly Dictionary<IntVec3, int> batchOldGroupByCell = new();

    private readonly Dictionary<int, GroupLookSnapshot> batchGroupBefore = new();

    private readonly Dictionary<int, GroupLookSnapshot> batchGroupAfter = new();

    private readonly HashSet<int> batchLookUnsnapshotted = new();

    private readonly struct GroupLookSnapshot
    {
        internal readonly bool existed;

        internal readonly bool usableKnown;
        internal readonly bool usable;
        internal readonly bool hasFilterView;
        internal readonly int colorSlot;
        internal readonly Color color;
        internal readonly bool lit;

        internal readonly bool panelKnown;
        internal readonly IntVec3 panelCell;
        internal readonly int panelSide;

        internal GroupLookSnapshot(bool existed, bool usableKnown, bool usable, bool hasFilterView, int colorSlot,
            Color color, bool lit, bool panelKnown, IntVec3 panelCell, int panelSide)
        {
            this.existed = existed;
            this.usableKnown = usableKnown;
            this.usable = usable;
            this.hasFilterView = hasFilterView;
            this.colorSlot = colorSlot;
            this.color = color;
            this.lit = lit;
            this.panelKnown = panelKnown;
            this.panelCell = panelCell;
            this.panelSide = panelSide;
        }

        internal bool LookEquals(in GroupLookSnapshot other)
        {
            if (usableKnown && other.usableKnown && usable != other.usable)
            {
                return false;
            }

            return hasFilterView == other.hasFilterView && colorSlot == other.colorSlot && color == other.color &&
                   lit == other.lit;
        }
    }

    internal readonly ref struct GroupIdBatchScope
    {
        private readonly ULS_ControllerGroupMapComponent owner;

        internal GroupIdBatchScope(ULS_ControllerGroupMapComponent owner)
        {
            this.owner = owner;
        }

        public void Dispose() => owner?.CloseGroupIdBatch();
    }

    internal GroupIdBatchScope OpenGroupIdBatch()
    {
        groupIdBatchDepth++;
        return new GroupIdBatchScope(this);
    }

    private void CloseGroupIdBatch()
    {
        if (--groupIdBatchDepth == 0)
        {
            FlushGroupIdBatch();
        }
    }

    private void RecordGroupIdChange(IntVec3 cell, int oldGroupId, int newGroupId)
    {
        if (rebuildInProgress || Current.ProgramState != ProgramState.Playing)
        {
            panelPlacementByGroupId.Clear();
            groupUsableById.Clear();
            return;
        }

        batchOldGroupByCell.TryAdd(cell, oldGroupId);
        CaptureGroupBefore(oldGroupId);
        CaptureGroupBefore(newGroupId);
        for (int i = 0; i < 4; i++)
        {
            if (groupIdByControllerCell.TryGetValue(cell + GenAdj.CardinalDirections[i], out int neighborGroupId))
            {
                CaptureGroupBefore(neighborGroupId);
            }
        }
    }

    private void CaptureGroupBefore(int groupId)
    {
        if (groupId < 1 || batchGroupBefore.ContainsKey(groupId))
        {
            return;
        }

        bool usableKnown = groupUsableById.TryGetValue(groupId, out bool usable);
        bool panelKnown = panelPlacementByGroupId.TryGetValue(groupId, out (IntVec3 cell, int side) panel);
        batchGroupBefore.Add(groupId,
            ReadGroupLook(groupId, controllerCellsByGroupId.ContainsKey(groupId), usableKnown, usable, panelKnown,
                panelKnown ? panel.cell : IntVec3.Invalid, panel.side));
    }

    private GroupLookSnapshot ReadGroupLook(int groupId, bool existed, bool usableKnown, bool usable, bool panelKnown,
        IntVec3 panelCell, int panelSide)
    {
        ULS_AutoGroupMapComponent autoComp = AutoComp;
        bool hasFilterView = false;
        ULS_GroupFilterView view = default;
        if (autoComp != null)
        {
            hasFilterView = autoComp.TryGetGroupFilterView(groupId, out view);
        }

        bool lit = LiftRuns.HasActiveLiftInGroup(groupId) || (autoComp != null && autoComp.IsGroupSensing(groupId));
        return new GroupLookSnapshot(existed, usableKnown, usable, hasFilterView, hasFilterView ? view.colorSlot : -1,
            hasFilterView ? view.color : default, lit, panelKnown, panelCell, panelSide);
    }

    private void FlushGroupIdBatch()
    {
        if (batchOldGroupByCell.Count == 0 && batchLookUnsnapshotted.Count == 0)
        {
            batchGroupBefore.Clear();
            return;
        }

        try
        {
            if (rebuildInProgress || Current.ProgramState != ProgramState.Playing)
            {
                panelPlacementByGroupId.Clear();
                groupUsableById.Clear();
                return;
            }

            using var _g = new PooledHashSet<int>(out var affected);
            foreach (int groupId in batchGroupBefore.Keys)
            {
                affected.Add(groupId);
            }

            foreach (IntVec3 cell in batchOldGroupByCell.Keys)
            {
                if (groupIdByControllerCell.TryGetValue(cell, out int current))
                {
                    affected.Add(current);
                }

                for (int i = 0; i < 4; i++)
                {
                    if (groupIdByControllerCell.TryGetValue(cell + GenAdj.CardinalDirections[i], out int neighborGroupId))
                    {
                        affected.Add(neighborGroupId);
                    }
                }
            }

            Dictionary<int, GroupLookSnapshot> after = batchGroupAfter;
            foreach (int groupId in affected)
            {
                InvalidateGroupVerdicts(groupId);
                if (!controllerCellsByGroupId.ContainsKey(groupId))
                {
                    panelPlacementByGroupId.Remove(groupId);
                    groupUsableById.Remove(groupId);
                    continue;
                }

                bool usable = ComputeGroupUsable(groupId);
                groupUsableById[groupId] = usable;
                (IntVec3 cell, int side) panel = ComputePanelPlacement(groupId);
                panelPlacementByGroupId[groupId] = panel;
                after.Add(groupId, ReadGroupLook(groupId, true, true, usable, true, panel.cell, panel.side));
            }

            using var _l = new PooledHashSet<IntVec3>(out var linkCells);
            using var _c = new PooledHashSet<IntVec3>(out var lookCells);
            using var _p = new PooledHashSet<IntVec3>(out var panelCells);

            foreach (KeyValuePair<IntVec3, int> entry in batchOldGroupByCell)
            {
                IntVec3 cell = entry.Key;
                int oldGroupId = entry.Value;
                int newGroupId = groupIdByControllerCell.TryGetValue(cell, out int n) ? n : 0;

                for (int i = 0; i < 8; i++)
                {
                    IntVec3 near = cell + GenAdj.AdjacentCells[i];
                    int nearAfter = groupIdByControllerCell.TryGetValue(near, out int na) ? na : 0;
                    int nearBefore = batchOldGroupByCell.TryGetValue(near, out int nb) ? nb : nearAfter;
                    bool sameBefore = oldGroupId >= 1 && oldGroupId == nearBefore;
                    bool sameAfter = newGroupId >= 1 && newGroupId == nearAfter;
                    if (sameBefore != sameAfter)
                    {
                        linkCells.Add(cell);
                        linkCells.Add(near);
                    }
                }

                if (oldGroupId == 0 || newGroupId == 0)
                {
                    lookCells.Add(cell);
                }
                else if (!batchGroupBefore.TryGetValue(oldGroupId, out GroupLookSnapshot before) ||
                         !after.TryGetValue(newGroupId, out GroupLookSnapshot now) || !before.LookEquals(now))
                {
                    lookCells.Add(cell);
                }
            }

            foreach (KeyValuePair<int, GroupLookSnapshot> entry in after)
            {
                bool redraw = batchLookUnsnapshotted.Contains(entry.Key) ||
                              (batchGroupBefore.TryGetValue(entry.Key, out GroupLookSnapshot before) && before.existed &&
                               !before.LookEquals(entry.Value));
                if (redraw)
                {
                    DirtyGroupCells(entry.Key);
                }
            }

            foreach (int groupId in batchLookUnsnapshotted)
            {
                if (!after.ContainsKey(groupId))
                {
                    DirtyGroupCells(groupId);
                }
            }

            using var _pb = new PooledHashSet<(IntVec3 cell, int side)>(out var panelsBefore);
            using var _pa = new PooledHashSet<(IntVec3 cell, int side)>(out var panelsAfter);
            foreach (KeyValuePair<int, GroupLookSnapshot> entry in batchGroupBefore)
            {
                GroupLookSnapshot before = entry.Value;
                if (before.existed && before.panelKnown && before.panelCell.IsValid)
                {
                    panelsBefore.Add((before.panelCell, before.panelSide));
                }
                else if (before.existed && !before.panelKnown &&
                         after.TryGetValue(entry.Key, out GroupLookSnapshot unknownAfter) &&
                         unknownAfter.panelCell.IsValid)
                {
                    panelCells.Add(unknownAfter.panelCell);
                }
            }

            foreach (GroupLookSnapshot now in after.Values)
            {
                if (now.panelCell.IsValid)
                {
                    panelsAfter.Add((now.panelCell, now.panelSide));
                }
            }

            foreach ((IntVec3 cell, int side) panel in panelsBefore)
            {
                if (!panelsAfter.Contains(panel))
                {
                    panelCells.Add(panel.cell);
                }
            }

            foreach ((IntVec3 cell, int side) panel in panelsAfter)
            {
                if (!panelsBefore.Contains(panel))
                {
                    panelCells.Add(panel.cell);
                }
            }

            lookCells.UnionWith(panelCells);

            foreach (IntVec3 cell in lookCells)
            {
                if (groupIdByControllerCell.ContainsKey(cell))
                {
                    DirtyControllerLookCell(cell);
                }
            }

            foreach (IntVec3 cell in linkCells)
            {
                if (!groupIdByControllerCell.ContainsKey(cell))
                {
                    continue;
                }

                if (!lookCells.Contains(cell))
                {
                    DirtyControllerLookCell(cell);
                }

                ULS_LiftPresenter.NotifyControllerLinksChanged(map, cell);
            }

            foreach (IntVec3 cell in panelCells)
            {
                if (cell.InBounds(map))
                {
                    map.mapDrawer.MapMeshDirty(cell, ULS_MapMeshFlagDefOf.ULS_ControllerLook, regenAdjacentCells: true,
                        regenAdjacentSections: false);
                }
            }
        }
        finally
        {
            batchOldGroupByCell.Clear();
            batchGroupBefore.Clear();
            batchGroupAfter.Clear();
            batchLookUnsnapshotted.Clear();
        }
    }
}
