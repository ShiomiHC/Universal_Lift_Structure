namespace Universal_Lift_Structure;

public class ULS_ControllerGroupMapComponent : MapComponent
{
    // 正在升降动画的控制器；Patch_DrawManager_DynamicThings 据此筛重绘
    private readonly HashSet<Building_WallController> activeAnimatingControllers =
        new HashSet<Building_WallController>();

    // 地图上所有控制器；虚影渲染与选中高亮都遍历这份名册
    private readonly HashSet<Building_WallController> allControllers = new HashSet<Building_WallController>();

    public void RegisterAnimatingController(Building_WallController controller)
    {
        if (controller != null)
        {
            activeAnimatingControllers.Add(controller);
        }
    }

    public void DeregisterAnimatingController(Building_WallController controller)
    {
        if (controller != null)
        {
            activeAnimatingControllers.Remove(controller);
        }
    }

    public HashSet<Building_WallController> GetActiveAnimatingControllers()
    {
        return activeAnimatingControllers;
    }

    public HashSet<Building_WallController> GetAllControllers()
    {
        return allControllers;
    }

    // 双向映射，必须保持同步
    private readonly Dictionary<int, List<IntVec3>> controllerCellsByGroupId = new();

    private readonly Dictionary<IntVec3, int> groupIdByControllerCell = new();

    // 成员格真正变化时递增；消费方只比这个整数判断组是否变过
    private readonly Dictionary<int, int> membershipRevisionByGroupId = new();
    private int membershipClock;

    private bool indexBuilt;
    private bool rebuildInProgress;

    // 「这组要升还是降」的唯一真相源。成员 Building_WallController 上的同名字段只用于读档迁移
    private Dictionary<int, ULS_LiftActionRequest> expectedLiftActionByGroupId = new();

    // 只对预期 Lower 有意义：降下要从哪一格发起
    private Dictionary<int, IntVec3> lowerStartCellByGroupId = new();

    // 代表 thingIDNumber；勿存 Building 引用，代表换人时不吊住已销毁实例
    private Dictionary<int, int> intentRepresentativeThingIdByGroupId = new();

    public ULS_ControllerGroupMapComponent(Map map) : base(map)
    {
    }

    // 索引数据不序列化，完全从控制器的 ControllerGroupId 字段重建；组意图字典才是存档内容
    public override void ExposeData()
    {
        base.ExposeData();

        List<int> expectedKeys = null;
        List<ULS_LiftActionRequest> expectedValues = null;
        Scribe_Collections.Look(ref expectedLiftActionByGroupId, "expectedLiftActionByGroupId",
            LookMode.Value, LookMode.Value, ref expectedKeys, ref expectedValues);

        List<int> startCellKeys = null;
        List<IntVec3> startCellValues = null;
        Scribe_Collections.Look(ref lowerStartCellByGroupId, "lowerStartCellByGroupId",
            LookMode.Value, LookMode.Value, ref startCellKeys, ref startCellValues);

        List<int> representativeKeys = null;
        List<int> representativeValues = null;
        Scribe_Collections.Look(ref intentRepresentativeThingIdByGroupId, "intentRepresentativeThingIdByGroupId",
            LookMode.Value, LookMode.Value, ref representativeKeys, ref representativeValues);

        if (Scribe.mode is LoadSaveMode.PostLoadInit)
        {
            indexBuilt = false;
            expectedLiftActionByGroupId ??= new();
            lowerStartCellByGroupId ??= new();
            intentRepresentativeThingIdByGroupId ??= new();
        }
    }

    public ULS_LiftActionRequest GetExpectedLiftAction(int groupId)
    {
        if (groupId < 1 || expectedLiftActionByGroupId == null)
        {
            return ULS_LiftActionRequest.None;
        }

        return expectedLiftActionByGroupId.TryGetValue(groupId, out ULS_LiftActionRequest action)
            ? action
            : ULS_LiftActionRequest.None;
    }

    public IntVec3 GetLowerStartCell(int groupId)
    {
        if (groupId < 1 || lowerStartCellByGroupId == null)
        {
            return IntVec3.Invalid;
        }

        return lowerStartCellByGroupId.TryGetValue(groupId, out IntVec3 cell) ? cell : IntVec3.Invalid;
    }

    // 写预期本身不发令：执行器另有授权闸（手动 / 控制台要等小人扳动）
    public void SetExpectedLiftAction(int groupId, ULS_LiftActionRequest action, IntVec3 lowerStartCell)
    {
        if (groupId < 1)
        {
            return;
        }

        expectedLiftActionByGroupId ??= new();
        lowerStartCellByGroupId ??= new();
        ULS_LiftActionRequest previous = GetExpectedLiftAction(groupId);
        if (action == ULS_LiftActionRequest.None)
        {
            expectedLiftActionByGroupId.Remove(groupId);
            lowerStartCellByGroupId.Remove(groupId);
        }
        else
        {
            expectedLiftActionByGroupId[groupId] = action;
            if (action == ULS_LiftActionRequest.Lower)
            {
                lowerStartCellByGroupId[groupId] = lowerStartCell;
            }
            else
            {
                lowerStartCellByGroupId.Remove(groupId);
            }
        }

        if (previous != action)
        {
            MarkIntentChanged(groupId);
        }
    }

    public void DiscardGroupIntent(int groupId)
    {
        if (groupId < 1)
        {
            return;
        }

        expectedLiftActionByGroupId?.Remove(groupId);
        lowerStartCellByGroupId?.Remove(groupId);
        intentRepresentativeThingIdByGroupId?.Remove(groupId);
        intentRuntimeByGroupId.Remove(groupId);
    }

    // 组号回收 / 索引重建后调用：索引里没有这个 ID 就不该再留着它的意图
    private void DiscardIntentsNotInIndex()
    {
        if (expectedLiftActionByGroupId == null)
        {
            return;
        }

        using var _ = new PooledList<int>(out var deadGroupIds);
        foreach (int groupId in expectedLiftActionByGroupId.Keys)
        {
            if (!controllerCellsByGroupId.ContainsKey(groupId))
            {
                deadGroupIds.Add(groupId);
            }
        }

        foreach (int groupId in deadGroupIds)
        {
            DiscardGroupIntent(groupId);
        }
    }

    public override void FinalizeInit()
    {
        base.FinalizeInit();
        RebuildIndexFromMap();
        // 索引里没有的组 ID 须在此清理意图，勿放进 RebuildIndexFromMap
        DiscardIntentsNotInIndex();
        MigrateMemberLiftIntentsAfterLoad();
        ULS_DefAdjuster.TryRestoreHpOnMap(map);
    }

    public override void MapComponentTick()
    {
        base.MapComponentTick();

        TickAnimatingControllers();
        TickGroupIntents();
    }

    private void TickAnimatingControllers()
    {
        if (activeAnimatingControllers.Count == 0)
        {
            return;
        }

        using var _ = new PooledList<Building_WallController>(out var toTick);
        foreach (var controller in activeAnimatingControllers)
        {
            if (controller != null && controller.Spawned)
            {
                toTick.Add(controller);
            }
        }

        foreach (var controller in toTick)
        {
            controller.TickLiftProcess();
        }
    }

    private void EnsureIndex()
    {
        if (indexBuilt || rebuildInProgress)
        {
            return;
        }

        RebuildIndexFromMap();
    }

    // 优先分配 1-1000 范围内的最小可用 ID；若全部占用则回退到 maxId+1
    public int CreateNewGroupId()
    {
        if (!indexBuilt && !rebuildInProgress)
        {
            EnsureIndex();
        }

        for (int candidate = 1; candidate <= 1000; candidate++)
        {
            if (!controllerCellsByGroupId.ContainsKey(candidate))
            {
                ClaimRecycledGroupId(candidate);
                return candidate;
            }
        }

        Log.Error("[ULS] CreateNewGroupId: 1..1000 全被占用，回退到 maxExistingGroupId + 1。");
        int maxExistingGroupId = 0;
        foreach (int existingId in controllerCellsByGroupId.Keys)
        {
            if (existingId > maxExistingGroupId)
            {
                maxExistingGroupId = existingId;
            }
        }

        int fallbackId = maxExistingGroupId + 1;
        ClaimRecycledGroupId(fallbackId);
        return fallbackId;
    }

    // 新组拿到这个号之前把上一任的配置与意图一并丢掉，否则会静默继承
    private void ClaimRecycledGroupId(int groupId)
    {
        map.GetComponent<ULS_AutoGroupMapComponent>()?.DiscardOrphanGroupConfig(groupId);
        if (!controllerCellsByGroupId.ContainsKey(groupId))
        {
            DiscardGroupIntent(groupId);
        }
    }

    public void RegisterOrUpdateController(Building_WallController controller)
    {
        if (controller is null || controller.Map != map)
        {
            return;
        }

        allControllers.Add(controller);

        IntVec3 cell = controller.Position;
        if (!cell.IsValid)
        {
            return;
        }

        int groupId = controller.ControllerGroupId;
        if (groupId < 1)
        {
            groupId = CreateNewGroupId();
            controller.ControllerGroupId = groupId;
        }

        if (groupIdByControllerCell.TryGetValue(cell, out int oldGroupId) && oldGroupId != groupId)
        {
            RemoveCellFromGroupList(oldGroupId, cell);
        }

        groupIdByControllerCell[cell] = groupId;
        if (!controllerCellsByGroupId.TryGetValue(groupId, out List<IntVec3> list))
        {
            list = new();
            controllerCellsByGroupId.Add(groupId, list);
        }

        if (!list.Contains(cell))
        {
            list.Add(cell);
            if (!rebuildInProgress)
            {
                BumpMembershipRevision(groupId);
            }
        }
    }

    public void RemoveControllerCell(IntVec3 cell)
    {
        if (!cell.IsValid)
        {
            return;
        }

        if (!groupIdByControllerCell.Remove(cell, out int groupId))
        {
            return;
        }

        RemoveCellFromGroupList(groupId, cell);
    }

    // 组成员格变化时递增；未建组或组已空为 0
    public int GetMembershipRevision(int groupId)
    {
        EnsureIndex();
        return membershipRevisionByGroupId.TryGetValue(groupId, out int revision) ? revision : 0;
    }

    // 该格是否已有登记控制器；不查 thingGrid
    public bool HasControllerAt(IntVec3 cell)
    {
        if (!cell.IsValid)
        {
            return false;
        }

        EnsureIndex();
        return groupIdByControllerCell.ContainsKey(cell);
    }

    private void BumpMembershipRevision(int groupId)
    {
        if (groupId < 1)
        {
            return;
        }

        membershipRevisionByGroupId[groupId] = unchecked(++membershipClock);
    }

    private void RemoveCellFromGroupList(int groupId, IntVec3 cell)
    {
        if (!controllerCellsByGroupId.TryGetValue(groupId, out List<IntVec3> list))
        {
            return;
        }

        if (!list.Remove(cell))
        {
            return;
        }

        if (!rebuildInProgress)
        {
            BumpMembershipRevision(groupId);
        }

        if (list.Count == 0)
        {
            controllerCellsByGroupId.Remove(groupId);
            membershipRevisionByGroupId.Remove(groupId);
        }
    }

    public void DeregisterController(Building_WallController controller)
    {
        if (controller == null) return;

        allControllers.Remove(controller);
        RemoveControllerCell(controller.Position);
    }

    // 返回内部列表的直接引用，调用者不应修改
    public bool TryGetGroupControllerCells(int groupId, out List<IntVec3> cells)
    {
        EnsureIndex();
        return controllerCellsByGroupId.TryGetValue(groupId, out cells);
    }

    public void GetAllGroupIds(List<int> outGroupIds)
    {
        if (outGroupIds is null)
        {
            return;
        }

        EnsureIndex();
        outGroupIds.Clear();
        foreach (int id in controllerCellsByGroupId.Keys)
        {
            outGroupIds.Add(id);
        }
    }

    public bool AssignControllerCellsToGroup(List<IntVec3> controllerCells, int groupId)
    {
        return AssignControllerCellsToGroup(controllerCells, groupId, out _);
    }


    public bool AssignControllerCellsToGroup(List<IntVec3> controllerCells, int groupId, out string rejectKey)
    {
        rejectKey = null;
        if (controllerCells is not { Count: > 0 })
        {
            return true;
        }

        using var _ = new PooledList<Building_WallController>(out var selected);
        foreach (IntVec3 cell in controllerCells)
        {
            if (!cell.IsValid || !cell.InBounds(map))
            {
                continue;
            }

            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_WallController controller))
            {
                selected.Add(controller);
            }
        }

        if (selected.Count == 0)
        {
            return true;
        }

        if (groupId < 1)
        {
            groupId = CreateNewGroupId();
        }

        if (!ULS_AutoGroupUtility.CanAssignControllersToGroup(map, selected, groupId, out rejectKey))
        {
            return false;
        }

        foreach (Building_WallController controller in selected)
        {
            controller.ControllerGroupId = groupId;
            RegisterOrUpdateController(controller);
        }

        ULS_AutoGroupPathing.DirtyPathingForGroup(map, groupId);
        return true;
    }

    // sourceCells 是内部列表的直接引用，必须先复制再改组
    public void MergeGroups(int targetGroupId, int sourceGroupId)
    {
        if (targetGroupId < 1 || sourceGroupId < 1 || targetGroupId == sourceGroupId)
        {
            return;
        }

        EnsureIndex();
        if (!controllerCellsByGroupId.TryGetValue(sourceGroupId, out List<IntVec3> sourceCells) ||
            sourceCells.Count == 0)
        {
            return;
        }

        using var _ = new PooledList<IntVec3>(out var copy);
        copy.AddRange(sourceCells);
        AssignControllerCellsToGroup(copy, targetGroupId);
    }

    private void RebuildIndexFromMap()
    {
        rebuildInProgress = true;
        controllerCellsByGroupId.Clear();
        groupIdByControllerCell.Clear();
        allControllers.Clear();
        membershipRevisionByGroupId.Clear();

        if (map is null)
        {
            rebuildInProgress = false;
            indexBuilt = true;
            return;
        }

        List<Thing> things = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
        foreach (var t in things)
        {
            if (t is not Building_WallController controller || controller.Destroyed)
            {
                continue;
            }

            int id = controller.ControllerGroupId;
            if (id < 1)
            {
                id = CreateNewGroupId();
                controller.ControllerGroupId = id;
            }

            RegisterOrUpdateController(controller);
        }

        rebuildInProgress = false;
        indexBuilt = true;
        foreach (int id in controllerCellsByGroupId.Keys)
        {
            BumpMembershipRevision(id);
        }
    }

    // 纯内存，不进档：加载期一律标脏，等 FinalizeInit 之后事件或首次执行时再算
    private class GroupIntentRuntime
    {
        public bool alignedCached;
        public bool alignedDirty = true;
        public bool occupiedCached;
        public bool occupiedDirty = true;

        // executeAuthorized：Manual / Console 须小人扳动后才 true
        public bool executeAuthorized;
        public bool executePending;
        public int nextIncompleteRetryTick;
    }

    private readonly Dictionary<int, GroupIntentRuntime> intentRuntimeByGroupId = new();

    private const int OccupancyRecheckIntervalTicks = 30;

    private GroupIntentRuntime GetOrCreateIntentRuntime(int groupId)
    {
        if (!intentRuntimeByGroupId.TryGetValue(groupId, out GroupIntentRuntime runtime))
        {
            runtime = new GroupIntentRuntime();
            intentRuntimeByGroupId.Add(groupId, runtime);
        }

        return runtime;
    }

    // 预期变了：对齐与占用结论都作废，但不代表可以发令
    public void MarkIntentChanged(int groupId)
    {
        if (groupId < 1)
        {
            return;
        }

        GroupIntentRuntime runtime = GetOrCreateIntentRuntime(groupId);
        runtime.alignedDirty = true;
        runtime.occupiedDirty = true;
        runtime.nextIncompleteRetryTick = 0;
    }

    // 升降过程收尾 / 中止：物理态变了，意图还在的话收尾后要再比一次
    public void NotifyLiftPhysicalChanged(int groupId)
    {
        if (groupId < 1 || !HasIntentOrRuntime(groupId))
        {
            return;
        }

        GroupIntentRuntime runtime = GetOrCreateIntentRuntime(groupId);
        runtime.alignedDirty = true;
        runtime.executePending = true;
    }

    public void NotifyOccupancyChanged(int groupId)
    {
        if (groupId < 1 || !HasIntentOrRuntime(groupId))
        {
            return;
        }

        GroupIntentRuntime runtime = GetOrCreateIntentRuntime(groupId);
        runtime.occupiedDirty = true;
        runtime.executePending = true;
    }

    private bool HasIntentOrRuntime(int groupId)
    {
        return GetExpectedLiftAction(groupId) != ULS_LiftActionRequest.None ||
               intentRuntimeByGroupId.ContainsKey(groupId);
    }

    // 外部已发令：补授权，同帧不再 Execute
    public void NotifyGroupIntentIssuedExternally(int groupId)
    {
        if (groupId < 1 || GetExpectedLiftAction(groupId) == ULS_LiftActionRequest.None)
        {
            return;
        }

        GroupIntentRuntime runtime = GetOrCreateIntentRuntime(groupId);
        runtime.executeAuthorized = true;
        runtime.alignedDirty = true;
        runtime.occupiedDirty = true;
        runtime.executePending = false;
        runtime.nextIncompleteRetryTick = Find.TickManager.TicksGame + IntentRetryIntervalTicks;
    }

    private static int IntentRetryIntervalTicks
    {
        get
        {
            UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
            int interval = settings != null
                ? settings.autoGroupCheckIntervalTicks
                : UniversalLiftStructureSettings.AutoGroupCheckIntervalTicksDefault;
            return Mathf.Clamp(interval,
                UniversalLiftStructureSettings.AutoGroupCheckIntervalTicksMin,
                UniversalLiftStructureSettings.AutoGroupCheckIntervalTicksMax);
        }
    }

    // 预期 None 视为齐（不执行）；过程中一律不齐
    public bool IsGroupAligned(int groupId)
    {
        ULS_LiftActionRequest expected = GetExpectedLiftAction(groupId);
        if (expected == ULS_LiftActionRequest.None)
        {
            return true;
        }

        GroupIntentRuntime runtime = GetOrCreateIntentRuntime(groupId);
        if (!runtime.alignedDirty)
        {
            return runtime.alignedCached;
        }

        runtime.alignedCached = ComputeGroupAligned(groupId, expected);
        runtime.alignedDirty = false;
        return runtime.alignedCached;
    }

    // 多格组只有根格持有收纳物，逐格判会把成员格误读成「没收纳」
    private bool ComputeGroupAligned(int groupId, ULS_LiftActionRequest expected)
    {
        if (!TryGetGroupControllerCells(groupId, out List<IntVec3> cells) || cells == null || cells.Count == 0)
        {
            return true;
        }

        using var _ = new PooledHashSet<IntVec3>(out var seenRoots);
        foreach (IntVec3 cell in cells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_WallController member))
            {
                continue;
            }

            IntVec3 rootCell = member.MultiCellGroupRootCell.IsValid
                ? member.MultiCellGroupRootCell
                : member.Position;
            if (!seenRoots.Add(rootCell))
            {
                continue;
            }

            if (!ULS_Utility.TryGetControllerAt(map, rootCell, out Building_WallController rootController))
            {
                continue;
            }

            if (rootController.InLiftProcess)
            {
                return false;
            }

            bool stored = rootController.HasStored;
            if (expected == ULS_LiftActionRequest.Raise ? stored : !stored)
            {
                return false;
            }
        }

        return true;
    }

    public bool IsGroupOccupiedLikeDoor(int groupId)
    {
        GroupIntentRuntime runtime = GetOrCreateIntentRuntime(groupId);
        if (!runtime.occupiedDirty)
        {
            return runtime.occupiedCached;
        }

        runtime.occupiedCached = TryGetGroupControllerCells(groupId, out List<IntVec3> cells) &&
                                 ULS_AutoGroupPathing.GroupOccupiedLikeDoor(map, cells);
        runtime.occupiedDirty = false;
        return runtime.occupiedCached;
    }

    private bool IsGroupBusy(int groupId)
    {
        if (!TryGetGroupControllerCells(groupId, out List<IntVec3> cells) || cells == null)
        {
            return false;
        }

        foreach (IntVec3 cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_WallController member) &&
                member.InLiftProcess)
            {
                return true;
            }
        }

        return false;
    }

    private bool TryGetCommandingController(int groupId, out Building_WallController commander)
    {
        commander = null;
        if (!TryGetGroupControllerCells(groupId, out List<IntVec3> cells) || cells == null)
        {
            return false;
        }

        foreach (IntVec3 cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_WallController member))
            {
                commander = member;
                return true;
            }
        }

        return false;
    }

    // 外部命令入口：调用即授权（Remote Gizmo、小人扳动、自动组传感器）
    public void TryExecuteGroupIntent(int groupId)
    {
        if (groupId < 1)
        {
            return;
        }

        GetOrCreateIntentRuntime(groupId).executeAuthorized = true;
        ExecuteGroupIntentInternal(groupId);
    }

    private void ExecuteGroupIntentInternal(int groupId)
    {
        GroupIntentRuntime runtime = GetOrCreateIntentRuntime(groupId);
        int now = Find.TickManager.TicksGame;
        runtime.executePending = false;
        runtime.nextIncompleteRetryTick = 0;

        ULS_LiftActionRequest expected = GetExpectedLiftAction(groupId);
        if (expected == ULS_LiftActionRequest.None)
        {
            runtime.executeAuthorized = false;
            return;
        }

        if (IsGroupAligned(groupId))
        {
            runtime.executeAuthorized = false;
            RefreshGroupIntentDesignations(groupId);
            return;
        }

        if (expected == ULS_LiftActionRequest.Raise && IsGroupOccupiedLikeDoor(groupId))
        {
            // 占用挡住：等沿边或低频重扫
            runtime.executePending = true;
            if (now >= runtime.nextIncompleteRetryTick)
            {
                runtime.occupiedDirty = true;
                runtime.nextIncompleteRetryTick = now + OccupancyRecheckIntervalTicks;
            }

            return;
        }

        // 过程未收尾时发令只会被逐格拒掉，等 NotifyLiftPhysicalChanged 叫醒
        if (IsGroupBusy(groupId))
        {
            runtime.nextIncompleteRetryTick = now + IntentRetryIntervalTicks;
            return;
        }

        if (!TryGetCommandingController(groupId, out Building_WallController commander))
        {
            return;
        }

        bool isAutoGroup = ULS_AutoGroupUtility.IsAutoGroup(map, groupId);
        if (isAutoGroup)
        {
            ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
            if (autoComp != null && !autoComp.IsGroupToggleAllowed(groupId, now))
            {
                runtime.executePending = true;
                return;
            }
        }

        if (expected == ULS_LiftActionRequest.Raise)
        {
            if (isAutoGroup)
            {
                commander.AutoRaiseGroup();
            }
            else
            {
                commander.ExecuteGroupRaise(showMessage: false);
            }
        }
        else
        {
            IntVec3 startCell = GetLowerStartCell(groupId);
            if (!startCell.IsValid)
            {
                startCell = commander.Position;
            }

            if (isAutoGroup)
            {
                commander.AutoLowerGroup(startCell);
            }
            else
            {
                commander.ExecuteGroupLower(startCell, showMessage: false);
            }
        }

        if (isAutoGroup)
        {
            map.GetComponent<ULS_AutoGroupMapComponent>()?.NotifyGroupCommandIssued(groupId, now, commander);
        }

        runtime.alignedDirty = true;
        if (IsGroupAligned(groupId))
        {
            runtime.executeAuthorized = false;
            RefreshGroupIntentDesignations(groupId);
            return;
        }

        runtime.nextIncompleteRetryTick = now + IntentRetryIntervalTicks;
    }

    private void TickGroupIntents()
    {
        if (intentRuntimeByGroupId.Count == 0)
        {
            return;
        }

        int now = Find.TickManager.TicksGame;
        using var _ = new PooledList<int>(out var dueGroupIds);
        foreach (var kv in intentRuntimeByGroupId)
        {
            GroupIntentRuntime runtime = kv.Value;
            if (!runtime.executeAuthorized)
            {
                continue;
            }

            if (runtime.executePending ||
                (runtime.nextIncompleteRetryTick > 0 && runtime.nextIncompleteRetryTick <= now))
            {
                dueGroupIds.Add(kv.Key);
            }
        }

        foreach (int groupId in dueGroupIds)
        {
            ExecuteGroupIntentInternal(groupId);
        }
    }

    // 该格属于哪个组；只认控制器成员格，不含防卫扫描圆
    public bool TryGetGroupIdAt(IntVec3 cell, out int groupId)
    {
        groupId = 0;
        if (!cell.IsValid)
        {
            return false;
        }

        EnsureIndex();
        return groupIdByControllerCell.TryGetValue(cell, out groupId);
    }

    // 选代表须排除 excluded（尚未注销索引的离图实例）
    public Building_WallController GetIntentRepresentative(int groupId, Building_WallController excluded = null)
    {
        if (!TryGetGroupControllerCells(groupId, out List<IntVec3> cells) || cells == null)
        {
            return null;
        }

        int recordedThingId = intentRepresentativeThingIdByGroupId != null &&
                              intentRepresentativeThingIdByGroupId.TryGetValue(groupId, out int stored)
            ? stored
            : -1;

        Building_WallController recorded = null;
        Building_WallController lowestThingId = null;
        foreach (IntVec3 cell in cells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_WallController member) ||
                member == excluded || !member.Spawned)
            {
                continue;
            }

            if (member.thingIDNumber == recordedThingId)
            {
                recorded = member;
            }

            if (lowestThingId == null || member.thingIDNumber < lowestThingId.thingIDNumber)
            {
                lowestThingId = member;
            }
        }

        return recorded ?? lowestThingId;
    }

    // 把 ULS_FlickLiftStructure 指定收敛到代表身上：新代表补、其余成员一律撤
    public void SyncGroupIntentDesignation(int groupId, bool needsDesignation,
        Building_WallController excluded = null)
    {
        if (groupId < 1 || map == null)
        {
            return;
        }

        Building_WallController representative = needsDesignation
            ? GetIntentRepresentative(groupId, excluded)
            : null;

        intentRepresentativeThingIdByGroupId ??= new();
        if (representative != null)
        {
            intentRepresentativeThingIdByGroupId[groupId] = representative.thingIDNumber;
        }
        else
        {
            intentRepresentativeThingIdByGroupId.Remove(groupId);
        }

        if (!TryGetGroupControllerCells(groupId, out List<IntVec3> cells) || cells == null)
        {
            return;
        }

        foreach (IntVec3 cell in cells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_WallController member))
            {
                continue;
            }

            Designation designation = map.designationManager.DesignationOn(member,
                ULS_DesignationDefOf.ULS_FlickLiftStructure);
            if (member == representative)
            {
                if (designation == null)
                {
                    map.designationManager.AddDesignation(
                        new Designation(member, ULS_DesignationDefOf.ULS_FlickLiftStructure));
                }
            }
            else if (designation != null)
            {
                designation.Delete();
            }
        }
    }

    // 对齐后指定 / 队列该自行消失：走成员的 UpdateLiftDesignation 统一派生，不在这里分控制模式
    private void RefreshGroupIntentDesignations(int groupId)
    {
        if (TryGetCommandingController(groupId, out Building_WallController commander))
        {
            commander.UpdateLiftDesignation();
        }
    }

    // 旧档成员意图 / 控制台队列折进组字典；须等 FinalizeInit，SpawnSetup 期间组索引不完整
    private void MigrateMemberLiftIntentsAfterLoad()
    {
        using var _ = new PooledList<int>(out var groupIds);
        GetAllGroupIds(groupIds);
        ULS_LiftRequestMapComponent requestComp = map?.GetComponent<ULS_LiftRequestMapComponent>();

        foreach (int groupId in groupIds)
        {
            if (!TryGetGroupControllerCells(groupId, out List<IntVec3> cells) || cells == null)
            {
                continue;
            }

            bool alreadyHasGroupIntent = GetExpectedLiftAction(groupId) != ULS_LiftActionRequest.None;
            ULS_LiftActionRequest migrated = ULS_LiftActionRequest.None;
            IntVec3 migratedStartCell = IntVec3.Invalid;

            foreach (IntVec3 cell in cells)
            {
                if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_WallController member))
                {
                    continue;
                }

                ULS_LiftActionRequest memberAction = member.LegacyWantedLiftAction;
                if (memberAction != ULS_LiftActionRequest.None)
                {
                    if (migrated == ULS_LiftActionRequest.None)
                    {
                        migrated = memberAction;
                        migratedStartCell = member.LegacyLiftActionStartCell;
                    }
                    else if (migrated != memberAction)
                    {
                        Log.Warning($"[ULS] 组 {groupId} 的成员意图冲突：取 {migrated}，丢弃 {cell} 上的 {memberAction}。");
                    }
                }

                member.ClearLegacyLiftIntentFields();
            }

            if (!alreadyHasGroupIntent)
            {
                // 更旧的档只把 Console 意图留在队列里
                if (migrated == ULS_LiftActionRequest.None && requestComp != null)
                {
                    ULS_LiftRequest request = requestComp.GetRequestForGroup(groupId);
                    if (request != null)
                    {
                        migrated = request.type == ULS_LiftRequestType.RaiseGroup
                            ? ULS_LiftActionRequest.Raise
                            : ULS_LiftActionRequest.Lower;
                        migratedStartCell = request.startCell;
                    }
                }

                if (migrated != ULS_LiftActionRequest.None)
                {
                    SetExpectedLiftAction(groupId, migrated, migratedStartCell);
                }
            }

            if (GetExpectedLiftAction(groupId) != ULS_LiftActionRequest.None)
            {
                RefreshGroupIntentDesignations(groupId);
            }
        }
    }

    public override void MapRemoved()
    {
        if (Find.Maps == null || Find.Maps.Count == 0)
        {
            ULS_LiftClipRenderer.ClearMeshCache();
            Patch_SelectionDrawer_DrawSelectionOverlays.ClearStaticCaches();
        }
    }
}
