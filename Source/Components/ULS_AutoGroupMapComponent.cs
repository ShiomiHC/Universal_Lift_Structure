namespace Universal_Lift_Structure;

public class ULS_AutoGroupMapComponent : MapComponent
{
    private class AutoGroupRuntime
    {
        // 组成员版本号，变化时重建扫描格
        public int membershipRevision;

        public List<IntVec3> scanCells;

        public HashSet<IntVec3> scanCellsSet;

        // 最后一次应保持开的 tick（closeDelay 起点）
        public int lastSeenTick = int.MinValue;

        public int nextToggleAllowedTick;

        public int nextCheckTick;
    }


    private const int DefenseIdleIntervalMultiplier = 4;

    private Dictionary<int, ULS_AutoGroupType> filterTypeByGroupId = new();

    private Dictionary<int, bool> defenseModeByGroupId = new();

    private readonly List<int> autoGroupIds = new();
    private int autoGroupIndex;
    private bool autoGroupsDirty = true;
    private int lastRefreshTick;

    private readonly Dictionary<int, AutoGroupRuntime> runtimeByGroupId = new();

    private ULS_ControllerGroupMapComponent cachedGroupComp;

    private ULS_ControllerGroupMapComponent GroupComp
    {
        get
        {
            if (cachedGroupComp == null && map != null)
            {
                cachedGroupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
            }

            return cachedGroupComp;
        }
    }

    public ULS_AutoGroupMapComponent(Map map) : base(map)
    {
    }

    public override void ExposeData()
    {
        base.ExposeData();

        List<int> keys = null;
        List<ULS_AutoGroupType> values = null;
        Scribe_Collections.Look(ref filterTypeByGroupId, "filterTypeByGroupId", LookMode.Value, LookMode.Value,
            ref keys, ref values);

        List<int> defenseKeys = null;
        List<bool> defenseValues = null;
        Scribe_Collections.Look(ref defenseModeByGroupId, "defenseModeByGroupId", LookMode.Value, LookMode.Value,
            ref defenseKeys, ref defenseValues);

        if (Scribe.mode is LoadSaveMode.LoadingVars &&
            (defenseModeByGroupId == null || defenseModeByGroupId.Count == 0))
        {
            List<int> invertedKeys = null;
            List<bool> invertedValues = null;
            Dictionary<int, bool> legacy = null;
            Scribe_Collections.Look(ref legacy, "invertedModeByGroupId", LookMode.Value, LookMode.Value,
                ref invertedKeys, ref invertedValues);
            if (legacy != null && legacy.Count > 0)
            {
                defenseModeByGroupId = legacy;
            }
        }

        if (Scribe.mode is LoadSaveMode.PostLoadInit)
        {
            filterTypeByGroupId ??= new();
            defenseModeByGroupId ??= new();
        }
    }


    public ULS_AutoGroupType GetOrInitGroupFilterType(int groupId, ULS_AutoGroupType defaultType)
    {
        if (groupId < 1)
        {
            return defaultType;
        }

        filterTypeByGroupId ??= new();

        if (!filterTypeByGroupId.TryGetValue(groupId, out ULS_AutoGroupType t))
        {
            t = defaultType;
            filterTypeByGroupId[groupId] = t;
        }

        return t;
    }

    public bool TryGetGroupFilterType(int groupId, out ULS_AutoGroupType type)
    {
        type = default;
        if (groupId < 1 || filterTypeByGroupId is null)
        {
            return false;
        }

        return filterTypeByGroupId.TryGetValue(groupId, out type);
    }

    public void SetGroupFilterType(int groupId, ULS_AutoGroupType type)
    {
        if (groupId < 1)
        {
            return;
        }

        filterTypeByGroupId ??= new();
        filterTypeByGroupId[groupId] = type;
    }

    public bool IsDefenseMode(int groupId)
    {
        if (groupId < 1 || defenseModeByGroupId is null)
        {
            return false;
        }

        return defenseModeByGroupId.TryGetValue(groupId, out bool defense) && defense;
    }

    public void SetDefenseMode(int groupId, bool defense)
    {
        if (groupId < 1)
        {
            return;
        }

        defenseModeByGroupId ??= new();
        defenseModeByGroupId[groupId] = defense;
        ULS_AutoGroupPathing.DirtyPathingForGroup(map, groupId);
    }

    public bool ToggleDefenseMode(int groupId)
    {
        bool current = IsDefenseMode(groupId);
        SetDefenseMode(groupId, !current);
        return !current;
    }

    public void NotifyDoorModePawnApproaching(int groupId, Building_WallController controller, IntVec3 cell)
    {
        if (!runtimeByGroupId.TryGetValue(groupId, out AutoGroupRuntime runtime))
        {
            return;
        }

        runtime.lastSeenTick = Find.TickManager.TicksGame;

        if (controller == null || controller.HasStored || controller.InLiftProcess)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp == null)
        {
            return;
        }

        groupComp.SetExpectedLiftAction(groupId, ULS_LiftActionRequest.Lower, cell);
        groupComp.TryExecuteGroupIntent(groupId);
    }

    // 防卫模式：匹配者的路径算得上「来得及关闸」时立刻升起，不等半径扫描那一拍
    public void NotifyDefensePathHit(int groupId)
    {
        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp == null)
        {
            return;
        }

        if (runtimeByGroupId.TryGetValue(groupId, out AutoGroupRuntime runtime))
        {
            runtime.lastSeenTick = Find.TickManager.TicksGame;
        }

        groupComp.SetExpectedLiftAction(groupId, ULS_LiftActionRequest.Raise, IntVec3.Invalid);
        groupComp.TryExecuteGroupIntent(groupId);
    }

    // 升降振荡的闸：写预期不受它限制，只有执行器真发令时才问它
    public bool IsGroupToggleAllowed(int groupId, int tick)
    {
        return !runtimeByGroupId.TryGetValue(groupId, out AutoGroupRuntime runtime) ||
               tick >= runtime.nextToggleAllowedTick;
    }

    public void NotifyGroupCommandIssued(int groupId, int tick, Building_WallController commander)
    {
        if (groupId < 1)
        {
            return;
        }

        if (!runtimeByGroupId.TryGetValue(groupId, out AutoGroupRuntime runtime))
        {
            runtime = new AutoGroupRuntime { nextCheckTick = tick + 1 };
            runtimeByGroupId.Add(groupId, runtime);
        }

        int cooldown = commander?.GetComp<ULS_AutoGroupMarker>()?.Props.toggleCooldownTicks ?? 60;
        runtime.nextToggleAllowedTick = tick + Mathf.Max(1, cooldown);
    }

    public void NotifyRaiseAbortedByOccupancy(int groupId)
    {
        if (!runtimeByGroupId.TryGetValue(groupId, out AutoGroupRuntime runtime))
        {
            return;
        }

        runtime.lastSeenTick = Find.TickManager.TicksGame;
    }

    // 在控制器添加/移除 AutoGroupMarker 或 ControllerGroupId 变化时调用
    public void NotifyAutoGroupsDirty()
    {
        autoGroupsDirty = true;
    }

    // 组号回收后、新组占用该号之前须清过滤器 / 防卫 / runtime
    public void DiscardOrphanGroupConfig(int groupId)
    {
        if (groupId < 1)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp != null && groupComp.TryGetGroupControllerCells(groupId, out _))
        {
            return;
        }

        filterTypeByGroupId?.Remove(groupId);
        defenseModeByGroupId?.Remove(groupId);
        runtimeByGroupId.Remove(groupId);
    }

    public override void MapComponentTick()
    {
        base.MapComponentTick();

        if (map == null)
        {
            return;
        }

        int tick = Find.TickManager.TicksGame;


        if (autoGroupsDirty || tick - lastRefreshTick >= 250)
        {
            RefreshAutoGroups(tick);
        }

        if (autoGroupIds.Count == 0)
        {
            return;
        }


        int groupsPerTick = (autoGroupIds.Count + 29) / 30;
        if (groupsPerTick < 1)
        {
            groupsPerTick = 1;
        }

        for (int i = 0; i < groupsPerTick; i++)
        {
            if (autoGroupIds.Count == 0)
            {
                break;
            }

            if (autoGroupIndex >= autoGroupIds.Count)
            {
                autoGroupIndex = 0;
            }

            int groupId = autoGroupIds[autoGroupIndex++];
            TryProcessAutoGroup(groupId, tick);
        }
    }

    private void RefreshAutoGroups(int tick)
    {
        autoGroupsDirty = false;
        lastRefreshTick = tick;
        autoGroupIds.Clear();

        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp == null)
        {
            return;
        }

        List<int> allGroupIds = SimplePool<List<int>>.Get();
        allGroupIds.Clear();
        HashSet<int> aliveAutoGroups = SimplePool<HashSet<int>>.Get();
        aliveAutoGroups.Clear();
        List<int> toRemove = null;
        List<int> filterToRemove = null;
        List<int> invertedToRemove = null;
        HashSet<int> aliveIndexedGroups = SimplePool<HashSet<int>>.Get();
        aliveIndexedGroups.Clear();

        try
        {
            groupComp.GetAllGroupIds(allGroupIds);

            foreach (var groupId in allGroupIds)
            {
                if (groupId < 1)
                {
                    continue;
                }

                aliveIndexedGroups.Add(groupId);

                if (!TryInspectAutoGroup(groupId, requireAllMembersAuto: true, out ULS_AutoGroupMarker marker, out _,
                        out _, out _, out _, out _, out string error))
                {
                    if (error != null)
                    {
                        Log.Error($"[ULS] AutoGroup invalid: groupId={groupId} error={error}");
                    }

                    continue;
                }

                if (marker == null)
                {
                    continue;
                }

                autoGroupIds.Add(groupId);
                aliveAutoGroups.Add(groupId);

                if (!runtimeByGroupId.ContainsKey(groupId))
                {
                    int phase = groupId % 30;
                    runtimeByGroupId.Add(groupId, new AutoGroupRuntime { nextCheckTick = tick + phase });
                }
            }


            foreach (var kv in runtimeByGroupId)
            {
                if (!aliveAutoGroups.Contains(kv.Key))
                {
                    toRemove ??= SimplePool<List<int>>.Get();
                    toRemove.Add(kv.Key);
                }
            }

            if (toRemove != null)
            {
                foreach (var t in toRemove)
                {
                    runtimeByGroupId.Remove(t);
                }
            }


            if (filterTypeByGroupId != null)
            {
                foreach (var kv in filterTypeByGroupId)
                {
                    if (!aliveIndexedGroups.Contains(kv.Key))
                    {
                        filterToRemove ??= SimplePool<List<int>>.Get();
                        filterToRemove.Add(kv.Key);
                    }
                }

                if (filterToRemove != null)
                {
                    foreach (var t in filterToRemove)
                    {
                        filterTypeByGroupId.Remove(t);
                    }
                }
            }

            if (defenseModeByGroupId != null)
            {
                foreach (var kv in defenseModeByGroupId)
                {
                    if (!aliveIndexedGroups.Contains(kv.Key))
                    {
                        invertedToRemove ??= SimplePool<List<int>>.Get();
                        invertedToRemove.Add(kv.Key);
                    }
                }

                if (invertedToRemove != null)
                {
                    foreach (var t in invertedToRemove)
                    {
                        defenseModeByGroupId.Remove(t);
                    }
                }
            }
        }
        finally
        {
            allGroupIds.Clear();
            SimplePool<List<int>>.Return(allGroupIds);
            aliveAutoGroups.Clear();
            SimplePool<HashSet<int>>.Return(aliveAutoGroups);

            aliveIndexedGroups.Clear();
            SimplePool<HashSet<int>>.Return(aliveIndexedGroups);

            if (toRemove != null)
            {
                toRemove.Clear();
                SimplePool<List<int>>.Return(toRemove);
            }

            if (filterToRemove != null)
            {
                filterToRemove.Clear();
                SimplePool<List<int>>.Return(filterToRemove);
            }

            if (invertedToRemove != null)
            {
                invertedToRemove.Clear();
                SimplePool<List<int>>.Return(invertedToRemove);
            }
        }


        if (autoGroupIndex >= autoGroupIds.Count)
        {
            autoGroupIndex = 0;
        }
    }

    // 一趟取出代表控制器并累计收纳态。代表为手动控制器时立即返回。requireAllMembersAuto 时才校验全员标记。
    private bool TryInspectAutoGroup(int groupId, bool requireAllMembersAuto, out ULS_AutoGroupMarker marker,
        out List<IntVec3> groupCells, out Building_WallController representative, out IntVec3 representativeCell,
        out bool groupHasAnyStored, out bool groupHasAnyNotStored, out string error)
    {
        marker = null;
        groupCells = null;
        representative = null;
        representativeCell = IntVec3.Invalid;
        groupHasAnyStored = false;
        groupHasAnyNotStored = false;
        error = null;

        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp == null)
        {
            return false;
        }

        if (!groupComp.TryGetGroupControllerCells(groupId, out groupCells) || groupCells == null ||
            groupCells.Count == 0)
        {
            return false;
        }

        foreach (IntVec3 cell in groupCells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_WallController member))
            {
                continue;
            }

            if (representative == null)
            {
                representative = member;
                representativeCell = cell;
                marker = member.GetComp<ULS_AutoGroupMarker>();
                if (marker == null)
                {
                    return true;
                }
            }
            else if (requireAllMembersAuto && member.GetComp<ULS_AutoGroupMarker>() == null)
            {
                error = "group contains manual controller";
                return false;
            }

            if (member.HasStored)
            {
                groupHasAnyStored = true;
            }
            else
            {
                groupHasAnyNotStored = true;
            }
        }

        return representative != null;
    }

    public void ForceProcessAutoGroup(int groupId)
    {
        if (groupId < 1 || map == null)
        {
            return;
        }

        int tick = Find.TickManager.TicksGame;
        if (runtimeByGroupId.TryGetValue(groupId, out AutoGroupRuntime runtime))
        {
            runtime.nextToggleAllowedTick = tick;
        }

        TryProcessAutoGroup(groupId, tick, forceProcess: true);
    }

    private void TryProcessAutoGroup(int groupId, int tick, bool forceProcess = false)
    {
        if (!runtimeByGroupId.TryGetValue(groupId, out AutoGroupRuntime runtime))
        {
            return;
        }

        if (!forceProcess && tick < runtime.nextCheckTick)
        {
            return;
        }

        if (!TryInspectAutoGroup(groupId, requireAllMembersAuto: false, out ULS_AutoGroupMarker marker,
                out List<IntVec3> groupCells, out Building_WallController controller, out IntVec3 controllerCell,
                out bool groupHasAnyStored, out bool groupHasAnyNotStored, out string error))
        {
            if (error != null)
            {
                Log.Error($"[ULS] AutoGroup invalid during tick: groupId={groupId} error={error}");
            }

            return;
        }

        if (marker == null || controller == null)
        {
            return;
        }

        CompProperties_ULS_AutoGroupMarker props = marker.Props;
        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        int interval = settings != null
            ? settings.autoGroupCheckIntervalTicks
            : UniversalLiftStructureSettings.AutoGroupCheckIntervalTicksDefault;
        interval = Mathf.Clamp(interval,
            UniversalLiftStructureSettings.AutoGroupCheckIntervalTicksMin,
            UniversalLiftStructureSettings.AutoGroupCheckIntervalTicksMax);

        runtime.nextCheckTick = tick + interval;

        ULS_AutoGroupType filterType = GetOrInitGroupFilterType(groupId, props.autoGroupType);

        if (IsDefenseMode(groupId))
        {
            TryProcessDefenseGroup(runtime, groupId, tick, interval, props, filterType, groupCells,
                controllerCell, groupHasAnyNotStored);
            return;
        }

        TryProcessDoorGroup(runtime, groupId, tick, props, filterType, groupCells, controllerCell);
    }

    private void TryProcessDefenseGroup(AutoGroupRuntime runtime, int groupId, int tick, int interval,
        CompProperties_ULS_AutoGroupMarker props, ULS_AutoGroupType filterType, List<IntVec3> groupCells,
        IntVec3 controllerCell, bool groupHasAnyNotStored)
    {
        int membershipRevision = GroupComp.GetMembershipRevision(groupId);
        if (runtime.scanCells == null || runtime.scanCells.Count == 0 ||
            runtime.membershipRevision != membershipRevision)
        {
            runtime.membershipRevision = membershipRevision;
            UpdateScanCells(runtime, groupCells, props.maxRadius);
        }

        bool hasTarget = false;
        int cellCount = runtime.scanCells.Count;
        int pawnCount = map.mapPawns.AllPawnsSpawnedCount;

        if (pawnCount <= cellCount && runtime.scanCellsSet != null)
        {
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            foreach (var p in pawns)
            {
                if (p is { Spawned: true } && runtime.scanCellsSet.Contains(p.Position))
                {
                    if (ULS_AutoGroupUtility.PawnMatchesGroupType(p, filterType))
                    {
                        hasTarget = true;
                        break;
                    }
                }
            }
        }
        else
        {
            foreach (var cell in runtime.scanCells)
            {
                if (!cell.InBounds(map))
                {
                    continue;
                }

                List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
                foreach (var t in things)
                {
                    if (t is Pawn pawn && ULS_AutoGroupUtility.PawnMatchesGroupType(pawn, filterType))
                    {
                        hasTarget = true;
                        break;
                    }
                }

                if (hasTarget)
                {
                    break;
                }
            }
        }

        if (hasTarget)
        {
            runtime.lastSeenTick = tick;
        }

        bool raiseWanted = hasTarget;
        if (runtime.lastSeenTick != int.MinValue)
        {
            bool withinDelay = tick - runtime.lastSeenTick < props.closeDelayTicks;
            if (withinDelay)
            {
                raiseWanted = true;
            }
        }

        if (ULS_AutoGroupPathing.GroupOccupiedLikeDoor(map, groupCells))
        {
            raiseWanted = false;
        }

        ApplyAutoGroupIntent(groupId, controllerCell, closeWanted: !raiseWanted);

        // 降下对齐时 nextCheckTick 用 interval * DefenseIdleIntervalMultiplier
        bool raisedOrBusy = groupHasAnyNotStored ||
                            GroupComp?.GetExpectedLiftAction(groupId) == ULS_LiftActionRequest.Raise;
        runtime.nextCheckTick = tick + (raisedOrBusy ? interval : interval * DefenseIdleIntervalMultiplier);
    }

    private void TryProcessDoorGroup(AutoGroupRuntime runtime, int groupId, int tick,
        CompProperties_ULS_AutoGroupMarker props, ULS_AutoGroupType filterType, List<IntVec3> groupCells,
        IntVec3 controllerCell)
    {
        bool occupied = ULS_AutoGroupPathing.GroupOccupiedLikeDoor(map, groupCells);
        bool traversing = ULS_AutoGroupPathing.DoorModeMatchingPawnKeepsOpen(map, groupCells, filterType);
        if (occupied || traversing)
        {
            runtime.lastSeenTick = tick;
        }

        bool closeWanted = occupied || traversing;
        if (runtime.lastSeenTick != int.MinValue)
        {
            bool withinDelay = tick - runtime.lastSeenTick < props.closeDelayTicks;
            if (withinDelay)
            {
                closeWanted = true;
            }
        }

        ApplyAutoGroupIntent(groupId, controllerCell, closeWanted);
    }

    // 自动组每拍只写预期，不再自己发升降令。真正发令与升降振荡冷却都在组执行器里
    private void ApplyAutoGroupIntent(int groupId, IntVec3 controllerCell, bool closeWanted)
    {
        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp == null)
        {
            return;
        }

        if (closeWanted)
        {
            groupComp.SetExpectedLiftAction(groupId, ULS_LiftActionRequest.Lower, controllerCell);
        }
        else
        {
            groupComp.SetExpectedLiftAction(groupId, ULS_LiftActionRequest.Raise, IntVec3.Invalid);
        }

        groupComp.TryExecuteGroupIntent(groupId);
    }

    private void UpdateScanCells(AutoGroupRuntime runtime, List<IntVec3> groupCells, int maxRadius)
    {
        if (maxRadius < 0) maxRadius = 0;

        if (runtime.scanCells == null)
        {
            runtime.scanCells = new List<IntVec3>();
        }
        else
        {
            runtime.scanCells.Clear();
        }

        if (runtime.scanCellsSet == null)
        {
            runtime.scanCellsSet = new HashSet<IntVec3>();
        }
        else
        {
            runtime.scanCellsSet.Clear();
        }

        if (groupCells != null)
        {
            foreach (var center in groupCells)
            {
                for (int dx = -maxRadius; dx <= maxRadius; dx++)
                {
                    for (int dz = -maxRadius; dz <= maxRadius; dz++)
                    {
                        IntVec3 cell = new IntVec3(center.x + dx, 0, center.z + dz);
                        if (cell.InBounds(map))
                        {
                            if (runtime.scanCellsSet.Add(cell))
                            {
                                runtime.scanCells.Add(cell);
                            }
                        }
                    }
                }
            }
        }
    }
}
