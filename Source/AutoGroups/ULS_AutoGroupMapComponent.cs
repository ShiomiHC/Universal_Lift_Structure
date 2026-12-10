namespace Universal_Lift_Structure;

public readonly struct ULS_AutoGroupShape
{
    public readonly int notRaisedRoots;

    public readonly int raisedRoots;

    public ULS_AutoGroupShape(int notRaisedRoots, int raisedRoots)
    {
        this.notRaisedRoots = notRaisedRoots;
        this.raisedRoots = raisedRoots;
    }

    public bool AllLowered => raisedRoots == 0;

    public bool AllRaised => notRaisedRoots == 0;

    public bool RestingClosed => raisedRoots > 0 && notRaisedRoots == 0;
}

public readonly struct ULS_GroupFilterView
{
    public readonly string uid;
    public readonly Color color;
    public readonly int colorSlot;
    public readonly bool followsDefault;

    public ULS_GroupFilterView(string uid, Color color, int colorSlot, bool followsDefault)
    {
        this.uid = uid;
        this.color = color;
        this.colorSlot = colorSlot;
        this.followsDefault = followsDefault;
    }
}

public partial class ULS_AutoGroupMapComponent : MapComponent
{
    internal const int CloseDelayTicks = 110;

    private readonly List<int> autoGroupIds = new();
    private bool autoGroupsDirty = true;

    private int lastSlowBeatTick = int.MinValue;

    private bool autoLaneDirty = true;
    private int autoLaneMinWake = int.MinValue;

    internal readonly Dictionary<int, ULS_AutoGroupRecord> recordByGroupId = new();

    private ULS_ControllerGroupMapComponent cachedGroupComp;

    internal ULS_ControllerGroupMapComponent GroupComp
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

    internal ULS_AutoGroupConfig Config { get; }

    internal ULS_PassageFactTable PassageFacts { get; }

    internal ULS_DoorLowerVerdicts DoorVerdicts { get; }

    internal ULS_PortalExchange Portals { get; }

    public ULS_AutoGroupMapComponent(Map map) : base(map)
    {
        Config = new ULS_AutoGroupConfig(this);
        PassageFacts = new ULS_PassageFactTable(this);
        DoorVerdicts = new ULS_DoorLowerVerdicts(this);
        Portals = new ULS_PortalExchange(this);
    }

    public override void ExposeData()
    {
        base.ExposeData();

        if (Scribe.mode == LoadSaveMode.Saving)
        {
            GroupComp?.DiscardGroupKeyedStateNotInIndex(reportFound: false);
        }

        Config.ExposeData();
    }


    public bool TryGetGroupKind(int groupId, out ULS_PassageGroupKind kind)
    {
        kind = ULS_PassageGroupKind.Manual;
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
        {
            return false;
        }

        kind = record.kind;
        return true;
    }

    public bool TryGetGroupFilterView(int groupId, out ULS_GroupFilterView view)
    {
        view = default;
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record) ||
            record.kind == ULS_PassageGroupKind.Manual)
        {
            return false;
        }

        view = new ULS_GroupFilterView(record.filterUid, record.filterColor, record.filterColorSlot,
            record.filterFollowsDefault);
        return true;
    }

    internal bool IsGroupSensing(int groupId)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
        {
            return false;
        }

        return EvaluateSensing(record, Find.TickManager.TicksGame);
    }

    private static bool EvaluateSensing(ULS_AutoGroupRecord record, int tick)
    {
        if (record.disabled || record.kind == ULS_PassageGroupKind.Manual)
        {
            return false;
        }

        if (record.kind == ULS_PassageGroupKind.Door)
        {
            return record.doorSuspects.Count > 0 ||
                   (record.lastOpenReasonTick != int.MinValue &&
                    tick - record.lastOpenReasonTick < CloseDelayTicks);
        }

        return record.lastThreatTick != int.MinValue && tick - record.lastThreatTick < CloseDelayTicks;
    }

    public ULS_GroupComposition GetGroupComposition(int groupId)
    {
        if (groupId < 1)
        {
            return ULS_GroupComposition.Empty;
        }

        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp == null || !groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells) ||
            cells.Count == 0)
        {
            return ULS_GroupComposition.Empty;
        }

        if (!recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
        {
            return ULS_GroupComposition.Manual;
        }

        return ULS_GroupComposition.Auto;
    }

    internal bool AnyDoorGroup
    {
        get
        {
            foreach (ULS_AutoGroupRecord record in recordByGroupId.Values)
            {
                if (record.kind == ULS_PassageGroupKind.Door)
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal bool SetRecordKind(int groupId, ULS_AutoGroupRecord record, ULS_PassageGroupKind kind)
    {
        if (record.kind == kind)
        {
            return false;
        }

        if (record.kind == ULS_PassageGroupKind.Manual && !record.disabled)
        {
            int tick = Find.TickManager.TicksGame;
            record.doorDueTick = tick;
            record.nextCheckTick = tick;
            WakeAutoLane();
        }

        record.kind = kind;
        DoorVerdicts.MarkDoorVerdictDirty(groupId);
        return true;
    }

    public void NotifyDoorModePawnApproaching(int groupId, Building_LiftController controller, IntVec3 cell,
        Pawn pawn = null)
    {
        if (controller.LiftPhase == ULS_LiftPhase.Raised && !HoldsStructureOrItem(groupId))
        {
            return;
        }

        if (!TryRecordDoorApproach(groupId, controller, pawn))
        {
            return;
        }

        if (controller.LiftPhase != ULS_LiftPhase.Raised)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp == null)
        {
            return;
        }

        groupComp.Intents.SetWantedLiftAction(groupId, ULS_LiftActionRequest.Lower);
        groupComp.Intents.AuthorizeGroupIntent(groupId);
        groupComp.Intents.TryExecuteGroupIntent(groupId);
    }

    private bool HoldsStructureOrItem(int groupId)
    {
        if (GroupComp == null || !GroupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return false;
        }

        foreach (IntVec3 cell in cells)
        {
            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int i = 0; i < things.Count; i++)
            {
                if (ULS_LoweredContents.ClassifyLoweringCategory(things[i].def) is ULS_LoweringCategory.Structure
                    or ULS_LoweringCategory.NonEdifice or ULS_LoweringCategory.Item or ULS_LoweringCategory.Corpse)
                {
                    return true;
                }
            }
        }

        return false;
    }

    internal void NotifyDoorEntryWhileRaising(int groupId, Building_LiftController controller, IntVec3 cell,
        Pawn pawn)
    {
        if (!TryRecordDoorApproach(groupId, controller, pawn))
        {
            return;
        }

        ApplyAutoGroupIntent(groupId, cell, ULS_LiftActionRequest.Lower, default, allowSkip: false);
    }

    private bool TryRecordDoorApproach(int groupId, Building_LiftController controller, Pawn pawn)
    {
        if (!recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
        {
            return false;
        }

        if (GroupComp?.IsGroupDisabled(groupId) == true)
        {
            return false;
        }

        if (controller is { InLiftProcess: true } && controller.IsLiftFrozen)
        {
            return false;
        }

        int tick = Find.TickManager.TicksGame;
        record.lastOpenReasonTick = tick;
        WakeAutoLane();

        if (pawn is { Spawned: true })
        {
            PruneSuspects(record);
            if (!record.doorSuspects.Contains(pawn))
            {
                record.doorSuspects.Add(pawn);
            }
        }

        record.doorDueTick = tick + CloseDelayTicks;
        return true;
    }

    public void NotifyDetectRaisePathHit(int groupId)
    {
        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp == null)
        {
            return;
        }

        if (groupComp.IsGroupDisabled(groupId))
        {
            return;
        }

        if (recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
        {
            record.lastThreatTick = Find.TickManager.TicksGame;
            WakeAutoLane();
        }

        groupComp.Intents.SetWantedLiftAction(groupId, ULS_LiftActionRequest.Raise);
        groupComp.Intents.AuthorizeGroupIntent(groupId);
        groupComp.Intents.TryExecuteGroupIntent(groupId);
    }

    public void NotifyGroupCommandIssued(int groupId, int tick, ULS_LiftActionRequest action)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record) || record.props == null)
        {
            return;
        }

        if (record.kind.IsDetect())
        {
            record.nextToggleAllowedTick = tick + Math.Max(1, record.props.toggleCooldownTicks);
            return;
        }

        if (record.kind == ULS_PassageGroupKind.Manual)
        {
            return;
        }

        WakeAutoLane();
        if (action == ULS_LiftActionRequest.Lower)
        {
            record.lastOpenReasonTick = tick;
            record.doorDueTick = Math.Min(record.doorDueTick, tick + CloseDelayTicks);
            return;
        }

        if (action == ULS_LiftActionRequest.Raise)
        {
            record.lastOpenReasonTick = int.MinValue;
        }
    }

    public void NotifyDoorGroupOpened(int groupId)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record)
            || record.kind != ULS_PassageGroupKind.Door)
        {
            return;
        }

        int tick = Find.TickManager.TicksGame;
        record.lastOpenReasonTick = tick;
        record.doorDueTick = tick + CloseDelayTicks;
        WakeAutoLane();
    }

    internal void NotifyGroupLiftUnfrozen(int groupId)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record) ||
            GroupComp?.IsGroupDisabled(groupId) == true)
        {
            return;
        }

        record.lastOpenReasonTick = int.MinValue;
        int tick = Find.TickManager.TicksGame;
        record.doorDueTick = tick;
        record.nextCheckTick = tick;
        WakeAutoLane();
    }

    public bool TryGetToggleCooldownEnd(int groupId, int tick, out int allowedTick)
    {
        allowedTick = tick;
        if (!recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record) ||
            record.kind == ULS_PassageGroupKind.Manual || tick >= record.nextToggleAllowedTick)
        {
            return false;
        }

        allowedTick = record.nextToggleAllowedTick;
        return true;
    }

    public void WakeDoorGroup(int groupId)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record) ||
            record.kind != ULS_PassageGroupKind.Door)
        {
            return;
        }

        if (GroupComp?.IsGroupDisabled(groupId) == true)
        {
            return;
        }

        record.doorDueTick = Math.Min(record.doorDueTick, Find.TickManager.TicksGame);
        WakeAutoLane();
    }

    public void NotifyGroupDisabledChanged(int groupId, bool disabled)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
        {
            return;
        }

        record.disabled = disabled;
        WakeAutoLane();
        PassageFacts.PublishPassageFacts(groupId,
            notifyPassageChanged: record.kind == ULS_PassageGroupKind.Door);

        if (disabled)
        {
            record.doorDueTick = int.MaxValue;
            record.nextCheckTick = int.MaxValue;
            return;
        }

        int tick = Find.TickManager.TicksGame;
        record.doorDueTick = tick;
        record.nextCheckTick = tick;
    }

    internal void RescheduleDetectChecks(int interval)
    {
        int due = Find.TickManager.TicksGame + interval;
        foreach (ULS_AutoGroupRecord record in recordByGroupId.Values)
        {
            if (record.kind.IsDetect() && record.nextCheckTick != int.MaxValue)
            {
                record.nextCheckTick = due;
            }
        }

        WakeAutoLane();
    }

    internal void NotifyMemberPowerChanged(int groupId)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
        {
            return;
        }

        bool powered = AllMembersPowered(groupId);
        if (powered == record.allMembersPowered)
        {
            return;
        }

        record.allMembersPowered = powered;
        PassageFacts.PublishPassageFacts(groupId, notifyPassageChanged: true);
    }

    private bool AllMembersPowered(int groupId)
    {
        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp == null || !groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return true;
        }

        foreach (IntVec3 cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController member) &&
                !member.LiftPowerSupplied)
            {
                return false;
            }
        }

        return true;
    }

    public void NotifyAutoGroupsDirty()
    {
        autoGroupsDirty = true;
    }

    public void NotifyGroupMembershipChanged(int groupId)
    {
        if (groupId < 1 || map == null)
        {
            return;
        }

        autoGroupsDirty = true;
        if (!TryBuildGroupRecord(groupId, Find.TickManager.TicksGame, out _) &&
            recordByGroupId.Remove(groupId))
        {
            PassageFacts.PublishPassageFacts(groupId, notifyPassageChanged: true);
            GroupComp?.NotifyGroupLookChanged(groupId);
        }
    }

    internal void DiscardGroupRecord(int groupId)
    {
        recordByGroupId.Remove(groupId);
        PassageFacts.PublishPassageFacts(groupId, notifyPassageChanged: false);
    }

    public override void FinalizeInit()
    {
        base.FinalizeInit();
        GroupComp?.ConvertLegacyGroupsOnLoad();
        int tick = Find.TickManager.TicksGame;
        lastSlowBeatTick = tick;
        RefreshAutoGroups(tick);
    }

    public override void MapComponentTick()
    {
        base.MapComponentTick();

        if (map == null)
        {
            return;
        }

        TickAutoGroups();
        Portals.TickPortalTemperature();
        ULS_AutoGroupPathing.FlushDirtyRegions(map);
    }

    private void TickAutoGroups()
    {
        int tick = Find.TickManager.TicksGame;


        if (autoGroupsDirty || tick - lastSlowBeatTick >= 250)
        {
            lastSlowBeatTick = tick;
            RefreshAutoGroups(tick);
            GroupComp?.DiscardGroupKeyedStateNotInIndex(reportFound: true);
        }

        bool gateOpen = autoLaneDirty || tick >= autoLaneMinWake;
        if (!gateOpen)
        {
            return;
        }

        for (int i = 0; i < autoGroupIds.Count; i++)
        {
            int groupId = autoGroupIds[i];
            if (!recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
            {
                continue;
            }

            if (record.kind == ULS_PassageGroupKind.Door && record.doorDueTick == int.MaxValue &&
                tick < record.doorDueTick && !record.lastSensing && !EvaluateSensing(record, tick))
            {
                continue;
            }

            TryProcessAutoGroup(groupId, tick, record);
            RefreshSensingGlow(groupId);
        }

        SettleAutoLane(tick);
    }

    private void WakeAutoLane()
    {
        autoLaneDirty = true;
    }

    private void SettleAutoLane(int tick)
    {
        int minWake = int.MaxValue;
        for (int i = 0; i < autoGroupIds.Count; i++)
        {
            if (!recordByGroupId.TryGetValue(autoGroupIds[i], out ULS_AutoGroupRecord record))
            {
                continue;
            }

            minWake = Math.Min(minWake, record.kind.IsDetect() ? record.nextCheckTick : record.doorDueTick);
            int sightingTick = record.kind.IsDetect() ? record.lastThreatTick : record.lastOpenReasonTick;
            if (sightingTick != int.MinValue)
            {
                long windowEnd = (long)sightingTick + CloseDelayTicks;
                if (windowEnd > tick && windowEnd < minWake)
                {
                    minWake = (int)windowEnd;
                }
            }
        }

        autoLaneMinWake = minWake;
        autoLaneDirty = false;
    }

    private void RefreshSensingGlow(int groupId)
    {
        if (!recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
        {
            return;
        }

        bool sensing = EvaluateSensing(record, Find.TickManager.TicksGame);
        if (sensing == record.lastSensing)
        {
            return;
        }

        record.lastSensing = sensing;
        if (GroupComp != null && GroupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            foreach (IntVec3 cell in cells)
            {
                map.mapDrawer.MapMeshDirty(cell, ULS_MapMeshFlagDefOf.ULS_ControllerGlow, regenAdjacentCells: false,
                    regenAdjacentSections: false);
            }
        }
    }

    private const int MixedGroupErrorKeyBase = 0x55534800;

    private bool TryBuildGroupRecord(int groupId, int tick, out ULS_AutoGroupRecord record)
    {
        record = null;
        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp == null || !groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells) ||
            cells.Count == 0)
        {
            return false;
        }

        Building_LiftController representative = null;
        CompProperties_ULS_AutoGroupMarker props = null;
        int autoCount = 0;
        int manualCount = 0;

        foreach (IntVec3 cell in cells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController member))
            {
                continue;
            }

            ULS_AutoGroupMarker marker = member.GetComp<ULS_AutoGroupMarker>();
            if (marker == null)
            {
                manualCount++;
                continue;
            }

            autoCount++;

            if (representative == null || member.thingIDNumber < representative.thingIDNumber)
            {
                representative = member;
                props = marker.Props;
            }
        }

        if (autoCount == 0 || props == null)
        {
            return false;
        }

        if (manualCount > 0)
        {
            ULS_LogText.ReportOnce("ULS_Log_Error_Gameplay_AutoGroup_MixedGroup", MixedGroupErrorKeyBase + groupId, groupId, autoCount,
                manualCount);
            return false;
        }

        bool isNewRecord = !recordByGroupId.ContainsKey(groupId);
        ULS_PassageGroupKind previousKind = ULS_PassageGroupKind.Manual;
        bool previousPowered = true;
        if (!isNewRecord)
        {
            previousKind = recordByGroupId[groupId].kind;
            previousPowered = recordByGroupId[groupId].allMembersPowered;
        }

        if (!recordByGroupId.TryGetValue(groupId, out record))
        {
            int phase = groupId % 30;
            record = new ULS_AutoGroupRecord
            {
                nextCheckTick = tick + phase,

                doorDueTick = tick + phase
            };
            recordByGroupId.Add(groupId, record);
        }

        WakeAutoLane();
        record.representative = representative;
        record.props = props;
        record.allMembersPowered = AllMembersPowered(groupId);
        record.disabled = groupComp.IsGroupDisabled(groupId);
        bool kindChanged = SetRecordKind(groupId, record, Config.GetGroupMode(groupId));
        if (isNewRecord && !kindChanged)
        {
            DoorVerdicts.MarkDoorVerdictDirty(groupId);
        }

        bool filterChanged = Config.ApplyRecordFilter(groupId, record);

        PassageFacts.PublishPassageFacts(groupId,
            notifyPassageChanged: isNewRecord || previousKind != record.kind ||
                                  previousPowered != record.allMembersPowered || filterChanged);

        if (isNewRecord || previousKind != record.kind || filterChanged)
        {
            groupComp.NotifyGroupLookChanged(groupId);
        }

        return true;
    }

    private void RefreshAutoGroups(int tick)
    {
        autoGroupsDirty = false;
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

        try
        {
            groupComp.GetAllGroupIds(allGroupIds);

            foreach (var groupId in allGroupIds)
            {
                if (groupId < 1)
                {
                    continue;
                }

                if (!TryBuildGroupRecord(groupId, tick, out ULS_AutoGroupRecord record))
                {
                    continue;
                }

                aliveAutoGroups.Add(groupId);
                autoGroupIds.Add(groupId);
            }


            PruneKeysNotIn(recordByGroupId, aliveAutoGroups,
                t =>
                {
                    PassageFacts.PublishPassageFacts(t, notifyPassageChanged: true);
                    GroupComp?.NotifyGroupLookChanged(t);
                });
        }
        finally
        {
            allGroupIds.Clear();
            SimplePool<List<int>>.Return(allGroupIds);
            aliveAutoGroups.Clear();
            SimplePool<HashSet<int>>.Return(aliveAutoGroups);
        }

    }

    private static void PruneKeysNotIn<TValue>(Dictionary<int, TValue> dict, HashSet<int> alive,
        Action<int> onRemoved = null)
    {
        if (dict == null)
        {
            return;
        }

        List<int> toRemove = SimplePool<List<int>>.Get();
        toRemove.Clear();
        try
        {
            foreach (var kv in dict)
            {
                if (!alive.Contains(kv.Key))
                {
                    toRemove.Add(kv.Key);
                }
            }

            foreach (var t in toRemove)
            {
                dict.Remove(t);
                onRemoved?.Invoke(t);
            }
        }
        finally
        {
            toRemove.Clear();
            SimplePool<List<int>>.Return(toRemove);
        }
    }

    private ULS_AutoGroupShape InspectShape(ULS_ReadOnlyListView<IntVec3> groupCells)
    {
        using var pooled = new PooledList<IntVec3>(out var rootCells);
        GroupComp.Commands.CollectUniqueRootCells(groupCells, rootCells);

        int notRaisedRoots = 0;
        int raisedRoots = 0;
        foreach (IntVec3 rootCell in rootCells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, rootCell, out Building_LiftController rootController))
            {
                continue;
            }

            if (rootController.LiftPhase != ULS_LiftPhase.Raised)
            {
                notRaisedRoots++;
            }
            else
            {
                raisedRoots++;
            }
        }

        return new ULS_AutoGroupShape(notRaisedRoots, raisedRoots);
    }

    internal void ReevaluateGroupNow(int groupId)
    {
        if (map == null)
        {
            return;
        }

        if (recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
        {
            record.lastOpenReasonTick = int.MinValue;
            PruneSuspectsByFilter(groupId, record);
            WakeAutoLane();
        }

        ForceProcessAutoGroup(groupId);
    }

    private void PruneSuspectsByFilter(int groupId, ULS_AutoGroupRecord record)
    {
        List<Pawn> suspects = record.doorSuspects;
        if (suspects.Count == 0)
        {
            return;
        }

        Building_LiftController member = null;
        if (GroupComp != null && GroupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells) &&
            cells is { Count: > 0 })
        {
            ULS_Utility.TryGetControllerAt(map, cells[0], out member);
        }

        suspects.RemoveAll(p => p is not { Spawned: true } ||
                                !ULS_PassageRules.TryPawnMatchesGroupFilter(member, p));
    }

    public void ForceProcessAutoGroup(int groupId)
    {
        if (groupId < 1 || map == null)
        {
            return;
        }

        int tick = Find.TickManager.TicksGame;
        if (recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
        {
            record.nextToggleAllowedTick = tick;
            TryProcessAutoGroup(groupId, tick, record, forceProcess: true);
            WakeAutoLane();
        }
    }

    private void TryProcessAutoGroup(int groupId, int tick, ULS_AutoGroupRecord record, bool forceProcess = false)
    {
        if (record.kind == ULS_PassageGroupKind.Manual)
        {
            record.doorDueTick = int.MaxValue;
            record.nextCheckTick = int.MaxValue;
            return;
        }

        if (GroupComp?.IsGroupDisabled(groupId) == true)
        {
            return;
        }

        bool due = record.kind.IsDetect()
            ? tick >= record.nextCheckTick
            : tick >= record.doorDueTick;
        if (!forceProcess && !due)
        {
            return;
        }

        if (GroupComp?.LiftRuns.IsGroupLiftFrozen(groupId) == true)
        {
            record.doorDueTick = int.MaxValue;
            record.nextCheckTick = int.MaxValue;
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp == null ||
            !groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> groupCells) ||
            groupCells.Count == 0)
        {
            return;
        }

        Building_LiftController controller = record.representative;
        if (controller is not { Spawned: true })
        {
            return;
        }

        IntVec3 controllerCell = controller.Position;
        CompProperties_ULS_AutoGroupMarker props = record.props;
        ULS_PawnFilterRule rule = record.filterRule;

        ULS_AutoGroupShape shape = InspectShape(groupCells);

        if (record.kind.IsDetect())
        {
            record.doorDueTick = int.MaxValue;
            TryProcessDetectGroup(record, groupId, tick, ReadAutoGroupIntervalTicks(), rule, controllerCell, shape,
                raiseOnTarget: record.kind == ULS_PassageGroupKind.DetectRaise);
            return;
        }

        TryProcessDoorGroup(record, groupId, tick, groupCells, controllerCell, forceProcess, shape);
    }

    private static int ReadAutoGroupIntervalTicks()
    {
        return ULS_AutoGroupUtility.ReadAutoGroupIntervalTicks();
    }

    private void TryProcessDetectGroup(ULS_AutoGroupRecord record, int groupId, int tick, int interval,
        ULS_PawnFilterRule rule, IntVec3 controllerCell, ULS_AutoGroupShape shape, bool raiseOnTarget)
    {
        EnsureScanCells(record, groupId);
        bool hasTarget = false;
        int cellCount = record.scanCells.Count;
        int pawnCount = map.mapPawns.AllPawnsSpawnedCount;

        if (pawnCount <= cellCount && record.scanCellsSet != null)
        {
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            foreach (var p in pawns)
            {
                if (p is { Spawned: true } && record.scanCellsSet.Contains(p.Position))
                {
                    if (rule.Matches(p))
                    {
                        hasTarget = true;
                        break;
                    }
                }
            }
        }
        else
        {
            foreach (var cell in record.scanCells)
            {
                if (!cell.InBounds(map))
                {
                    continue;
                }

                List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
                foreach (var t in things)
                {
                    if (t is Pawn pawn && rule.Matches(pawn))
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
            record.lastThreatTick = tick;
        }

        bool targetActive = hasTarget ||
                            (record.lastThreatTick != int.MinValue &&
                             tick - record.lastThreatTick < CloseDelayTicks);
        bool raiseWanted = targetActive == raiseOnTarget;

        ApplyAutoGroupIntent(groupId, controllerCell,
            raiseWanted ? ULS_LiftActionRequest.Raise : ULS_LiftActionRequest.Lower, shape: shape);

        record.nextCheckTick = tick + interval;
    }

    private void TryProcessDoorGroup(ULS_AutoGroupRecord record, int groupId, int tick, ULS_ReadOnlyListView<IntVec3> groupCells,
        IntVec3 controllerCell, bool forceProcess, ULS_AutoGroupShape shape)
    {
        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp == null)
        {
            return;
        }

        bool baselinePass = !record.doorBaselineDecided;
        record.doorBaselineDecided = true;
        if (!forceProcess && !baselinePass &&
            groupComp.Intents.GetAuthorizedLiftAction(groupId) == ULS_LiftActionRequest.None &&
            shape.RestingClosed)
        {
            RosterStillOnCells(record.doorSuspects, groupCells);
            EnterDoorDeepSleep(record);
            return;
        }

        if (!forceProcess && groupComp.LiftRuns.HasActiveLiftInGroup(groupId, ULS_LiftActionRequest.Lower))
        {
            record.doorDueTick = tick + CloseDelayTicks;
            return;
        }

        bool rosterKeepsOpen = RosterStillOnCells(record.doorSuspects, groupCells);
        if (rosterKeepsOpen)
        {
            record.lastOpenReasonTick = tick;
        }

        bool keepOpen = rosterKeepsOpen;
        if (record.lastOpenReasonTick != int.MinValue &&
            tick - record.lastOpenReasonTick < CloseDelayTicks)
        {
            keepOpen = true;
        }

        if (keepOpen && shape.RestingClosed && !groupComp.LiftRuns.HasActiveLiftInGroup(groupId) && !HoldsStructureOrItem(groupId))
        {
            keepOpen = false;
            record.doorSuspects.Clear();
        }

        ApplyAutoGroupIntent(groupId, controllerCell,
            keepOpen ? ULS_LiftActionRequest.Lower : ULS_LiftActionRequest.Raise, shape,
            allowSkip: !forceProcess);

        int alarmBase = record.lastOpenReasonTick == int.MinValue ? tick : record.lastOpenReasonTick;
        record.doorDueTick = keepOpen ? alarmBase + CloseDelayTicks
            : tick + ULS_AutoGroupUtility.ExecutorRetryIntervalTicks;
    }

    private static void EnterDoorDeepSleep(ULS_AutoGroupRecord record)
    {
        record.doorDueTick = int.MaxValue;
    }

    private static bool RosterStillOnCells(List<Pawn> suspects, ULS_ReadOnlyListView<IntVec3> cells)
    {
        bool any = false;
        int w = 0;
        for (int i = 0; i < suspects.Count; i++)
        {
            Pawn p = suspects[i];
            if (p is not { Spawned: true })
            {
                continue;
            }

            CellRect occupied = p.OccupiedRect();
            IntVec3 entering = p.pather is { Moving: true } pather ? pather.nextCell : IntVec3.Invalid;
            bool onCell = false;
            for (int j = 0; j < cells.Count; j++)
            {
                if (occupied.Contains(cells[j]) || cells[j] == entering)
                {
                    onCell = true;
                    break;
                }
            }

            if (!onCell)
            {
                continue;
            }

            suspects[w] = p;
            w++;
            any = true;
        }

        if (w < suspects.Count)
        {
            suspects.RemoveRange(w, suspects.Count - w);
        }

        return any;
    }

    private static void PruneSuspects(ULS_AutoGroupRecord record)
    {
        List<Pawn> suspects = record.doorSuspects;
        if (suspects.Count == 0)
        {
            return;
        }

        int w = 0;
        for (int i = 0; i < suspects.Count; i++)
        {
            Pawn p = suspects[i];
            if (p is { Spawned: true })
            {
                suspects[w++] = p;
            }
        }

        if (w < suspects.Count)
        {
            suspects.RemoveRange(w, suspects.Count - w);
        }
    }

    private void ApplyAutoGroupIntent(int groupId, IntVec3 controllerCell,
        ULS_LiftActionRequest wanted, ULS_AutoGroupShape shape, bool allowSkip = true)
    {
        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp == null)
        {
            return;
        }

        bool onTarget = !groupComp.LiftRuns.HasActiveLiftInGroup(groupId) &&
                        (wanted == ULS_LiftActionRequest.Lower ? shape.AllLowered : shape.AllRaised);
        if (allowSkip && onTarget && groupComp.Intents.IsIntentQuiescent(groupId))
        {
            return;
        }

        if (wanted == ULS_LiftActionRequest.Lower)
        {
            groupComp.Intents.SetWantedLiftAction(groupId, ULS_LiftActionRequest.Lower);
        }
        else
        {
            groupComp.Intents.SetWantedLiftAction(groupId, ULS_LiftActionRequest.Raise);
        }

        groupComp.Intents.AuthorizeGroupIntent(groupId);
        groupComp.Intents.TryExecuteGroupIntent(groupId);
    }

    internal bool TryGetDetectScanCells(int groupId, out List<IntVec3> scanCells,
        out ULS_OverlayDraw.ScanBandCache scanBand, out CellRect scanBounds)
    {
        scanCells = null;
        scanBand = null;
        scanBounds = CellRect.Empty;
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record) ||
            !record.kind.IsDetect())
        {
            return false;
        }

        EnsureScanCells(record, groupId);
        scanCells = record.scanCells;
        scanBand = record.scanBand;
        scanBounds = record.scanBounds;
        return scanCells.Count > 0;
    }

    private void EnsureScanCells(ULS_AutoGroupRecord record, int groupId)
    {
        int membershipRevision = GroupComp.GetMembershipRevision(groupId);
        if (record.scanCells != null && record.membershipRevision == membershipRevision)
        {
            return;
        }

        record.membershipRevision = membershipRevision;
        record.scanBand.Invalidate();
        record.scanCells ??= new List<IntVec3>();
        record.scanCellsSet ??= new HashSet<IntVec3>();
        record.scanCells.Clear();
        record.scanCellsSet.Clear();
        record.scanBounds = CellRect.Empty;
        if (record.props == null || !GroupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> groupCells))
        {
            return;
        }

        foreach (IntVec3 center in groupCells)
        {
            foreach (IntVec3 cell in ULS_AutoGroupUtility.ScanSquare(map, center, record.props.maxRadius))
            {
                if (record.scanCellsSet.Add(cell))
                {
                    record.scanCells.Add(cell);
                }
            }
        }

        if (record.scanCells.Count > 0)
        {
            record.scanBounds = CellRect.FromCellList(record.scanCells);
        }
    }
}
