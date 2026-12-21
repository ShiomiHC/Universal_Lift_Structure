namespace Universal_Lift_Structure;

internal enum ULS_GroupRestState
{
    Empty,
    InFlight,
    Uniform
}

public partial class ULS_ControllerGroupMapComponent : MapComponent
{
    public const int MaxGroupId = 9999;

    internal readonly HashSet<Building_LiftController> allControllers = new HashSet<Building_LiftController>();

    internal ULS_ReadOnlySetView<Building_LiftController> GetAllControllers()
    {
        return new ULS_ReadOnlySetView<Building_LiftController>(allControllers);
    }

    internal bool IsRegistered(Building_LiftController controller)
    {
        return allControllers.Contains(controller);
    }

    internal int ControllerSurfaceRevision { get; private set; }

    internal void NotifyControllerSurfaceChanged()
    {
        ControllerSurfaceRevision = unchecked(ControllerSurfaceRevision + 1);
    }

    internal readonly Dictionary<int, List<IntVec3>> controllerCellsByGroupId = new();

    private readonly Dictionary<IntVec3, int> groupIdByControllerCell = new();

    private Building_LiftController[] controllerByCellIndex;
    private bool[] passThroughByCellIndex;
    private int passThroughCellCount;

    private readonly Dictionary<int, int> membershipRevisionByGroupId = new();
    internal int membershipClock;

    private readonly Dictionary<int, ULS_ProblemCellCache> problemCellCacheByGroupId = new();

    internal readonly ULS_LinkedRangeCache linkedRangeCache = new();

    internal int loweredContentRevision;

    internal int linkedRangeRevision;

    internal void BumpLoweredContent()
    {
        loweredContentRevision = unchecked(loweredContentRevision + 1);
    }

    internal void BumpLinkedRange()
    {
        linkedRangeRevision = unchecked(linkedRangeRevision + 1);
    }

    internal bool indexBuilt;
    internal bool rebuildInProgress;

    internal HashSet<int> disabledGroupIds = new();

    internal readonly HashSet<IntVec3> loweredRoofCollapseCells = new();

    private ULS_PowerSupplyMapComponent powerSupplyComp;

    private ULS_PowerSupplyMapComponent PowerSupply =>
        powerSupplyComp ??= map.GetComponent<ULS_PowerSupplyMapComponent>();

    internal ULS_GroupLiftIntents Intents { get; }

    internal ULS_TrayTabCache TrayTab { get; private set; } = new();
    internal ULS_TrayExpansionRegistry TrayExpansion { get; } = new();

    internal ULS_LoweredSettlement LoweredSettlement { get; }

    internal ULS_LiftRenderView RenderView { get; }

    internal ULS_HeldReprint HeldReprint { get; }

    internal ULS_LiftRunStore LiftRuns { get; }

    internal ULS_LiftRunDriver LiftDriver { get; }

    internal ULS_LiftRunContent LiftContent { get; }

    internal ULS_LiftCoverDrop CoverDrop { get; }

    internal ULS_LiftRunSound LiftSound { get; }

    internal ULS_LiftRunDust LiftDust { get; }

    internal ULS_GroupLiftCommands Commands { get; }

    internal ULS_GroupLanding Landing { get; }

    internal ULS_RegionTopologyReconcile RegionReconcile { get; }

    internal ULS_RenderDirty Dirty { get; }

    public ULS_ControllerGroupMapComponent(Map map) : base(map)
    {
        Dirty = new(this);
        Intents = new ULS_GroupLiftIntents(this);
        LoweredSettlement = new ULS_LoweredSettlement(this);
        RenderView = new ULS_LiftRenderView(this);
        HeldReprint = new ULS_HeldReprint(this);
        LiftRuns = new ULS_LiftRunStore(this);
        LiftDriver = new ULS_LiftRunDriver(this);
        LiftContent = new ULS_LiftRunContent(this);
        CoverDrop = new ULS_LiftCoverDrop(this);
        LiftSound = new ULS_LiftRunSound(this);
        LiftDust = new ULS_LiftRunDust(this);
        Commands = new ULS_GroupLiftCommands(this);
        Landing = new ULS_GroupLanding(this);
        RegionReconcile = new ULS_RegionTopologyReconcile(this);
    }

    private ULS_AutoGroupMapComponent cachedAutoComp;

    internal ULS_AutoGroupMapComponent AutoComp
    {
        get
        {
            if (cachedAutoComp == null && map != null)
            {
                cachedAutoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
            }

            return cachedAutoComp;
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();

        if (Scribe.mode == LoadSaveMode.Saving && indexBuilt && !rebuildInProgress)
        {
            DiscardGroupKeyedStateNotInIndex(reportFound: false);
        }

        Intents.ExposeData();
        Scribe_Collections.Look(ref trayOrderByGroupId, "trayOrderByGroupId", LookMode.Value, LookMode.Deep);
        Scribe_Collections.Look(ref trayNamesByGroupId, "trayNamesByGroupId", LookMode.Value, LookMode.Deep);
        Scribe_Collections.Look(ref disabledGroupIds, "disabledGroupIds", LookMode.Value);

        LiftRuns.ExposeDataLiftRuns();

        if (Scribe.mode is LoadSaveMode.PostLoadInit)
        {
            indexBuilt = false;
            trayOrderByGroupId ??= new();
            trayNamesByGroupId ??= new();
            disabledGroupIds ??= new();
        }
    }

    public bool IsGroupDisabled(int groupId)
    {
        return groupId >= 1 && disabledGroupIds != null && disabledGroupIds.Contains(groupId);
    }

    public void SetGroupDisabled(int groupId, bool disabled)
    {
        if (groupId < 1)
        {
            return;
        }

        disabledGroupIds ??= new();
        bool changed = disabled ? disabledGroupIds.Add(groupId) : disabledGroupIds.Remove(groupId);
        if (!changed)
        {
            return;
        }

        if (disabled)
        {
            Intents.DiscardGroupIntent(groupId);
        }

        AutoComp?.NotifyGroupDisabledChanged(groupId, disabled);
        NotifyGroupLookChanged(groupId, ULS_LookEvent.Availability);
        SyncGroupDisabledOverlays(groupId);
    }

    public void SyncGroupDisabledOverlays(int groupId)
    {
        if (map == null || groupId < 1 ||
            !TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return;
        }

        foreach (IntVec3 cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController member))
            {
                member.SyncDisabledOverlay();
            }
        }

        InvalidateGroupVerdicts(groupId);
    }

    public override void FinalizeInit()
    {
        base.FinalizeInit();
        ConvertLegacyGroupsOnLoad();
        RebuildIndexFromMap();
        AssignDeferredGroupIdsAfterLoad();
        DiscardGroupKeyedStateNotInIndex(reportFound: false);

        MigrateMemberLiftIntentsAfterLoad();

        Intents.RepairTrayRows();
        Intents.RestoreAuthorizedGroupIntents();
        if (UniversalLiftStructureMod.Settings?.liftControlMode == ULS_LiftControlMode.Remote)
        {
            Intents.AuthorizePendingIntents();
        }
        foreach (Building_LiftController controller in allControllers)
        {
            controller.SyncDisabledOverlay();
        }

        ULS_DefAdjuster.TryRestoreHpOnMap(map);

        BackfillLegacyControllerDecks();

        ConvertLegacyContentsOnLoad();

        LiftRuns.RestoreLoadedLiftRuns();

        if (LiftRuns.HasAnyLiftRun)
        {
            ULS_AutoGroupPathing.ClearReachability(map);
        }

        Intents.RepairTraySwitchTimers();

        PowerSupply.InitializeAfterLoad();
    }

    public override void MapComponentTick()
    {
        RenderView.FlushPendingInFlight();
        using var attachmentBatch = new ULS_StructureTransit.AttachmentBatch();
        base.MapComponentTick();

        PowerSupply.FlushIfDirty();

        LiftDriver.TickLiftRuns();
        TickLegacyConversions();
        Intents.TickGroupIntents();
        LoweredSettlement.Tick();
        RegionReconcile.TickRegionTopologyReconcile();
        RenderView.TickLiftMeshCacheCleanup();
        ULS_AutoGroupPathing.FlushDirtyRegions(map);
    }

    public override void MapComponentUpdate()
    {
        base.MapComponentUpdate();
        if (Intents.AnyTraySwitching)
        {
            SectionLayer_ULS_ControllerGlow.UpdateWarningLights();
        }

        if (Find.CurrentMap == map) DrawIntentIcons();
    }

    internal void EnsureIndex()
    {
        if (indexBuilt || rebuildInProgress)
        {
            return;
        }

        RebuildIndexFromMap();
    }

    public int CreateNewGroupId()
    {
        if (!indexBuilt && !rebuildInProgress)
        {
            EnsureIndex();
        }

        return AllocateFreeGroupId(null);
    }

    internal int AllocateFreeGroupId(HashSet<int> reserved)
    {
        for (int candidate = 1; candidate <= MaxGroupId; candidate++)
        {
            if (!controllerCellsByGroupId.ContainsKey(candidate) &&
                !(reserved != null && reserved.Contains(candidate)) &&
                ClaimRecycledGroupId(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_GroupMap_GroupIdRangeExhausted", MaxGroupId));
    }

    private void AssignDeferredGroupIdsAfterLoad()
    {
        if (map is null)
        {
            return;
        }

        using var _ = new PooledList<Building_LiftController>(out var unnumbered);
        foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial))
        {
            if (thing is Building_LiftController { Destroyed: false, ControllerGroupId: < 1 } controller)
            {
                unnumbered.Add(controller);
            }
        }

        if (unnumbered.Count == 0)
        {
            return;
        }

        HashSet<int> reserved = new();
        if (LiftRuns.liftRunSaveRecords != null)
        {
            foreach (ULS_LiftRunSaveRecord record in LiftRuns.liftRunSaveRecords)
            {
                if (record != null && record.groupId >= 1)
                {
                    reserved.Add(record.groupId);
                }
            }
        }

        ULS_AutoGroupMapComponent autoComp = AutoComp;
        foreach (Building_LiftController controller in unnumbered)
        {
            int groupId = AllocateFreeGroupId(reserved);
            controller.ControllerGroupId = groupId;
            RegisterOrUpdateController(controller);
            ULS_AutoGroupPathing.DirtyPathingForController(map, controller);
            autoComp?.NotifyGroupMembershipChanged(groupId);
            ULS_LogText.Report("ULS_Log_Info_Save_GroupMap_DeferredGroupIdAssigned", map, controller, controller.Position, groupId);
        }
    }

    private bool ClaimRecycledGroupId(int groupId)
    {
        ULS_GroupLiftRun run = LiftRuns.TryGetLiftRun(groupId);
        if (run != null)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_GroupMap_RecycledGroupHasRun", map, groupId);
            return false;
        }

        DiscardGroupKeyedState(groupId);
        return true;
    }

    public void RegisterOrUpdateController(Building_LiftController controller)
    {
        if (controller is null || controller.Map != map)
        {
            return;
        }

        if (controller.ControllerGroupId < 1)
        {
            ULS_LogText.Report("ULS_Log_Error_Internal_GroupMap_UnnumberedNotRegistered", map, controller,
                controller.Position, controller.ControllerGroupId);
            return;
        }

        using GroupIdBatchScope _batch = OpenGroupIdBatch();
        allControllers.Add(controller);
        TrayExpansion.Update(controller);
        LoweredSettlement.AddCandidate(controller);
        NotifyControllerSurfaceChanged();
        PowerSupply.MarkTopologyDirty();

        IntVec3 cell = controller.Position;
        if (!cell.IsValid)
        {
            return;
        }

        controllerByCellIndex ??= new Building_LiftController[map.cellIndices.NumGridCells];
        passThroughByCellIndex ??= new bool[map.cellIndices.NumGridCells];

        int groupId = controller.ControllerGroupId;

        bool hadOldGroup = groupIdByControllerCell.TryGetValue(cell, out int oldGroupId);
        int previousCellGroupId = hadOldGroup ? oldGroupId : 0;
        if (previousCellGroupId != groupId)
        {
            RecordGroupIdChange(cell, previousCellGroupId, groupId);
        }

        if (hadOldGroup && oldGroupId != groupId)
        {
            RemoveCellFromGroupList(oldGroupId, cell);
        }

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

        foreach (IntVec3 covered in controller.OccupiedRect())
        {
            if (!covered.InBounds(map))
            {
                continue;
            }

            ref Building_LiftController slot = ref controllerByCellIndex[map.cellIndices.CellToIndex(covered)];
            if (slot == null)
            {
                passageCellCount++;
            }

            slot = controller;
            controller.InvalidatePassage();
            bool hadCell = groupIdByControllerCell.TryGetValue(covered, out int previousGroupId);
            if (hadCell && previousGroupId == groupId)
            {
                continue;
            }

            groupIdByControllerCell[covered] = groupId;
            if (!rebuildInProgress && !hadCell)
            {
                DirtyControllerPresenceChanged(covered);
            }
        }

        if (!rebuildInProgress && !batchMembershipChange)
        {
            RefreshGroupPassageFacts(groupId);
        }
    }

    private bool batchMembershipChange;

    private readonly Dictionary<int, (int revision, int span)> coverSpanByGroupId = new();

    internal int GroupCoverSpan(int groupId)
    {
        if (!TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return 1;
        }

        if (rebuildInProgress)
        {
            return ULS_CoverCloseLayout.Span(cells);
        }

        int revision = membershipRevisionByGroupId.TryGetValue(groupId, out int current) ? current : 0;
        if (coverSpanByGroupId.TryGetValue(groupId, out (int revision, int span) cached) &&
            cached.revision == revision)
        {
            return cached.span;
        }

        int span = ULS_CoverCloseLayout.Span(cells);
        coverSpanByGroupId[groupId] = (revision, span);
        return span;
    }

    private readonly Dictionary<int, (int revision, int trays, int count)> trayCountByGroupId = new();

    private int trayRevision;

    internal void NotifyTraysChanged() => trayRevision++;

    internal int GroupTrayCount(int groupId)
    {
        if (!TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return 0;
        }

        int revision = membershipRevisionByGroupId.TryGetValue(groupId, out int current) ? current : 0;
        if (!rebuildInProgress && trayCountByGroupId.TryGetValue(groupId, out (int revision, int trays, int count) cached) &&
            cached.revision == revision && cached.trays == trayRevision)
        {
            return cached.count;
        }

        using var _ = new PooledHashSet<int>(out var trays);
        foreach (IntVec3 cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController member) && member.Spawned)
            {
                foreach (int tray in member.Trays)
                {
                    trays.Add(tray);
                }
            }
        }

        if (!rebuildInProgress)
        {
            trayCountByGroupId[groupId] = (revision, trayRevision, trays.Count);
        }

        return trays.Count;
    }

    internal void RefreshGroupPassageFacts(int groupId)
    {
        if (!controllerCellsByGroupId.TryGetValue(groupId, out List<IntVec3> list))
        {
            return;
        }

        int trayCount = ULS_GroupTrays.TryGetState(map, groupId, out var state) ? state.trayCount : 1;
        foreach (IntVec3 cell in list)
        {
            if (PassageControllerAt(cell) is { } controller && controller.RefreshPassageFacts(trayCount))
            {
                ULS_AutoGroupPathing.NotifyPassageChangedForController(map, controller);
            }
        }
    }

    private void RemoveControllerCell(IntVec3 cell, Building_LiftController controller)
    {
        if (!cell.InBounds(map))
        {
            return;
        }

        if (controllerByCellIndex != null)
        {
            int index = map.cellIndices.CellToIndex(cell);
            if (controllerByCellIndex[index] == controller)
            {
                SetPassThroughCandidate(index, false);
                controllerByCellIndex[index] = null;
                controller.InvalidatePassage();
                passageCellCount--;
            }
        }

        if (!groupIdByControllerCell.Remove(cell, out int groupId))
        {
            return;
        }

        RecordGroupIdChange(cell, groupId, 0);
        RemoveCellFromGroupList(groupId, cell);
        DirtyControllerPresenceChanged(cell);
    }

    private void DirtyControllerPresenceChanged(IntVec3 cell)
    {
        ULS_SoftShadowReach.DirtyAround(map, cell);
        Dirty.Registration(cell);
        HeldReprint.DirtyHeldShadowFootprint(cell);
    }

    internal ULS_ProblemCellCache ProblemCellCacheFor(int groupId)
    {
        if (!problemCellCacheByGroupId.TryGetValue(groupId, out ULS_ProblemCellCache cache))
        {
            cache = new ULS_ProblemCellCache(groupId);
            problemCellCacheByGroupId.Add(groupId, cache);
        }

        return cache;
    }

    public int GetMembershipRevision(int groupId)
    {
        EnsureIndex();
        return membershipRevisionByGroupId.TryGetValue(groupId, out int revision) ? revision : 0;
    }

    internal int GroupMembershipRevision
    {
        get
        {
            EnsureIndex();
            return membershipClock;
        }
    }

    private int passageCellCount;

    internal bool HasPassageCells => passageCellCount > 0;

    internal bool HasPassThroughCells => passThroughCellCount > 0;

    internal bool PassThroughCandidateAt(IntVec3 cell, out Building_LiftController controller)
    {
        if (passThroughCellCount > 0)
        {
            int index = map.cellIndices.CellToIndex(cell);
            if (passThroughByCellIndex[index])
            {
                controller = controllerByCellIndex[index];
                return controller != null;
            }
        }

        controller = null;
        return false;
    }

    internal void SetPassThroughCandidate(Building_LiftController controller, bool candidate)
    {
        int index = map.cellIndices.CellToIndex(controller.Position);
        if (controllerByCellIndex?[index] == controller)
        {
            SetPassThroughCandidate(index, candidate);
        }
    }

    private void SetPassThroughCandidate(int index, bool candidate)
    {
        if (passThroughByCellIndex[index] == candidate)
        {
            return;
        }

        passThroughByCellIndex[index] = candidate;
        passThroughCellCount += candidate ? 1 : -1;
    }

    internal Building_LiftController PassageControllerAt(IntVec3 cell)
    {
        Building_LiftController[] cells = controllerByCellIndex;
        return cells?[map.cellIndices.CellToIndex(cell)];
    }

    public bool HasControllerAt(IntVec3 cell)
    {
        if (!cell.IsValid)
        {
            return false;
        }

        EnsureIndex();
        return groupIdByControllerCell.ContainsKey(cell);
    }

    internal bool HasControllerAtIndex(int index) => controllerByCellIndex?[index] != null;

    private void BumpMembershipRevision(int groupId)
    {
        if (groupId < 1)
        {
            return;
        }

        membershipRevisionByGroupId[groupId] = unchecked(++membershipClock);
        BumpLoweredContent();
        BumpLinkedRange();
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
            if (!batchMembershipChange)
            {
                RefreshGroupPassageFacts(groupId);
            }
        }

        if (list.Count == 0)
        {
            controllerCellsByGroupId.Remove(groupId);
            DiscardGroupKeyedState(groupId);
        }
    }

    public void DeregisterController(Building_LiftController controller)
    {
        if (controller == null) return;

        using GroupIdBatchScope _batch = OpenGroupIdBatch();
        CellRect occupied = controller.OccupiedRect();
        int groupId = groupIdByControllerCell.TryGetValue(controller.Position, out int id) ? id : 0;
        allControllers.Remove(controller);
        TrayExpansion.Remove(controller);
        LoweredSettlement.Remove(controller);
        NotifyControllerSurfaceChanged();
        PowerSupply.MarkTopologyDirty();
        foreach (IntVec3 covered in occupied)
        {
            RemoveControllerCell(covered, controller);
        }

        ULS_AutoGroupPathing.DirtyPathingForControllerLeaving(map, controller);

        if (groupId >= 1)
        {
            AutoComp?.NotifyGroupMembershipChanged(groupId);
            ULS_AutoGroupPathing.NotifyPassageChanged(map, groupId);
        }
    }

    internal bool TryGetGroupControllerCells(int groupId, out ULS_ReadOnlyListView<IntVec3> cells)
    {
        EnsureIndex();
        bool found = controllerCellsByGroupId.TryGetValue(groupId, out List<IntVec3> list);
        cells = new ULS_ReadOnlyListView<IntVec3>(list);
        return found;
    }

    public void CopyGroupControllerCells(int groupId, List<IntVec3> into)
    {
        if (into == null)
        {
            return;
        }

        into.Clear();
        EnsureIndex();
        if (map != null && controllerCellsByGroupId.TryGetValue(groupId, out List<IntVec3> cells))
        {
            into.AddRange(cells);
        }
    }

    private const int RestMismatchErrorKeyBase = 0x55535200;

    internal ULS_GroupRestState GetGroupRestState(int groupId, out ULS_RestPosition position)
    {
        position = ULS_RestPosition.Raised;
        if (groupId < 1)
        {
            return ULS_GroupRestState.Empty;
        }

        if (LiftRuns.TryGetLiftRun(groupId) != null)
        {
            return ULS_GroupRestState.InFlight;
        }

        if (!TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells) || cells.Count == 0)
        {
            return ULS_GroupRestState.Empty;
        }

        bool any = false;
        ULS_RestPosition first = ULS_RestPosition.Raised;
        foreach (IntVec3 cell in cells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
            {
                continue;
            }

            if (!any)
            {
                first = controller.RestPosition;
                any = true;
            }
            else if (controller.RestPosition != first)
            {
                ULS_LogText.ReportOnce("ULS_Log_Error_Gameplay_GroupMap_RestMismatch", RestMismatchErrorKeyBase + groupId,
                    groupId, cell, controller.RestPosition, first);
                break;
            }
        }

        if (!any)
        {
            return ULS_GroupRestState.Empty;
        }

        position = first;
        return ULS_GroupRestState.Uniform;
    }

    private const int DeckMismatchErrorKeyBase = 0x55535700;

    internal bool TryGetGroupWaterVariant(int groupId, out bool water)
    {
        water = false;
        if (groupId < 1 || !TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return false;
        }

        bool any = false;
        foreach (IntVec3 cell in cells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
            {
                continue;
            }

            bool memberWater = Comp_ULS_ControllerDeck.IsWaterVariant(controller);
            if (!any)
            {
                water = memberWater;
                any = true;
            }
            else if (memberWater != water)
            {
                ULS_LogText.ReportOnce("ULS_Log_Error_Gameplay_GroupMap_DeckMismatch", DeckMismatchErrorKeyBase + groupId, groupId, cell,
                    controller.def.label);
                break;
            }
        }

        return any;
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

    public bool AssignControllerCellsToGroup(List<IntVec3> controllerCells, int groupId, out string rejectKey)
    {
        rejectKey = null;
        if (controllerCells is not { Count: > 0 })
        {
            return true;
        }

        using var _ = new PooledList<Building_LiftController>(out var selected);
        using var _0 = new PooledHashSet<Building_LiftController>(out var seen);
        foreach (IntVec3 cell in controllerCells)
        {
            if (!cell.IsValid || !cell.InBounds(map))
            {
                continue;
            }

            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) && seen.Add(controller))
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

        if (!indexBuilt && !rebuildInProgress)
        {
            EnsureIndex();
        }

        if (!controllerCellsByGroupId.ContainsKey(groupId) && !ClaimRecycledGroupId(groupId))
        {
            rejectKey = ULS_GroupMembershipRules.BusyKey;
            return false;
        }

        foreach (var controller in selected)
        {
            if (controller.ControllerGroupId != groupId)
            {
                Intents.DiscardTraySwitch(controller.ControllerGroupId);
                Intents.DiscardTraySwitch(groupId);
            }
        }

        ULS_GroupTrays.AlignJoiners(map, selected, groupId);

        using var _1 = new PooledHashSet<int>(out var touchedGroupIds);
        using GroupIdBatchScope _batch = OpenGroupIdBatch();
        touchedGroupIds.Add(groupId);
        batchMembershipChange = true;
        try
        {
            foreach (Building_LiftController controller in selected)
            {
                if (controller.ControllerGroupId >= 1)
                {
                    touchedGroupIds.Add(controller.ControllerGroupId);
                }

                controller.ControllerGroupId = groupId;
                RegisterOrUpdateController(controller);
            }
        }
        finally
        {
            batchMembershipChange = false;
        }

        foreach (int touched in touchedGroupIds)
        {
            RefreshGroupPassageFacts(touched);
        }

        Intents.MarkIntentChanged(groupId);

        ULS_AutoGroupMapComponent autoComp = AutoComp;
        if (autoComp != null)
        {
            foreach (int touched in touchedGroupIds)
            {
                autoComp.NotifyGroupMembershipChanged(touched);
            }
        }

        foreach (int touched in touchedGroupIds)
        {
            SyncGroupDisabledOverlays(touched);
            ULS_AutoGroupPathing.NotifyPassageChanged(map, touched);
        }

        return true;
    }

    public bool MergeGroups(int targetGroupId, IReadOnlyList<int> sourceGroupIds, out string rejectKey)
    {
        rejectKey = null;
        EnsureIndex();

        List<IntVec3> cells = new List<IntVec3>();
        for (int i = 0; i < sourceGroupIds.Count; i++)
        {
            int sourceGroupId = sourceGroupIds[i];
            if (sourceGroupId >= 1 && sourceGroupId != targetGroupId &&
                controllerCellsByGroupId.TryGetValue(sourceGroupId, out List<IntVec3> sourceCells))
            {
                cells.AddRange(sourceCells);
            }
        }

        return cells.Count == 0 || AssignControllerCellsToGroup(cells, targetGroupId, out rejectKey);
    }

    private void RebuildIndexFromMap()
    {
        rebuildInProgress = true;
        membershipClock = unchecked(membershipClock + 1);
        panelPlacementByGroupId.Clear();
        groupUsableById.Clear();
        verdictsByGroupId.Clear();
        controllerCellsByGroupId.Clear();
        groupIdByControllerCell.Clear();
        allControllers.Clear();
        TrayTab = new();
        LoweredSettlement.Clear();
        NotifyControllerSurfaceChanged();
        membershipRevisionByGroupId.Clear();
        coverSpanByGroupId.Clear();
        trayCountByGroupId.Clear();
        problemCellCacheByGroupId.Clear();
        foreach (ULS_CoverCloseCache coverClose in RenderView.coverCloseByGroupId.Values)
        {
            RenderView.CellIndex.Unregister(coverClose);
        }

        RenderView.coverCloseByGroupId.Clear();
        linkedRangeCache.gate.Expire();
        BumpLoweredContent();
        BumpLinkedRange();

        if (map is null)
        {
            rebuildInProgress = false;
            indexBuilt = true;
            return;
        }

        List<Thing> things = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
        foreach (var t in things)
        {
            if (t is not Building_LiftController controller || controller.Destroyed)
            {
                continue;
            }

            if (controller.ControllerGroupId < 1)
            {
                continue;
            }

            RegisterOrUpdateController(controller);
        }

        TrayExpansion.Trim(allControllers);
        rebuildInProgress = false;
        indexBuilt = true;
        foreach (int id in controllerCellsByGroupId.Keys)
        {
            BumpMembershipRevision(id);
            RefreshGroupPassageFacts(id);
        }
    }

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

    public void NotifyLiftPhysicalChanged(int groupId)
    {
        Intents.NotifyPhysicalChanged(groupId);
        ULS_AutoGroupPathing.ClearReachability(map);
    }

    public override void MapRemoved()
    {
        ULS_StaticCaches.ForgetMap(map);
        if (Find.Maps == null || Find.Maps.Count == 0)
        {
            ULS_StaticCaches.Clear(ULS_StaticCacheScope.GameTornDown);
        }
    }
}
