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

    private readonly HashSet<Building_LiftController> allControllers = new HashSet<Building_LiftController>();

    internal ULS_ReadOnlySetView<Building_LiftController> GetAllControllers()
    {
        return new ULS_ReadOnlySetView<Building_LiftController>(allControllers);
    }

    internal int ControllerSurfaceRevision { get; private set; }

    internal void NotifyControllerSurfaceChanged()
    {
        ControllerSurfaceRevision = unchecked(ControllerSurfaceRevision + 1);
    }

    private readonly Dictionary<int, List<IntVec3>> controllerCellsByGroupId = new();

    private readonly Dictionary<IntVec3, int> groupIdByControllerCell = new();

    private Building_LiftController[] controllerByCellIndex;

    private readonly Dictionary<int, int> membershipRevisionByGroupId = new();
    private int membershipClock;

    private readonly Dictionary<int, ULS_ProblemCellCache> problemCellCacheByGroupId = new();

    internal readonly ULS_LinkedRangeCache linkedRangeCache = new();

    internal readonly ULS_LoweredGhostIndex loweredGhostIndex = new();

    private bool indexBuilt;
    private bool rebuildInProgress;

    private Dictionary<int, ULS_LiftActionRequest> wantedLiftActionByGroupId = new();

    private Dictionary<int, ULS_LiftActionRequest> authorizedLiftActionByGroupId = new();

    private Dictionary<int, IntVec3> intentIssuerCellByGroupId = new();

    private HashSet<int> disabledGroupIds = new();

    internal readonly HashSet<IntVec3> loweredRoofCollapseCells = new();

    private ULS_PowerSupplyMapComponent powerSupplyComp;

    private ULS_PowerSupplyMapComponent PowerSupply =>
        powerSupplyComp ??= map.GetComponent<ULS_PowerSupplyMapComponent>();

    public ULS_ControllerGroupMapComponent(Map map) : base(map)
    {
    }

    private ULS_AutoGroupMapComponent cachedAutoComp;

    private ULS_AutoGroupMapComponent AutoComp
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
            DiscardIntentsNotInIndex();
        }

        List<int> wantedKeys = null;
        List<ULS_LiftActionRequest> wantedValues = null;
        Scribe_Collections.Look(ref wantedLiftActionByGroupId, "wantedLiftActionByGroupId",
            LookMode.Value, LookMode.Value, ref wantedKeys, ref wantedValues);

        List<int> authorizedKeys = null;
        List<ULS_LiftActionRequest> authorizedValues = null;
        Scribe_Collections.Look(ref authorizedLiftActionByGroupId, "authorizedLiftActionByGroupId",
            LookMode.Value, LookMode.Value, ref authorizedKeys, ref authorizedValues);

        Scribe_Collections.Look(ref disabledGroupIds, "disabledGroupIds", LookMode.Value);

        List<int> issuerKeys = null;
        List<IntVec3> issuerValues = null;
        Scribe_Collections.Look(ref intentIssuerCellByGroupId, "intentIssuerCellByGroupId",
            LookMode.Value, LookMode.Value, ref issuerKeys, ref issuerValues);

        ExposeDataLiftRuns();

        if (Scribe.mode is LoadSaveMode.PostLoadInit)
        {
            indexBuilt = false;
            wantedLiftActionByGroupId ??= new();
            authorizedLiftActionByGroupId ??= new();
            intentIssuerCellByGroupId ??= new();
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
            DiscardGroupIntent(groupId);
        }

        AutoComp?.NotifyGroupDisabledChanged(groupId, disabled);
        NotifyGroupLookChanged(groupId);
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

    public ULS_LiftActionRequest GetWantedLiftAction(int groupId)
    {
        if (groupId < 1 || wantedLiftActionByGroupId == null)
        {
            return ULS_LiftActionRequest.None;
        }

        return wantedLiftActionByGroupId.TryGetValue(groupId, out ULS_LiftActionRequest action)
            ? action
            : ULS_LiftActionRequest.None;
    }

    public ULS_LiftActionRequest GetAuthorizedLiftAction(int groupId)
    {
        if (groupId < 1 || authorizedLiftActionByGroupId == null)
        {
            return ULS_LiftActionRequest.None;
        }

        return authorizedLiftActionByGroupId.TryGetValue(groupId, out ULS_LiftActionRequest action)
            ? action
            : ULS_LiftActionRequest.None;
    }

    public void SetWantedLiftAction(int groupId, ULS_LiftActionRequest action)
    {
        if (groupId < 1)
        {
            return;
        }

        if (action == ULS_LiftActionRequest.None)
        {
            DiscardGroupIntent(groupId);
            return;
        }

        wantedLiftActionByGroupId ??= new();
        ULS_LiftActionRequest previous = GetWantedLiftAction(groupId);
        wantedLiftActionByGroupId[groupId] = action;

        AutoComp?.WakeDoorGroup(groupId);

        if (previous != action)
        {
            MarkIntentChanged(groupId);
        }

        ConsumeIfSettled(groupId);
    }

    internal bool IsGroupAwaitingOperator(int groupId)
    {
        return GetGroupPendingState(groupId, out _) == GroupPendingState.Awaiting;
    }

    internal bool HasPendingIntent(int groupId)
    {
        if (groupId < 1 || IsGroupDisabled(groupId) ||
            !TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells) || cells is not { Count: > 0 })
        {
            return false;
        }

        ULS_LiftActionRequest wanted = GetWantedLiftAction(groupId);
        if (wanted == ULS_LiftActionRequest.None ||
            wanted == GetAuthorizedLiftAction(groupId))
        {
            return false;
        }

        return !HasActiveLiftInGroup(groupId, wanted) && !ComputeGroupAligned(groupId, wanted);
    }

    internal enum GroupPendingState
    {
        NotPending,
        Awaiting,
        Blocked
    }

    internal GroupPendingState GetGroupPendingState(int groupId, out ULS_GroupLiftVerdict verdict)
    {
        verdict = null;
        if (!HasPendingIntent(groupId))
        {
            return GroupPendingState.NotPending;
        }

        verdict = EvaluateCommand(groupId, GetWantedLiftAction(groupId));
        if (verdict.ok)
        {
            return GroupPendingState.Awaiting;
        }

        return GroupPendingState.Blocked;
    }

    public void AuthorizeGroupIntent(int groupId)
    {
        ULS_LiftActionRequest wanted = GetWantedLiftAction(groupId);
        if (groupId < 1 || wanted == ULS_LiftActionRequest.None)
        {
            return;
        }

        SetAuthorizedLiftAction(groupId, wanted);
        MarkIntentChanged(groupId);
    }

    internal void AuthorizePendingIntents()
    {
        if (wantedLiftActionByGroupId == null)
        {
            return;
        }

        using var _ = new PooledList<int>(out var groupIds);
        foreach (KeyValuePair<int, ULS_LiftActionRequest> entry in wantedLiftActionByGroupId)
        {
            if (GetAuthorizedLiftAction(entry.Key) != entry.Value)
            {
                groupIds.Add(entry.Key);
            }
        }

        foreach (int groupId in groupIds)
        {
            AuthorizeGroupIntent(groupId);
        }
    }

    public void DiscardGroupIntent(int groupId)
    {
        if (groupId < 1)
        {
            return;
        }

        SetAuthorizedLiftAction(groupId, ULS_LiftActionRequest.None);
        wantedLiftActionByGroupId?.Remove(groupId);
        intentIssuerCellByGroupId?.Remove(groupId);
        RemoveIntentRuntime(groupId);
    }

    internal void RecordIntentIssuer(int groupId, ULS_LiftActionRequest action, IntVec3 cell)
    {
        if (groupId < 1 || action == ULS_LiftActionRequest.None)
        {
            return;
        }

        intentIssuerCellByGroupId ??= new();
        if (GetWantedLiftAction(groupId) != action || !intentIssuerCellByGroupId.ContainsKey(groupId))
        {
            intentIssuerCellByGroupId[groupId] = cell;
        }
    }

    internal bool TryGetIntentIssuerCell(int groupId, out IntVec3 cell)
    {
        cell = IntVec3.Invalid;
        return intentIssuerCellByGroupId != null && intentIssuerCellByGroupId.TryGetValue(groupId, out cell);
    }

    private void DiscardIntentsNotInIndex()
    {
        using var _ = new PooledList<int>(out var deadGroupIds);
        if (wantedLiftActionByGroupId != null)
        {
            foreach (int groupId in wantedLiftActionByGroupId.Keys)
            {
                if (!controllerCellsByGroupId.ContainsKey(groupId))
                {
                    deadGroupIds.Add(groupId);
                }
            }
        }

        foreach (int groupId in deadGroupIds)
        {
            DiscardGroupIntent(groupId);
        }

        if (authorizedLiftActionByGroupId != null)
        {
            using var _auth = new PooledList<int>(out var deadAuthorizedGroupIds);
            foreach (int groupId in authorizedLiftActionByGroupId.Keys)
            {
                if (!controllerCellsByGroupId.ContainsKey(groupId))
                {
                    deadAuthorizedGroupIds.Add(groupId);
                }
            }

            foreach (int groupId in deadAuthorizedGroupIds)
            {
                DiscardGroupIntent(groupId);
            }
        }

        if (disabledGroupIds == null || disabledGroupIds.Count == 0)
        {
            return;
        }

        using var _1 = new PooledList<int>(out var deadDisabledGroupIds);
        foreach (int groupId in disabledGroupIds)
        {
            if (!controllerCellsByGroupId.ContainsKey(groupId))
            {
                deadDisabledGroupIds.Add(groupId);
            }
        }

        foreach (int groupId in deadDisabledGroupIds)
        {
            disabledGroupIds.Remove(groupId);
        }
    }

    public override void FinalizeInit()
    {
        base.FinalizeInit();
        ConvertLegacyGroupsOnLoad();
        RebuildIndexFromMap();
        AssignDeferredGroupIdsAfterLoad();
        DiscardIntentsNotInIndex();

        MigrateMemberLiftIntentsAfterLoad();
        RestoreAuthorizedGroupIntents();
        if (UniversalLiftStructureMod.Settings?.liftControlMode == ULS_LiftControlMode.Remote)
        {
            AuthorizePendingIntents();
        }
        foreach (Building_LiftController controller in allControllers)
        {
            controller.SyncDisabledOverlay();
        }

        ULS_DefAdjuster.TryRestoreHpOnMap(map);

        BackfillLegacyControllerDecks();

        ConvertLegacyContentsOnLoad();

        RestoreLoadedLiftRuns();

        PowerSupply.InitializeAfterLoad();
    }

    public override void MapComponentTick()
    {
        base.MapComponentTick();

        PowerSupply.FlushIfDirty();

        TickLiftRuns();
        TickLegacyConversions();
        TickGroupIntents();
        TickLoweredSettlement();
        TickRegionTopologyReconcile();
        TickLiftMeshCacheCleanup();
        ULS_AutoGroupPathing.FlushDirtyRegions(map);
    }

    private readonly ULS_RefreshGate liftMeshCacheCleanupGate = new();

    private void TickLiftMeshCacheCleanup()
    {
        if (!ULS_LiftClipRenderer.HasSettledScopeCaches ||
            HasAnyLiftRun || ULS_PlatformPawnDraw.HasShownPawns)
        {
            return;
        }

        List<Map> maps = Find.Maps;
        if (maps != null)
        {
            foreach (Map other in maps)
            {
                if (other.GetComponent<ULS_ControllerGroupMapComponent>()?.HasAnyLiftRun == true)
                {
                    return;
                }
            }
        }

        if (!liftMeshCacheCleanupGate.Due(fast: false))
        {
            return;
        }

        ULS_StaticCaches.Clear(ULS_StaticCacheScope.LiftsSettled);
        if (maps != null)
        {
            foreach (Map other in maps)
            {
                other.GetComponent<ULS_ControllerGroupMapComponent>()?.ResetRenderView();
            }
        }
    }

    private readonly Dictionary<Building_LiftController, int> loweredSettlementWake =
        new Dictionary<Building_LiftController, int>();

    private readonly PriorityQueue<Building_LiftController, int> loweredSettlementDue =
        new PriorityQueue<Building_LiftController, int>();

    private readonly PriorityQueue<Building_LiftController, float> loweredSettlementSlotDue =
        new PriorityQueue<Building_LiftController, float>();

    private const int LoweredSettlementSlotWait = int.MaxValue;

    private readonly HashSet<Building_LiftController> loweredSettlementSelected = new HashSet<Building_LiftController>();

    private int loweredSettlementLastTick = int.MinValue;

    [ULS_ScratchBuffer]
    private static readonly List<Building_LiftController> LoweredSettlementScratch = new List<Building_LiftController>();

    internal void MarkLoweredSettlement(Building_LiftController controller)
    {
        if (controller is { Spawned: true } && allControllers.Contains(controller) &&
            !AddLoweredSettlementCandidate(controller))
        {
            ScheduleLoweredSettlement(controller, Find.TickManager.TicksGame);
        }
    }

    private bool AddLoweredSettlementCandidate(Building_LiftController controller)
    {
        if (loweredSettlementWake.ContainsKey(controller))
        {
            return false;
        }

        ScheduleLoweredSettlement(controller, Find.TickManager.TicksGame);
        return true;
    }

    private void ScheduleLoweredSettlement(Building_LiftController controller, int wakeTick)
    {
        loweredSettlementWake[controller] = wakeTick;
        loweredSettlementDue.Enqueue(controller, wakeTick);
    }

    private void ClearLoweredSettlement()
    {
        loweredSettlementWake.Clear();
        loweredSettlementDue.Clear();
        loweredSettlementSlotDue.Clear();
    }

    private void RescheduleLoweredSettlement(Building_LiftController controller, int now)
    {
        int earliest = controller.LoweredSettleEarliestDueTick;
        if (earliest > now)
        {
            ScheduleLoweredSettlement(controller, earliest);
            return;
        }

        loweredSettlementWake[controller] = LoweredSettlementSlotWait;
        loweredSettlementSlotDue.Enqueue(controller, controller.LoweredSettleSlotOpensAt);
    }

    internal List<Building_LiftController> LoweredSettlementCandidatesForGuard()
    {
        return new List<Building_LiftController>(loweredSettlementWake.Keys);
    }

    internal bool IsLoweredSettlementCandidateForGuard(Building_LiftController controller)
    {
        return loweredSettlementWake.ContainsKey(controller);
    }

    internal int LoweredSettlementWakeForGuard(Building_LiftController controller)
    {
        return loweredSettlementWake.TryGetValue(controller, out int wake) ? wake : int.MinValue;
    }

    internal void MarkLoweredSettlementAt(IntVec3 cell)
    {
        if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
        {
            MarkLoweredSettlement(controller);
        }
    }

    private void TickLoweredSettlement()
    {
        int now = Find.TickManager.TicksGame;
        if (now < loweredSettlementLastTick)
        {
            List<Building_LiftController> all = new List<Building_LiftController>(loweredSettlementWake.Keys);
            ClearLoweredSettlement();
            foreach (Building_LiftController controller in all)
            {
                ScheduleLoweredSettlement(controller, now);
            }
        }

        loweredSettlementLastTick = now;
        if (loweredSettlementWake.Count == 0)
        {
            return;
        }

        List<Building_LiftController> batch = LoweredSettlementScratch;
        batch.Clear();
        loweredSettlementSelected.Clear();
        List<object> selected = Find.Selector.SelectedObjectsListForReading;
        for (int i = 0; i < selected.Count; i++)
        {
            if (selected[i] is Building_LiftController controller && loweredSettlementWake.ContainsKey(controller) &&
                loweredSettlementSelected.Add(controller))
            {
                batch.Add(controller);
            }
        }

        int selectedCount = batch.Count;
        while (loweredSettlementDue.TryPeek(out Building_LiftController controller, out int wake) && wake <= now)
        {
            loweredSettlementDue.Dequeue();
            if (!loweredSettlementWake.TryGetValue(controller, out int current) || current != wake)
            {
                continue;
            }

            if (loweredSettlementSelected.Contains(controller))
            {
                ScheduleLoweredSettlement(controller, Math.Max(controller.LoweredSettleEarliestDueTick, now + 1));
                continue;
            }

            batch.Add(controller);
        }

        float realtime = Time.realtimeSinceStartup;
        while (loweredSettlementSlotDue.TryPeek(out Building_LiftController controller, out float opensAt) &&
               opensAt <= realtime)
        {
            loweredSettlementSlotDue.Dequeue();
            if (!loweredSettlementWake.TryGetValue(controller, out int current) || current != LoweredSettlementSlotWait)
            {
                continue;
            }

            if (loweredSettlementSelected.Contains(controller))
            {
                ScheduleLoweredSettlement(controller, Math.Max(controller.LoweredSettleEarliestDueTick, now + 1));
                continue;
            }

            batch.Add(controller);
        }

        try
        {
            for (int i = 0; i < batch.Count; i++)
            {
                Building_LiftController controller = batch[i];
                if (!loweredSettlementWake.ContainsKey(controller))
                {
                    continue;
                }

                if (controller is not { Spawned: true } || !allControllers.Contains(controller))
                {
                    loweredSettlementWake.Remove(controller);
                    continue;
                }

                bool isSelected = i < selectedCount;
                controller.TickLoweredSettlement(isSelected);
                if (!controller.HasLoweredSettlementWork)
                {
                    loweredSettlementWake.Remove(controller);
                }
                else if (!isSelected)
                {
                    RescheduleLoweredSettlement(controller, now);
                }
            }
        }
        finally
        {
            batch.Clear();
            loweredSettlementSelected.Clear();
        }
    }


    private ULS_RefreshGate regionReconcileGate;

    private void TickRegionTopologyReconcile()
    {
        if (map == null || map.regionGrid == null)
        {
            return;
        }

        regionReconcileGate ??= new ULS_RefreshGate(map.uniqueID * 131);
        if (!regionReconcileGate.Due(fast: false))
        {
            return;
        }

        foreach (Building_LiftController controller in allControllers)
        {
            if (controller is not { Spawned: true })
            {
                continue;
            }

            if (controller.HasLoweredSettlementWork && AddLoweredSettlementCandidate(controller))
            {
                ULS_LogText.ReportOnce("ULS_Log_Warning_Internal_GroupMap_LoweredSettlementUnmarked", controller.thingIDNumber ^ 0x5E771E,
                    controller.Position, controller);
            }

            IntVec3 cell = controller.Position;
            if (controller.PassageFactsStale(out string factsDetail))
            {
                ULS_LogText.ReportOnce("ULS_Log_Warning_Internal_GroupMap_PassageFactsStale", controller.thingIDNumber ^ 0x51A7E0,
                    controller, cell, factsDetail);
                controller.NotifyPassageCoverageChanged();
            }

            Region region = map.regionGrid.GetRegionAt_NoRebuild_InvalidAllowed(cell);
            if (region is { valid: true })
            {
                RegionType expected = RegionTypeUtility.GetExpectedRegionType(cell, map);
                if (region.type != expected)
                {
                    ULS_CellPassage passage = ULS_PassageRules.Evaluate(map, cell);
                    ULS_LogText.ReportOnce("ULS_Log_Warning_Internal_GroupMap_RegionTypeMismatch", controller.thingIDNumber ^ 0x7E61A0,
                        controller, cell, region.type, expected,
                        passage.phase, passage.structureClass, passage.groupKind, passage.halfOpen,
                        (object)(map.edificeGrid[cell]?.def.defName) ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_None"),
                        (object)(controller.PassageLoweredDef?.defName) ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_Empty"),
                        controller.LiftGateStateForGuard());
                    ULS_AutoGroupPathing.DirtyPathingForController(map, controller);
                }
            }

            if (ULS_VehicleCompatHooks.ReconcileRegionTypeAt?.Invoke(map, cell) is { } vehicleDetail)
            {
                ULS_LogText.ReportOnce("ULS_Log_Warning_Internal_GroupMap_VehicleRegionMismatch", controller.thingIDNumber ^ 0x0EC1A0,
                    controller, cell, vehicleDetail);
            }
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

    public int CreateNewGroupId()
    {
        if (!indexBuilt && !rebuildInProgress)
        {
            EnsureIndex();
        }

        return AllocateFreeGroupId(null);
    }

    private int AllocateFreeGroupId(HashSet<int> reserved)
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
        if (liftRunSaveRecords != null)
        {
            foreach (ULS_LiftRunSaveRecord record in liftRunSaveRecords)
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
            ULS_LogText.Report("ULS_Log_Info_Save_GroupMap_DeferredGroupIdAssigned", controller, controller.Position, groupId, map);
        }
    }

    private bool ClaimRecycledGroupId(int groupId)
    {
        ULS_GroupLiftRun run = TryGetLiftRun(groupId);
        if (run != null)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_GroupMap_RecycledGroupHasRun", groupId, map);
            return false;
        }

        AutoComp?.DiscardOrphanGroupConfig(groupId);
        if (!controllerCellsByGroupId.ContainsKey(groupId))
        {
            DiscardGroupIntent(groupId);
            disabledGroupIds?.Remove(groupId);
        }

        return true;
    }

    internal void RemapIncomingGroupIds(IReadOnlyList<Building_LiftController> incoming)
    {
        if (!indexBuilt && !rebuildInProgress)
        {
            EnsureIndex();
        }

        HashSet<int> reserved = new();
        foreach (Building_LiftController controller in incoming)
        {
            if (controller.ControllerGroupId >= 1)
            {
                reserved.Add(controller.ControllerGroupId);
            }
        }

        Dictionary<int, int> landedGroupIds = new();
        foreach (Building_LiftController controller in incoming)
        {
            int originalGroupId = controller.ControllerGroupId;
            if (originalGroupId < 1)
            {
                continue;
            }

            if (!landedGroupIds.TryGetValue(originalGroupId, out int landedGroupId))
            {
                landedGroupId = originalGroupId;
                if (controllerCellsByGroupId.ContainsKey(originalGroupId))
                {
                    landedGroupId = AllocateFreeGroupId(reserved);
                    reserved.Add(landedGroupId);
                }

                landedGroupIds.Add(originalGroupId, landedGroupId);
            }

            controller.ControllerGroupId = landedGroupId;
        }

        ClaimTransferredConfigs(incoming);
        landingIncoming.AddRange(incoming);
    }

    private readonly List<Building_LiftController> landingIncoming = new();
    private readonly HashSet<int> landingConfigGroupIds = new();

    private void ClaimTransferredConfigs(IReadOnlyList<Building_LiftController> incoming)
    {
        ULS_AutoGroupTransferCrate crate = ULS_AutoGroupTransferCrate.Crate;
        if (crate == null)
        {
            return;
        }

        foreach (Building_LiftController controller in incoming)
        {
            int groupId = controller.ControllerGroupId;
            if (groupId < 1 ||
                !crate.Consume(controller.thingIDNumber,
                    out ULS_PassageGroupKind mode, out string pawnFilterUid, out bool disabled))
            {
                continue;
            }

            AutoComp?.ApplyTransferredConfig(groupId, mode, pawnFilterUid);
            landingConfigGroupIds.Add(groupId);
            if (disabled)
            {
                disabledGroupIds ??= new();
                disabledGroupIds.Add(groupId);
            }
        }
    }

    private void SettleLanding()
    {
        if (landingIncoming.Count == 0 && landingConfigGroupIds.Count == 0)
        {
            return;
        }

        foreach (int groupId in landingConfigGroupIds)
        {
            if (!controllerCellsByGroupId.ContainsKey(groupId))
            {
                ULS_LogText.Report("ULS_Log_Error_Save_GroupMap_LandingConfigNoMember", groupId, map);
                AutoComp?.DiscardOrphanGroupConfig(groupId);
                disabledGroupIds?.Remove(groupId);
            }
        }

        landingConfigGroupIds.Clear();

        ULS_AutoGroupTransferCrate crate = ULS_AutoGroupTransferCrate.Crate;
        foreach (Building_LiftController controller in landingIncoming)
        {
            if (crate == null || controller.ControllerGroupId < 1 ||
                !crate.ConsumeRun(controller.thingIDNumber, out ULS_TransferCrateRunRow row))
            {
                continue;
            }

            if (!controller.Spawned || controller.Map != map)
            {
                ULS_LogText.Report("ULS_Log_Error_Save_GroupMap_LandingRunRowDropped", controller, map);
                continue;
            }

            ClaimTransferRun(controller.ControllerGroupId, row, controller, controller.Position);
        }

        landingIncoming.Clear();
    }

    public void RegisterOrUpdateController(Building_LiftController controller)
    {
        if (controller is null || controller.Map != map)
        {
            return;
        }

        if (controller.ControllerGroupId < 1)
        {
            ULS_LogText.Report("ULS_Log_Error_Internal_GroupMap_UnnumberedNotRegistered", controller, controller.Position,
                controller.ControllerGroupId, map);
            return;
        }

        allControllers.Add(controller);
        AddLoweredSettlementCandidate(controller);
        NotifyControllerSurfaceChanged();
        PowerSupply.MarkTopologyDirty();

        IntVec3 cell = controller.Position;
        if (!cell.IsValid)
        {
            return;
        }

        controllerByCellIndex ??= new Building_LiftController[map.cellIndices.NumGridCells];

        int groupId = controller.ControllerGroupId;

        bool hadOldGroup = groupIdByControllerCell.TryGetValue(cell, out int oldGroupId);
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
            if (groupIdByControllerCell.TryGetValue(covered, out int previousGroupId) &&
                previousGroupId == groupId)
            {
                continue;
            }

            groupIdByControllerCell[covered] = groupId;
            if (!rebuildInProgress)
            {
                NotifyPanelCellChanged(covered, previousGroupId, groupId);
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

    private void RefreshGroupPassageFacts(int groupId)
    {
        if (!controllerCellsByGroupId.TryGetValue(groupId, out List<IntVec3> list))
        {
            return;
        }

        foreach (IntVec3 cell in list)
        {
            if (PassageControllerAt(cell) is { } controller && controller.RefreshPassageFacts())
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
                controllerByCellIndex[index] = null;
                passageCellCount--;
            }
        }

        if (!groupIdByControllerCell.Remove(cell, out int groupId))
        {
            return;
        }

        RemoveCellFromGroupList(groupId, cell);
        NotifyPanelCellChanged(cell, groupId, 0);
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

    private void BumpMembershipRevision(int groupId)
    {
        if (groupId < 1)
        {
            return;
        }

        membershipRevisionByGroupId[groupId] = unchecked(++membershipClock);
        ULS_LoweredGhostEpoch.Bump();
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
            membershipRevisionByGroupId.Remove(groupId);
            coverSpanByGroupId.Remove(groupId);
            verdictsByGroupId.Remove(groupId);
            problemCellCacheByGroupId.Remove(groupId);

            if (indexBuilt && !rebuildInProgress)
            {
                AutoComp?.DiscardOrphanGroupConfig(groupId);
                DiscardGroupIntent(groupId);
                disabledGroupIds?.Remove(groupId);
            }
        }
    }

    public void DeregisterController(Building_LiftController controller)
    {
        if (controller == null) return;

        CellRect occupied = controller.OccupiedRect();
        int groupId = groupIdByControllerCell.TryGetValue(controller.Position, out int id) ? id : 0;
        allControllers.Remove(controller);
        loweredSettlementWake.Remove(controller);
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

        if (TryGetLiftRun(groupId) != null)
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

        using var _ = new PooledList<Building_LiftController>(out var selected);
        foreach (IntVec3 cell in controllerCells)
        {
            if (!cell.IsValid || !cell.InBounds(map))
            {
                continue;
            }

            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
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

        using var _1 = new PooledHashSet<int>(out var touchedGroupIds);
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

        foreach (int touched in touchedGroupIds)
        {
            if (touched != groupId && !controllerCellsByGroupId.ContainsKey(touched))
            {
                DiscardGroupIntent(touched);
            }
        }

        MarkIntentChanged(groupId);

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
        }

        ULS_AutoGroupPathing.NotifyPassageChanged(map, groupId);
        return true;
    }

    public void MergeGroups(int targetGroupId, int sourceGroupId)
    {
        if (targetGroupId < 1 || sourceGroupId < 1 || targetGroupId == sourceGroupId)
        {
            return;
        }

        EnsureIndex();
        if (!ULS_AutoGroupUtility.CanMergeGroups(map, targetGroupId, sourceGroupId, out _))
        {
            return;
        }

        if (!controllerCellsByGroupId.TryGetValue(sourceGroupId, out List<IntVec3> sourceCells) ||
            sourceCells.Count == 0)
        {
            return;
        }

        using var _1 = new PooledList<IntVec3>(out var copy);
        copy.AddRange(sourceCells);
        AssignControllerCellsToGroup(copy, targetGroupId);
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
        ClearLoweredSettlement();
        NotifyControllerSurfaceChanged();
        membershipRevisionByGroupId.Clear();
        coverSpanByGroupId.Clear();
        problemCellCacheByGroupId.Clear();
        linkedRangeCache.gate.Expire();
        ULS_LoweredGhostEpoch.Bump();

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

        rebuildInProgress = false;
        indexBuilt = true;
        foreach (int id in controllerCellsByGroupId.Keys)
        {
            BumpMembershipRevision(id);
            RefreshGroupPassageFacts(id);
        }
    }

    private class GroupIntentRuntime
    {
        public bool alignedCached;
        public bool alignedDirty = true;

        public bool executeAuthorized;
        public bool executePending;

        public int nextRetryTick = int.MaxValue;
    }

    private readonly Dictionary<int, GroupIntentRuntime> intentRuntimeByGroupId = new();

    private struct IntentLane
    {
        public int authorized;
        public int minWake;
        public bool dirty;

        public void Touch()
        {
            dirty = true;
        }

        public bool IsOpen(int runtimeCount, int now)
        {
            return authorized != 0 && runtimeCount != 0 && (dirty || now >= minWake);
        }

        public void Settle(int nextMinWake)
        {
            minWake = nextMinWake;
            dirty = false;
        }
    }

    private IntentLane intentLane = new IntentLane { dirty = true };

    private void SetAuthorizedLiftAction(int groupId, ULS_LiftActionRequest action)
    {
        authorizedLiftActionByGroupId ??= new();
        if (action == ULS_LiftActionRequest.None)
        {
            authorizedLiftActionByGroupId.Remove(groupId);
        }
        else
        {
            authorizedLiftActionByGroupId[groupId] = action;
        }

        if (action != ULS_LiftActionRequest.None)
        {
            SetExecuteAuthorized(GetOrCreateIntentRuntime(groupId), true);
        }
        else if (intentRuntimeByGroupId.TryGetValue(groupId, out GroupIntentRuntime runtime))
        {
            SetExecuteAuthorized(runtime, false);
        }

        WakeIntentLane();
    }

    private void SetExecuteAuthorized(GroupIntentRuntime runtime, bool value)
    {
        if (runtime.executeAuthorized == value)
        {
            return;
        }

        runtime.executeAuthorized = value;
        intentLane.authorized += value ? 1 : -1;
        WakeIntentLane();
    }

    private void WakeIntentLane()
    {
        intentLane.Touch();
    }

    private void RemoveIntentRuntime(int groupId)
    {
        if (!intentRuntimeByGroupId.TryGetValue(groupId, out GroupIntentRuntime runtime))
        {
            return;
        }

        SetExecuteAuthorized(runtime, false);
        intentRuntimeByGroupId.Remove(groupId);

        authorizedLiftActionByGroupId?.Remove(groupId);
    }

    private GroupIntentRuntime GetOrCreateIntentRuntime(int groupId)
    {
        if (!intentRuntimeByGroupId.TryGetValue(groupId, out GroupIntentRuntime runtime))
        {
            runtime = new GroupIntentRuntime();
            intentRuntimeByGroupId.Add(groupId, runtime);
        }

        return runtime;
    }

    public void MarkIntentChanged(int groupId)
    {
        if (groupId < 1)
        {
            return;
        }

        if (!intentRuntimeByGroupId.ContainsKey(groupId) &&
            GetWantedLiftAction(groupId) == ULS_LiftActionRequest.None &&
            GetAuthorizedLiftAction(groupId) == ULS_LiftActionRequest.None)
        {
            return;
        }

        GroupIntentRuntime runtime = GetOrCreateIntentRuntime(groupId);
        runtime.alignedDirty = true;
        runtime.executePending = true;
        WakeIntentLane();
    }

    public void NotifyLiftPhysicalChanged(int groupId)
    {
        if (groupId >= 1 && HasIntentOrRuntime(groupId))
        {
            GroupIntentRuntime runtime = GetOrCreateIntentRuntime(groupId);
            runtime.alignedDirty = true;
            runtime.executePending = true;
            WakeIntentLane();
            ConsumeIfSettled(groupId);
        }

        ULS_AutoGroupPathing.ClearReachability(map);
    }

    private bool HasIntentOrRuntime(int groupId)
    {
        return GetWantedLiftAction(groupId) != ULS_LiftActionRequest.None ||
               GetAuthorizedLiftAction(groupId) != ULS_LiftActionRequest.None ||
               intentRuntimeByGroupId.ContainsKey(groupId);
    }

    public bool IsIntentQuiescent(int groupId)
    {
        if (groupId < 1 || GetWantedLiftAction(groupId) == ULS_LiftActionRequest.None)
        {
            return true;
        }

        return !intentRuntimeByGroupId.TryGetValue(groupId, out GroupIntentRuntime runtime) ||
               (!runtime.executePending && !runtime.executeAuthorized &&
                runtime.nextRetryTick == int.MaxValue);
    }

    private const int IntentRetryIntervalTicks = ULS_AutoGroupUtility.ExecutorRetryIntervalTicks;

    public bool IsGroupAligned(int groupId)
    {
        ULS_LiftActionRequest authorized = GetAuthorizedLiftAction(groupId);
        if (authorized == ULS_LiftActionRequest.None)
        {
            return true;
        }

        GroupIntentRuntime runtime = GetOrCreateIntentRuntime(groupId);
        if (!runtime.alignedDirty)
        {
            return runtime.alignedCached;
        }

        runtime.alignedCached = ComputeGroupAligned(groupId, authorized);
        runtime.alignedDirty = false;
        return runtime.alignedCached;
    }

    public bool IsActionAligned(int groupId, ULS_LiftActionRequest action)
    {
        return action != ULS_LiftActionRequest.None && ComputeGroupAligned(groupId, action);
    }

    private bool ComputeGroupAligned(int groupId, ULS_LiftActionRequest action)
    {
        if (!TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells) || cells.Count == 0)
        {
            return true;
        }

        if (HasActiveLiftInGroup(groupId))
        {
            return false;
        }

        foreach (IntVec3 cell in cells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
            {
                continue;
            }

            bool raised = controller.LiftPhase == ULS_LiftPhase.Raised;
            if (raised != (action == ULS_LiftActionRequest.Raise))
            {
                return false;
            }
        }

        return true;
    }

    private bool HasAnyGroupController(int groupId)
    {
        if (!TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return false;
        }

        foreach (IntVec3 cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out _))
            {
                return true;
            }
        }

        return false;
    }

    public bool TryExecuteGroupIntent(int groupId, bool showMessage = false)
    {
        return TryExecuteGroupIntentWithVerdict(groupId, showMessage, out _);
    }

    internal bool TryExecuteGroupIntentWithVerdict(int groupId, bool showMessage, out ULS_GroupLiftVerdict rejectVerdict)
    {
        rejectVerdict = null;
        if (groupId < 1)
        {
            return false;
        }

        ULS_LiftActionRequest wanted = GetWantedLiftAction(groupId);
        if (wanted == ULS_LiftActionRequest.None)
        {
            RemoveIntentRuntime(groupId);
            return false;
        }

        SetAuthorizedLiftAction(groupId, wanted);
        return ExecuteGroupIntentInternal(groupId, showMessage, out rejectVerdict);
    }

    private bool ExecuteGroupIntentInternal(int groupId, bool showMessage,
        out ULS_GroupLiftVerdict rejectVerdict)
    {
        rejectVerdict = null;
        GroupIntentRuntime runtime = GetOrCreateIntentRuntime(groupId);
        int now = Find.TickManager.TicksGame;

        WakeIntentLane();
        runtime.executePending = false;
        runtime.nextRetryTick = int.MaxValue;

        ULS_LiftActionRequest authorized = GetAuthorizedLiftAction(groupId);
        if (authorized == ULS_LiftActionRequest.None)
        {
            RemoveIntentRuntime(groupId);
            return false;
        }

        if (ConsumeIfSettled(groupId))
        {
            return false;
        }

        ULS_GroupLiftVerdict inFlightVerdict = EvaluateCommand(groupId, authorized);
        if (inFlightVerdict.inFlight == ULS_VerdictInFlight.Same ||
            inFlightVerdict is { inFlight: ULS_VerdictInFlight.Reverse, ok: false })
        {
            runtime.nextRetryTick = now + IntentRetryIntervalTicks;
            if (!inFlightVerdict.ok)
            {
                rejectVerdict = inFlightVerdict;
            }

            return inFlightVerdict.ok;
        }

        if (!HasAnyGroupController(groupId))
        {
            runtime.nextRetryTick = now + IntentRetryIntervalTicks;
            WakeIntentLane();
            return false;
        }

        ULS_AutoGroupMapComponent autoGroupComp = AutoComp;
        bool isAutoGroup = autoGroupComp != null && autoGroupComp.TryGetGroupKind(groupId, out _);
        if (isAutoGroup && autoGroupComp.TryGetToggleCooldownEnd(groupId, now, out int cooldownEnd))
        {
            runtime.nextRetryTick = cooldownEnd;
            return false;
        }

        bool accepted = authorized == ULS_LiftActionRequest.Raise
            ? TryRaiseGroupWithVerdict(groupId, showMessage, out rejectVerdict)
            : TryLowerGroupWithVerdict(groupId, showMessage, out rejectVerdict);

        if (isAutoGroup && (accepted || authorized == ULS_LiftActionRequest.Lower))
        {
            autoGroupComp.NotifyGroupCommandIssued(groupId, now, authorized);
        }

        SettleAfterCommand(groupId, runtime, now);
        return accepted;
    }

    private void SettleAfterCommand(int groupId, GroupIntentRuntime runtime, int now)
    {
        runtime.alignedDirty = true;
        if (ConsumeIfSettled(groupId))
        {
            return;
        }

        if (IsGroupAligned(groupId))
        {
            SetAuthorizedLiftAction(groupId, ULS_LiftActionRequest.None);
        }

        runtime.nextRetryTick = now + IntentRetryIntervalTicks;
        WakeIntentLane();
    }

    internal void RevokeLowerAuthorization(int groupId)
    {
        if (groupId >= 1 && GetAuthorizedLiftAction(groupId) == ULS_LiftActionRequest.Lower)
        {
            SetAuthorizedLiftAction(groupId, ULS_LiftActionRequest.None);
        }
    }

    public bool ConsumeIfSettled(int groupId)
    {
        if (groupId < 1)
        {
            return false;
        }

        ULS_LiftActionRequest wanted = GetWantedLiftAction(groupId);
        if (wanted == ULS_LiftActionRequest.None)
        {
            if (GetAuthorizedLiftAction(groupId) == ULS_LiftActionRequest.None)
            {
                return false;
            }

            DiscardGroupIntent(groupId);
            return true;
        }

        if (HasActiveLiftInGroup(groupId))
        {
            return false;
        }

        if (IsAlignedForConsume(groupId, wanted))
        {
            DiscardGroupIntent(groupId);
            return true;
        }

        ULS_LiftActionRequest authorized = GetAuthorizedLiftAction(groupId);
        if (authorized != ULS_LiftActionRequest.None && authorized != wanted &&
            ComputeGroupAligned(groupId, authorized))
        {
            SetAuthorizedLiftAction(groupId, ULS_LiftActionRequest.None);
            return true;
        }

        return false;
    }

    private bool IsAlignedForConsume(int groupId, ULS_LiftActionRequest action)
    {
        return action == GetAuthorizedLiftAction(groupId)
            ? IsGroupAligned(groupId)
            : ComputeGroupAligned(groupId, action);
    }

    internal static bool intentLaneShadowCheck;
    internal static int intentLaneShadowChecks;
    internal static int intentLaneShadowMismatches;

    private void TickGroupIntents()
    {
        int now = Find.TickManager.TicksGame;

        bool gateOpen = intentLane.IsOpen(intentRuntimeByGroupId.Count, now);
        if (!gateOpen && !intentLaneShadowCheck)
        {
            return;
        }

        int shadowDueCount = 0;
        int firstShadowDue = 0;
        if (intentLaneShadowCheck)
        {
            intentLaneShadowChecks++;
            foreach (var kv in intentRuntimeByGroupId)
            {
                if (IsIntentDue(kv.Value, now) && shadowDueCount++ == 0)
                {
                    firstShadowDue = kv.Key;
                }
            }

            if (!gateOpen && shadowDueCount > 0)
            {
                intentLaneShadowMismatches++;
                ULS_LogText.Report("ULS_Log_Error_Internal_GroupMap_IntentLaneMissedWake", shadowDueCount, firstShadowDue, now,
                    intentLane.dirty, intentLane.minWake);
            }
        }

        if (!gateOpen)
        {
            return;
        }

        using var _due = new PooledList<int>(out var dueGroupIds);
        int minWake = int.MaxValue;
        foreach (var kv in intentRuntimeByGroupId)
        {
            GroupIntentRuntime runtime = kv.Value;
            if (!runtime.executeAuthorized)
            {
                continue;
            }

            if (runtime.executePending)
            {
                dueGroupIds.Add(kv.Key);
                continue;
            }

            int next = runtime.nextRetryTick;
            if (next <= now)
            {
                dueGroupIds.Add(kv.Key);
            }
            else if (next < minWake)
            {
                minWake = next;
            }
        }

        if (intentLaneShadowCheck && dueGroupIds.Count != shadowDueCount)
        {
            intentLaneShadowMismatches++;
            ULS_LogText.Report("ULS_Log_Error_Internal_GroupMap_IntentLaneMismatch", dueGroupIds.Count, shadowDueCount, now);
        }

        intentLane.Settle(minWake);

        foreach (int groupId in dueGroupIds)
        {
            ExecuteGroupIntentInternal(groupId, showMessage: false, out _);
        }
    }

    private static bool IsIntentDue(GroupIntentRuntime runtime, int now)
    {
        return runtime.executeAuthorized &&
               (runtime.executePending || runtime.nextRetryTick <= now);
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

    private void RestoreAuthorizedGroupIntents()
    {
        if (authorizedLiftActionByGroupId == null || authorizedLiftActionByGroupId.Count == 0)
        {
            return;
        }

        using var _ = new PooledList<int>(out var deadGroupIds);
        foreach (int groupId in authorizedLiftActionByGroupId.Keys)
        {
            if (GetWantedLiftAction(groupId) == ULS_LiftActionRequest.None)
            {
                deadGroupIds.Add(groupId);
            }
        }

        foreach (int groupId in deadGroupIds)
        {
            SetAuthorizedLiftAction(groupId, ULS_LiftActionRequest.None);
        }

        using var _1 = new PooledList<int>(out var groupIds);
        groupIds.AddRange(authorizedLiftActionByGroupId.Keys);
        foreach (int groupId in groupIds)
        {
            SetExecuteAuthorized(GetOrCreateIntentRuntime(groupId), true);
            MarkIntentChanged(groupId);
        }
    }

    public override void MapRemoved()
    {
        ULS_PlatformContentDraw.ForgetMap(map);
        ULS_LiftPresenter.ForgetMapAll(map);
        ULS_MapComps.ForgetMap(map);
        if (Find.Maps == null || Find.Maps.Count == 0)
        {
            ULS_StaticCaches.Clear(ULS_StaticCacheScope.GameTornDown);
        }
    }
}
