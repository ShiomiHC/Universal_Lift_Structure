namespace Universal_Lift_Structure;

internal enum ULS_TraySwitchBlock
{
    None,
    NoGroup,
    InProcess,
    NotLowered,
    LabelMismatch,
    SameTray,
    NoSuchTray,
    NotReady,
    Removing
}

internal sealed class ULS_GroupTrayState
{
    internal int currentTray;
    internal int trayCount;

    internal bool consistent = true;
    internal IntVec3 mismatchCell = IntVec3.Invalid;
    internal int mismatchTray;

    internal readonly List<int> trays = new List<int>();
    internal readonly List<bool> ready = new List<bool>();

    internal readonly List<int> display = new();
    internal readonly Dictionary<int, int> removing = new();
    internal bool NeedsFill => trays.Exists(t => !IsReady(t) && !removing.ContainsKey(t));

    internal bool Contains(int tray) => trays.BinarySearch(tray) >= 0;

    internal bool IsReady(int tray)
    {
        int index = trays.BinarySearch(tray);
        return index >= 0 && ready[index];
    }
}

internal static partial class ULS_GroupTrays
{
    internal const int MaxTrays = ULS_ControllerGroupMapComponent.MaxGroupId;

    private const int CurrentTrayMismatchErrorKeyBase = 0x55535400;

    internal static bool TryGetState(Map map, int groupId, out ULS_GroupTrayState state)
    {
        state = null;
        List<Building_LiftController> members = new List<Building_LiftController>();
        if (map?.GetComponent<ULS_ControllerGroupMapComponent>() is not { } groupComp ||
            !CollectMembers(map, groupComp, groupId, members))
        {
            return false;
        }

        state = Build(members);
        return true;
    }

    internal static bool CollectMembers(Map map, ULS_ControllerGroupMapComponent groupComp, int groupId,
        List<Building_LiftController> into)
    {
        into.Clear();
        if (groupId < 1 || !groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return false;
        }

        foreach (IntVec3 cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController member) && member.Spawned)
            {
                into.Add(member);
            }
        }

        return into.Count > 0;
    }

    internal static ULS_GroupTrayState Build(IReadOnlyList<Building_LiftController> members)
    {
        ULS_GroupTrayState state = new ULS_GroupTrayState { currentTray = members[0].CurrentTray };
        SortedDictionary<int, int> owners = new SortedDictionary<int, int>();
        for (int i = 0; i < members.Count; i++)
        {
            Building_LiftController member = members[i];
            if (state.consistent && member.CurrentTray != state.currentTray)
            {
                state.consistent = false;
                state.mismatchCell = member.Position;
                state.mismatchTray = member.CurrentTray;
            }

            foreach (var order in member.TrayRemovalOrders)
                state.removing[order.tray] = state.removing.GetValueOrDefault(order.tray) + 1;
            foreach (var order in member.TrayExpandOrders) owners.TryAdd(order.tray, 0);
            foreach (int tray in member.Trays)
            {
                owners.TryGetValue(tray, out int count);
                owners[tray] = count + 1;
            }
        }

        foreach (KeyValuePair<int, int> pair in owners)
        {
            if (pair.Value > 0) state.trayCount++;
            state.trays.Add(pair.Key);
            state.ready.Add(pair.Value == members.Count);
        }

        int id = members[0].ControllerGroupId;
        if (id >= 1 && members[0].Map?.GetComponent<ULS_ControllerGroupMapComponent>()
            .trayOrderByGroupId.GetValueOrDefault(id) is { } orderRow)
        {
            foreach (int tray in orderRow.values)
                if (owners.Remove(tray)) state.display.Add(tray);
        }
        state.display.AddRange(owners.Keys);
        return state;
    }

    internal static ULS_TraySwitchBlock Switch(Map map, int groupId, int targetTray)
    {
        List<Building_LiftController> members = new List<Building_LiftController>();
        ULS_TraySwitchBlock block = Evaluate(map, groupId, targetTray, members, out ULS_GroupTrayState state);
        if (block != ULS_TraySwitchBlock.None)
        {
            return block;
        }

        ULS_ControllerContainerMapComponent containers = ULS_ControllerContainerMapComponent.For(map);
        int fromTray = state.currentTray;
        List<ULS_LoweredRecord> records = new List<ULS_LoweredRecord>();
        using (containers.BeginContentBatch())
        {
            for (int i = 0; i < members.Count; i++)
            {
                Building_LiftController member = members[i];
                records.Clear();
                ULS_ControllerContainers.RecordsAnchoredAt(map, member.Position, ULS_TrayScope.Current, records);
                bool maskStowed = false;
                for (int r = 0; r < records.Count; r++)
                {
                    if (records[r].thing is { } thing && ULS_LoweredContents.IsEdificeThing(thing))
                    {
                        member.StowLinkMaskInto(records[r]);
                        maskStowed = true;
                    }

                    containers.SetStowedTray(records[r], fromTray);
                }

                if (!maskStowed)
                {
                    member.ClearLoweredLinkMaskCache();
                }
            }

            for (int i = 0; i < members.Count; i++)
            {
                Building_LiftController member = members[i];
                records.Clear();
                ULS_ControllerContainers.RecordsAnchoredAt(map, member.Position, ULS_TrayScope.All, records);
                for (int r = 0; r < records.Count; r++)
                {
                    if (records[r].stowedTray != targetTray)
                    {
                        continue;
                    }

                    containers.SetStowedTray(records[r], -1);
                    if (records[r].thing is { } thing && ULS_LoweredContents.IsEdificeThing(thing))
                    {
                        member.TakeLinkMaskFrom(records[r]);
                    }
                }
            }

            for (int i = 0; i < members.Count; i++)
            {
                members[i].SwitchCurrentTrayTo(targetTray);
            }
        }

        return ULS_TraySwitchBlock.None;
    }

    private static ULS_TraySwitchBlock Evaluate(Map map, int groupId, int targetTray, List<Building_LiftController> members,
        out ULS_GroupTrayState state)
    {
        state = null;
        if (map?.GetComponent<ULS_ControllerGroupMapComponent>() is not { } groupComp ||
            !CollectMembers(map, groupComp, groupId, members))
        {
            return ULS_TraySwitchBlock.NoGroup;
        }

        if (groupComp.LiftRuns.HasActiveLiftInGroup(groupId))
        {
            return ULS_TraySwitchBlock.InProcess;
        }

        for (int i = 0; i < members.Count; i++)
        {
            if (members[i].RestPosition != ULS_RestPosition.Lowered)
            {
                return ULS_TraySwitchBlock.NotLowered;
            }
        }

        state = Build(members);
        if (!state.consistent)
        {
            ULS_LogText.ReportOnce("ULS_Log_Error_Gameplay_GroupTrays_CurrentTrayMismatch",
                CurrentTrayMismatchErrorKeyBase + groupId, groupId, state.mismatchCell, state.mismatchTray, state.currentTray);
            return ULS_TraySwitchBlock.LabelMismatch;
        }

        if (targetTray == state.currentTray)
        {
            return ULS_TraySwitchBlock.SameTray;
        }

        if (!state.Contains(targetTray))
        {
            return ULS_TraySwitchBlock.NoSuchTray;
        }

        if (state.removing.ContainsKey(targetTray)) return ULS_TraySwitchBlock.Removing;
        return state.IsReady(targetTray) ? ULS_TraySwitchBlock.None : ULS_TraySwitchBlock.NotReady;
    }

    internal static int NextFreeTray(Map map, int groupId)
    {
        if (!TryGetState(map, groupId, out ULS_GroupTrayState state))
        {
            return 0;
        }

        int tray = 0;
        while (state.Contains(tray))
        {
            tray++;
        }

        return tray;
    }

    internal static void AddTrayToGroup(Map map, int groupId, int tray)
    {
        List<Building_LiftController> members = new List<Building_LiftController>();
        if (map?.GetComponent<ULS_ControllerGroupMapComponent>() is not { } groupComp ||
            !CollectMembers(map, groupComp, groupId, members))
        {
            return;
        }

        PrepareNewTray(map, groupId, Build(members), tray);
        for (int i = 0; i < members.Count; i++)
        {
            members[i].AddTray(tray);
        }
    }

    internal static void FillTrays(Map map, int groupId)
    {
        if (!TryGetState(map, groupId, out ULS_GroupTrayState state))
        {
            return;
        }

        foreach (int tray in state.trays)
        {
            if (!state.IsReady(tray) && !state.removing.ContainsKey(tray))
            {
                AddTrayToGroup(map, groupId, tray);
            }
        }
    }

    internal static void CollectMissingMembers(Map map, int groupId, int tray, List<Building_LiftController> outMembers)
    {
        outMembers.Clear();
        if (map?.GetComponent<ULS_ControllerGroupMapComponent>() is not { } groups ||
            !CollectMembers(map, groups, groupId, outMembers)) return;
        if (!outMembers.Exists(m => m.HasTray(tray) || m.HasTrayOrder(tray)))
        {
            outMembers.Clear();
            return;
        }

        outMembers.RemoveAll(m => m.HasTray(tray));
        outMembers.Sort((a, b) => ReadingOrder(a.Position, b.Position));
    }

    internal static int ReadingOrder(IntVec3 a, IntVec3 b) => a.z == b.z ? a.x.CompareTo(b.x) : b.z.CompareTo(a.z);

    internal static void AlignJoiners(Map map, IReadOnlyList<Building_LiftController> joiners, int targetGroupId)
    {
        List<Building_LiftController> movers = new List<Building_LiftController>();
        for (int i = 0; i < joiners.Count; i++)
        {
            if (joiners[i] is { Spawned: true } joiner && joiner.ControllerGroupId != targetGroupId)
            {
                movers.Add(joiner);
            }
        }

        if (movers.Count == 0)
        {
            return;
        }

        TryGetState(map, targetGroupId, out ULS_GroupTrayState target);
        Dictionary<int, TrayMapping> mappings = new Dictionary<int, TrayMapping>();
        for (int i = 0; i < movers.Count; i++)
        {
            int key = SourceKey(movers[i], i);
            if (mappings.ContainsKey(key))
            {
                continue;
            }

            ULS_GroupTrayState source = movers[i].ControllerGroupId >= 1 &&
                                        TryGetState(map, movers[i].ControllerGroupId, out ULS_GroupTrayState groupState)
                ? groupState
                : Build(new List<Building_LiftController> { movers[i] });
            if (target == null)
            {
                target = source;
                if (key > 0) map.GetComponent<ULS_ControllerGroupMapComponent>().CopyTrayLabels(key, targetGroupId);
            }
            mappings.Add(key, TrayMapping.Build(source, target));
        }

        Dictionary<Building_LiftController, List<int>> alignedTrays = new Dictionary<Building_LiftController, List<int>>();
        for (int i = 0; i < movers.Count; i++)
        {
            Building_LiftController mover = movers[i];
            TrayMapping mapping = mappings[SourceKey(mover, i)];
            List<int> aligned = new List<int>(mover.TrayLayers);
            foreach (int tray in mover.Trays)
            {
                InsertSorted(aligned, mapping.Map(tray));
            }

            alignedTrays.Add(mover, aligned);
        }

        ULS_ControllerContainerMapComponent containers = ULS_ControllerContainerMapComponent.For(map);
        List<ULS_LoweredRecord> records = new List<ULS_LoweredRecord>();
        for (int i = 0; i < movers.Count; i++)
        {
            Building_LiftController mover = movers[i];
            TrayMapping mapping = mappings[SourceKey(mover, i)];
            records.Clear();
            ULS_ControllerContainers.RecordsAnchoredAt(map, mover.Position, ULS_TrayScope.All, records);
            for (int r = 0; r < records.Count; r++)
            {
                ULS_LoweredRecord record = records[r];
                if (record.stowedTray < 0)
                {
                    continue;
                }

                if (!mapping.TryMap(record.stowedTray, out int mapped))
                {
                    mapped = mapping.AddFresh(record.stowedTray);
                    ULS_LogText.Report("ULS_Log_Error_Gameplay_GroupTrays_AlignUnmappedTray", map, mover, mover.Position,
                        record.thing?.LabelCap, record.stowedTray, mapped);
                }

                if (containers.TryGetPlacement(record, out _, out CellRect footprint))
                {
                    foreach (IntVec3 cell in footprint)
                    {
                        if (cell.InBounds(map) && ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController under) &&
                            alignedTrays.TryGetValue(under, out List<int> underTrays))
                        {
                            InsertSorted(underTrays, mapped);
                        }
                    }
                }

                containers.SetStowedTray(record, mapped);
            }
        }

        for (int i = 0; i < movers.Count; i++)
        {
            Building_LiftController mover = movers[i];
            TrayMapping mapping = mappings[SourceKey(mover, i)];
            mover.RemapTrayExpansion(mapping.Map);
            mover.ReplaceTrays(alignedTrays[mover], mapping.Map(mover.CurrentTray));
            foreach (int tray in mover.Trays) PrepareNewTray(map, targetGroupId, target, tray);
            foreach (var order in mover.TrayExpandOrders) PrepareNewTray(map, targetGroupId, target, order.tray);
        }
    }

    private static int SourceKey(Building_LiftController mover, int index) =>
        mover.ControllerGroupId >= 1 ? mover.ControllerGroupId : -(index + 1);

    private static void InsertSorted(List<int> sorted, int tray)
    {
        int index = sorted.BinarySearch(tray);
        if (index < 0)
        {
            sorted.Insert(~index, tray);
        }
    }

    private sealed class TrayMapping
    {
        private readonly Dictionary<int, int> map = new Dictionary<int, int>();
        private readonly HashSet<int> used = new HashSet<int>();
        private ULS_GroupTrayState target;

        internal static TrayMapping Build(ULS_GroupTrayState source, ULS_GroupTrayState target)
        {
            TrayMapping mapping = new TrayMapping { target = target };
            if (source == target)
            {
                foreach (int tray in source.trays) mapping.Assign(tray, tray);
                return mapping;
            }
            mapping.Assign(source.currentTray, target.currentTray);
            List<int> targetOthers = new List<int>();
            foreach (int tray in target.display)
            {
                if (tray != target.currentTray && !target.removing.ContainsKey(tray))
                {
                    targetOthers.Add(tray);
                }
            }

            int k = 0;
            foreach (int tray in source.display)
            {
                if (tray == source.currentTray)
                {
                    continue;
                }

                if (source.removing.ContainsKey(tray))
                {
                    mapping.AddFresh(tray);
                    continue;
                }
                mapping.Assign(tray, k < targetOthers.Count ? targetOthers[k] : mapping.FreeTray());
                k++;
            }

            return mapping;
        }

        internal int Map(int tray) => map[tray];

        internal bool TryMap(int tray, out int mapped) => map.TryGetValue(tray, out mapped);

        internal int AddFresh(int tray)
        {
            int fresh = FreeTray();
            Assign(tray, fresh);
            return fresh;
        }

        private void Assign(int from, int to)
        {
            map[from] = to;
            used.Add(to);
        }

        private int FreeTray()
        {
            int tray = 0;
            while (target.Contains(tray) || used.Contains(tray))
            {
                tray++;
            }

            return tray;
        }
    }
}
