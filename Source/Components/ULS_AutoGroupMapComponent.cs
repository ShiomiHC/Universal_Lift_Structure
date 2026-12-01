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
    public readonly ULS_PawnFilterRule rule;
    public readonly Color color;
    public readonly int colorSlot;
    public readonly bool followsDefault;

    public ULS_GroupFilterView(string uid, ULS_PawnFilterRule rule, Color color, int colorSlot, bool followsDefault)
    {
        this.uid = uid;
        this.rule = rule;
        this.color = color;
        this.colorSlot = colorSlot;
        this.followsDefault = followsDefault;
    }
}

public partial class ULS_AutoGroupMapComponent : MapComponent
{
    private class AutoGroupRecord
    {
        public ULS_PassageGroupKind kind = ULS_PassageGroupKind.Door;

        public CompProperties_ULS_AutoGroupMarker props;

        public int closeDelayTicks = 1;

        public string filterUid;
        public ULS_PawnFilterRule filterRule;
        public Color filterColor;
        public int filterColorSlot;
        public bool filterFollowsDefault;

        public Building_LiftController representative;

        public bool allMembersPowered = true;

        public bool disabled;

        public int membershipRevision;

        public List<IntVec3> scanCells;

        public HashSet<IntVec3> scanCellsSet;

        public CellRect scanBounds = CellRect.Empty;

        public readonly ULS_OverlayDraw.ScanBandCache scanBand = new();

        public int lastOpenReasonTick = int.MinValue;

        public int lastThreatTick = int.MinValue;

        public int nextToggleAllowedTick;

        public int nextCheckTick;

        public int doorDueTick = int.MaxValue;

        public bool doorBaselineDecided;

        public readonly List<Pawn> doorSuspects = new();

        public bool lastSensing;
    }

    private Dictionary<int, string> pawnFilterUidByGroupId = new();

    private Dictionary<int, ULS_PassageGroupKind> groupModeByGroupId = new();

    private readonly List<int> autoGroupIds = new();
    private bool autoGroupsDirty = true;

    private int lastSlowBeatTick = int.MinValue;

    private bool autoLaneDirty = true;
    private int autoLaneMinWake = int.MinValue;

    internal static bool autoLaneShadowCheck;
    internal int autoLaneShadowChecks;
    internal int autoLaneShadowMismatches;

    private readonly Dictionary<int, AutoGroupRecord> recordByGroupId = new();

    private sealed class GroupPassageFacts
    {
        public readonly ULS_PassageGroupKind kind;
        public readonly bool disabled;
        public readonly bool allMembersPowered;
        public readonly ULS_PawnFilterRule rule;

        public GroupPassageFacts(ULS_PassageGroupKind kind, bool disabled, bool allMembersPowered,
            ULS_PawnFilterRule rule)
        {
            this.kind = kind;
            this.disabled = disabled;
            this.allMembersPowered = allMembersPowered;
            this.rule = rule;
        }
    }

    private GroupPassageFacts[] passageFactsByGroupId = new GroupPassageFacts[1001];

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

        if (Scribe.mode == LoadSaveMode.Saving)
        {
            PruneConfigNotInIndex();
        }

        List<int> filterKeys = null;
        List<string> filterValues = null;
        Scribe_Collections.Look(ref pawnFilterUidByGroupId, "pawnFilterUidByGroupId", LookMode.Value, LookMode.Value,
            ref filterKeys, ref filterValues);

        List<int> modeKeys = null;
        List<ULS_PassageGroupKind> modeValues = null;
        Scribe_Collections.Look(ref groupModeByGroupId, "groupModeByGroupId", LookMode.Value, LookMode.Value,
            ref modeKeys, ref modeValues);

        if (Scribe.mode is LoadSaveMode.LoadingVars)
        {
            LoadLegacyKeys();
        }

        if (Scribe.mode is LoadSaveMode.PostLoadInit)
        {
            pawnFilterUidByGroupId ??= new();
            groupModeByGroupId ??= new();
            DropUnconfigurableModes();
        }
    }


    public bool TryGetGroupKind(int groupId, out ULS_PassageGroupKind kind)
    {
        kind = ULS_PassageGroupKind.Manual;
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            return false;
        }

        kind = record.kind;
        return true;
    }

    public ULS_GroupPassageState GetGroupPassageState(int groupId)
    {
        GroupPassageFacts facts = PassageFactsOf(groupId);
        if (facts == null)
        {
            return ULS_GroupPassageState.Manual;
        }

        bool doorOperable = facts.kind == ULS_PassageGroupKind.Door &&
                            !facts.disabled &&
                            facts.allMembersPowered;
        return new ULS_GroupPassageState(facts.kind, doorOperable);
    }

    public bool TryGetPassageRule(int groupId, out ULS_PawnFilterRule rule)
    {
        GroupPassageFacts facts = PassageFactsOf(groupId);
        rule = facts?.rule ?? default;
        return facts != null;
    }

    private GroupPassageFacts PassageFactsOf(int groupId)
    {
        GroupPassageFacts[] table = passageFactsByGroupId;
        return groupId >= 1 && groupId < table.Length ? table[groupId] : null;
    }

    private void PublishPassageFacts(int groupId, bool notifyPassageChanged)
    {
        WritePassageFacts(groupId);
        if (notifyPassageChanged)
        {
            ULS_AutoGroupPathing.NotifyPassageChanged(map, groupId);
        }
    }

    private void WritePassageFacts(int groupId)
    {
        if (groupId < 1)
        {
            return;
        }

        GroupPassageFacts next = null;
        if (recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            GroupPassageFacts current = PassageFactsOf(groupId);
            if (current != null &&
                current.kind == record.kind &&
                current.disabled == record.disabled &&
                current.allMembersPowered == record.allMembersPowered &&
                current.rule.Equals(record.filterRule))
            {
                return;
            }

            next = new GroupPassageFacts(record.kind, record.disabled, record.allMembersPowered, record.filterRule);
        }

        if (groupId >= passageFactsByGroupId.Length)
        {
            if (next == null)
            {
                return;
            }

            if (groupId > ULS_ControllerGroupMapComponent.MaxGroupId)
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_AutoGroup_GroupIdAboveMax", groupId,
                    ULS_ControllerGroupMapComponent.MaxGroupId, map);
                return;
            }

            int grownLength = Math.Min(Math.Max(groupId + 1, passageFactsByGroupId.Length * 2),
                ULS_ControllerGroupMapComponent.MaxGroupId + 1);
            GroupPassageFacts[] grown = new GroupPassageFacts[grownLength];
            Array.Copy(passageFactsByGroupId, grown, passageFactsByGroupId.Length);
            passageFactsByGroupId = grown;
        }

        passageFactsByGroupId[groupId] = next;
    }

    public bool TryGetGroupProps(int groupId, out CompProperties_ULS_AutoGroupMarker props)
    {
        props = null;
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            return false;
        }

        props = record.props;
        return props != null;
    }

    public bool TryGetGroupFilterView(int groupId, out ULS_GroupFilterView view)
    {
        view = default;
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            return false;
        }

        view = new ULS_GroupFilterView(record.filterUid, record.filterRule, record.filterColor,
            record.filterColorSlot, record.filterFollowsDefault);
        return true;
    }

    internal bool IsGroupSensing(int groupId)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            return false;
        }

        return EvaluateSensing(record, Find.TickManager.TicksGame);
    }

    private static bool EvaluateSensing(AutoGroupRecord record, int tick)
    {
        if (record.disabled)
        {
            return false;
        }

        if (record.kind == ULS_PassageGroupKind.Door)
        {
            return record.doorSuspects.Count > 0 ||
                   (record.lastOpenReasonTick != int.MinValue &&
                    tick - record.lastOpenReasonTick < record.closeDelayTicks);
        }

        return record.lastThreatTick != int.MinValue && tick - record.lastThreatTick < record.closeDelayTicks;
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

        if (!recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            return ULS_GroupComposition.Manual;
        }

        return ULS_GroupComposition.Auto;
    }

    internal bool TryGetConfiguredPawnFilter(int groupId, out string uid)
    {
        uid = null;
        return groupId >= 1 && pawnFilterUidByGroupId != null && pawnFilterUidByGroupId.TryGetValue(groupId, out uid);
    }

    public void SetGroupPawnFilter(int groupId, string uid)
    {
        if (groupId < 1)
        {
            return;
        }

        WriteGroupPawnFilter(groupId, uid);
        ReevaluateGroupNow(groupId);
    }

    internal void ForgetPawnFilter(string uid)
    {
        if (pawnFilterUidByGroupId == null)
        {
            return;
        }

        foreach (int groupId in pawnFilterUidByGroupId.Where(e => e.Value == uid).Select(e => e.Key).ToList())
        {
            SetGroupPawnFilter(groupId, null);
        }
    }

    internal void ApplyTransferredConfig(int groupId, ULS_PassageGroupKind mode, string pawnFilterUid)
    {
        if (groupId < 1)
        {
            return;
        }

        WriteGroupMode(groupId, mode);
        WriteGroupPawnFilter(groupId, pawnFilterUid);
    }

    private void WriteGroupPawnFilter(int groupId, string uid)
    {
        if (uid != null && ULS_PawnFilters.Resolve(uid) == null)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_AutoGroup_FilterNotFound", uid));
        }

        pawnFilterUidByGroupId ??= new();
        if (uid == null)
        {
            pawnFilterUidByGroupId.Remove(groupId);
        }
        else
        {
            pawnFilterUidByGroupId[groupId] = uid;
        }

        if (recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            ApplyRecordFilter(groupId, record);
        }

        PublishPassageFacts(groupId, notifyPassageChanged: true);
        GroupComp?.NotifyGroupLookChanged(groupId);
    }

    private bool ApplyRecordFilter(int groupId, AutoGroupRecord record)
    {
        ULS_PawnFilter filter = null;
        bool followsDefault = true;
        if (pawnFilterUidByGroupId != null && pawnFilterUidByGroupId.TryGetValue(groupId, out string chosen))
        {
            followsDefault = false;
            filter = ULS_PawnFilters.Resolve(chosen);
            if (filter == null)
            {
                ULS_LogText.ReportOnce("ULS_Log_Warning_Gameplay_AutoGroup_ChosenFilterNotFound", MissingFilterErrorKeyBase + groupId,
                    groupId, chosen, map);
                followsDefault = true;
            }
        }

        if (filter == null)
        {
            string defaultUid = ULS_PawnFilters.DefaultUidFor(record.kind);
            filter = ULS_PawnFilters.Resolve(defaultUid) ??
                     throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_PawnFilter_DefaultNotInLibrary", defaultUid));
        }

        bool changed = record.filterUid != filter.uid || !record.filterRule.Equals(filter.rule) ||
                       record.filterColor != filter.color || record.filterFollowsDefault != followsDefault;
        record.filterUid = filter.uid;
        record.filterRule = filter.rule;
        record.filterColor = filter.color;
        record.filterColorSlot = ULS_TargetColors.SlotOf(filter.color);
        record.filterFollowsDefault = followsDefault;
        return changed;
    }

    private const int MissingFilterErrorKeyBase = 0x55534600;

    internal void NotifyPawnFiltersChanged()
    {
        using var pooled = new PooledList<int>(out var changedGroups);
        foreach (KeyValuePair<int, AutoGroupRecord> entry in recordByGroupId)
        {
            if (ApplyRecordFilter(entry.Key, entry.Value))
            {
                changedGroups.Add(entry.Key);
            }
        }

        foreach (int groupId in changedGroups)
        {
            PublishPassageFacts(groupId, notifyPassageChanged: true);
            GroupComp?.NotifyGroupLookChanged(groupId);
            ReevaluateGroupNow(groupId);
        }
    }

    internal int CountGroupsUsingPawnFilter(string uid)
    {
        int count = 0;
        foreach (AutoGroupRecord record in recordByGroupId.Values)
        {
            if (record.filterUid == uid)
            {
                count++;
            }
        }

        return count;
    }

    internal void CollectExplicitPawnFilterUids(HashSet<string> into)
    {
        if (pawnFilterUidByGroupId == null)
        {
            return;
        }

        foreach (string uid in pawnFilterUidByGroupId.Values)
        {
            into.Add(uid);
        }
    }

    internal bool AnyDoorGroup
    {
        get
        {
            foreach (AutoGroupRecord record in recordByGroupId.Values)
            {
                if (record.kind == ULS_PassageGroupKind.Door)
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal void CopyPortalCells(List<IntVec3> cells, bool open)
    {
        cells.Clear();
        using var pooled = new PooledList<IntVec3>(out var groupCells);
        foreach (KeyValuePair<int, AutoGroupRecord> entry in recordByGroupId)
        {
            if (entry.Value.kind == ULS_PassageGroupKind.Door)
            {
                GroupComp.CopyGroupControllerCells(entry.Key, groupCells);
                AddPortals(groupCells, cells, open);
            }
        }

        foreach (ULS_GroupLiftRun run in GroupComp.InFlightLiftRuns)
        {
            if (TryGetGroupKind(run.groupId, out ULS_PassageGroupKind kind) && kind == ULS_PassageGroupKind.Door)
            {
                continue;
            }

            GroupComp.CopyGroupControllerCells(run.groupId, groupCells);
            AddPortals(groupCells, cells, open);
        }
    }

    private void AddPortals(List<IntVec3> from, List<IntVec3> into, bool open)
    {
        for (int i = 0; i < from.Count; i++)
        {
            if (open)
            {
                Building_LiftController controller = GroupComp.PassageControllerAt(from[i]);
                if (controller == null || (!controller.InLiftProcess && !controller.PassageHasLowered))
                {
                    continue;
                }
            }

            ULS_CellPassage passage = ULS_PassageRules.Evaluate(map, from[i]);
            if (passage.Portal && passage.PhysicallyOpen == open && !ULS_PassageRules.VanillaDoorOwnsCell(map, from[i]))
            {
                into.Add(from[i]);
            }
        }
    }

    internal int DoorRosterCountForGuard(int groupId)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            return -1;
        }

        int alive = 0;
        for (int i = 0; i < record.doorSuspects.Count; i++)
        {
            if (record.doorSuspects[i] is { Spawned: true, Dead: false })
            {
                alive++;
            }
        }

        return alive;
    }

    internal ULS_PassageGroupKind GetGroupMode(int groupId)
    {
        if (groupId < 1 || groupModeByGroupId is null)
        {
            return ULS_PassageGroupKind.Door;
        }

        return groupModeByGroupId.TryGetValue(groupId, out ULS_PassageGroupKind kind) ? kind : ULS_PassageGroupKind.Door;
    }

    public void SetGroupMode(int groupId, ULS_PassageGroupKind kind)
    {
        if (groupId < 1)
        {
            return;
        }

        WriteGroupMode(groupId, kind);
        ReevaluateGroupNow(groupId);
    }

    private void WriteGroupMode(int groupId, ULS_PassageGroupKind kind)
    {
        if (!kind.IsConfigurableMode())
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_AutoGroup_ModeNotConfigurable"));
        }

        groupModeByGroupId ??= new();
        groupModeByGroupId[groupId] = kind;

        bool filterChanged = false;
        if (recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            record.kind = kind;
            filterChanged = ApplyRecordFilter(groupId, record);
        }

        PublishPassageFacts(groupId, notifyPassageChanged: true);
        if (filterChanged)
        {
            GroupComp?.NotifyGroupLookChanged(groupId);
        }
    }

    private void DropUnconfigurableModes()
    {
        using var pooled = new PooledList<int>(out var corrupt);
        foreach (KeyValuePair<int, ULS_PassageGroupKind> entry in groupModeByGroupId)
        {
            if (!entry.Value.IsConfigurableMode())
            {
                corrupt.Add(entry.Key);
            }
        }

        foreach (int groupId in corrupt)
        {
            ULS_LogText.Report("ULS_Log_Error_Save_AutoGroup_CorruptModeEntry", groupId, groupModeByGroupId[groupId], map);
            groupModeByGroupId.Remove(groupId);
        }
    }

    internal void WriteTransferCrateFor(Building_LiftController member)
    {
        int groupId = member?.ControllerGroupId ?? 0;
        ULS_AutoGroupTransferCrate crate = ULS_AutoGroupTransferCrate.Crate;
        if (groupId < 1 || crate == null)
        {
            return;
        }

        ULS_PassageGroupKind mode = groupModeByGroupId != null &&
                            groupModeByGroupId.TryGetValue(groupId, out ULS_PassageGroupKind configured)
            ? configured
            : ULS_PassageGroupKind.Door;

        string pawnFilterUid = pawnFilterUidByGroupId != null &&
                               pawnFilterUidByGroupId.TryGetValue(groupId, out string chosen)
            ? chosen
            : null;
        bool disabled = GroupComp?.IsGroupDisabled(groupId) == true;
        crate.Put(member.thingIDNumber, mode, pawnFilterUid, disabled);
    }

    public void NotifyDoorModePawnApproaching(int groupId, Building_LiftController controller, IntVec3 cell,
        Pawn pawn = null)
    {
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

        groupComp.SetWantedLiftAction(groupId, ULS_LiftActionRequest.Lower);
        groupComp.AuthorizeGroupIntent(groupId);
        groupComp.TryExecuteGroupIntent(groupId);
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
        if (!recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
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

        record.doorDueTick = tick + record.closeDelayTicks;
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

        if (recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            record.lastThreatTick = Find.TickManager.TicksGame;
            WakeAutoLane();
        }

        groupComp.SetWantedLiftAction(groupId, ULS_LiftActionRequest.Raise);
        groupComp.AuthorizeGroupIntent(groupId);
        groupComp.TryExecuteGroupIntent(groupId);
    }

    public bool IsGroupToggleAllowed(int groupId, int tick)
    {
        return !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record) ||
               tick >= record.nextToggleAllowedTick;
    }

    public void NotifyGroupCommandIssued(int groupId, int tick, ULS_LiftActionRequest action)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record) || record.props == null)
        {
            return;
        }

        if (record.kind.IsDetect())
        {
            record.nextToggleAllowedTick = tick + Math.Max(1, record.props.toggleCooldownTicks);
            return;
        }

        WakeAutoLane();
        if (action == ULS_LiftActionRequest.Lower)
        {
            record.lastOpenReasonTick = tick;
            record.doorDueTick = Math.Min(record.doorDueTick, tick + record.closeDelayTicks);
            return;
        }

        if (action == ULS_LiftActionRequest.Raise)
        {
            record.lastOpenReasonTick = int.MinValue;
        }
    }

    public void NotifyDoorGroupOpened(int groupId)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record)
            || record.kind != ULS_PassageGroupKind.Door)
        {
            return;
        }

        int tick = Find.TickManager.TicksGame;
        record.lastOpenReasonTick = tick;
        record.doorDueTick = tick + record.closeDelayTicks;
        WakeAutoLane();
    }

    internal void NotifyGroupLiftUnfrozen(int groupId)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record) ||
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
        if (!recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record) ||
            tick >= record.nextToggleAllowedTick)
        {
            return false;
        }

        allowedTick = record.nextToggleAllowedTick;
        return true;
    }

    public bool TryMarkGroupSeen(int groupId)
    {
        return TrySetGroupLastSeen(groupId, Find.TickManager.TicksGame);
    }

    public bool TrySetGroupLastSeen(int groupId, int tick)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            return false;
        }

        record.lastOpenReasonTick = tick;
        record.lastThreatTick = tick;
        WakeAutoLane();
        return true;
    }

    public void WakeDoorGroup(int groupId)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record) ||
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

    internal bool TryGetGroupDoorDueTick(int groupId, out int dueTick)
    {
        dueTick = int.MaxValue;
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            return false;
        }

        dueTick = record.doorDueTick;
        return true;
    }

    public void NotifyGroupDisabledChanged(int groupId, bool disabled)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            return;
        }

        record.disabled = disabled;
        WakeAutoLane();
        PublishPassageFacts(groupId,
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

    internal void NotifyMemberPowerChanged(int groupId)
    {
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            return;
        }

        bool powered = AllMembersPowered(groupId);
        if (powered == record.allMembersPowered)
        {
            return;
        }

        record.allMembersPowered = powered;
        PublishPassageFacts(groupId, notifyPassageChanged: true);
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
            PublishPassageFacts(groupId, notifyPassageChanged: true);
            GroupComp?.NotifyGroupLookChanged(groupId);
        }
    }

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

        pawnFilterUidByGroupId?.Remove(groupId);
        groupModeByGroupId?.Remove(groupId);
        recordByGroupId.Remove(groupId);
        PublishPassageFacts(groupId, notifyPassageChanged: false);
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
        TickPortalTemperature();
        ULS_AutoGroupPathing.FlushDirtyRegions(map);
    }

    private void TickAutoGroups()
    {
        int tick = Find.TickManager.TicksGame;


        if (autoGroupsDirty || tick - lastSlowBeatTick >= 250)
        {
            lastSlowBeatTick = tick;
            RefreshAutoGroups(tick);
        }

        bool gateOpen = autoLaneDirty || tick >= autoLaneMinWake;
        if (autoLaneShadowCheck && !gateOpen)
        {
            ShadowCheckAutoLane(tick);
        }

        if (!gateOpen)
        {
            return;
        }

        for (int i = 0; i < autoGroupIds.Count; i++)
        {
            int groupId = autoGroupIds[i];
            if (!recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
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
            if (!recordByGroupId.TryGetValue(autoGroupIds[i], out AutoGroupRecord record))
            {
                continue;
            }

            minWake = Math.Min(minWake, record.kind.IsDetect() ? record.nextCheckTick : record.doorDueTick);
            int sightingTick = record.kind.IsDetect() ? record.lastThreatTick : record.lastOpenReasonTick;
            if (sightingTick != int.MinValue)
            {
                long windowEnd = (long)sightingTick + record.closeDelayTicks;
                if (windowEnd > tick && windowEnd < minWake)
                {
                    minWake = (int)windowEnd;
                }
            }
        }

        autoLaneMinWake = minWake;
        autoLaneDirty = false;
    }

    private void ShadowCheckAutoLane(int tick)
    {
        autoLaneShadowChecks++;
        int missed = 0;
        int firstGroupId = -1;
        for (int i = 0; i < autoGroupIds.Count; i++)
        {
            int groupId = autoGroupIds[i];
            if (!recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
            {
                continue;
            }

            bool due = record.kind.IsDetect() ? tick >= record.nextCheckTick : tick >= record.doorDueTick;
            bool processes = due && GroupComp?.IsGroupDisabled(groupId) != true;
            if (processes || EvaluateSensing(record, tick) != record.lastSensing)
            {
                missed++;
                if (firstGroupId < 0)
                {
                    firstGroupId = groupId;
                }
            }
        }

        if (missed > 0)
        {
            autoLaneShadowMismatches++;
            ULS_LogText.Report("ULS_Log_Error_Internal_AutoGroup_LaneMissedWake", missed, firstGroupId, tick, autoLaneMinWake);
        }
    }

    private void RefreshSensingGlow(int groupId)
    {
        if (!recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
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

    private bool TryBuildGroupRecord(int groupId, int tick, out AutoGroupRecord record)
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
            record = new AutoGroupRecord
            {
                nextCheckTick = tick + phase,

                doorDueTick = tick + phase
            };
            recordByGroupId.Add(groupId, record);
        }

        WakeAutoLane();
        record.representative = representative;
        record.props = props;
        record.closeDelayTicks = Math.Max(1, props.closeDelayTicks);
        record.allMembersPowered = AllMembersPowered(groupId);
        record.disabled = groupComp.IsGroupDisabled(groupId);
        record.kind = GetGroupMode(groupId);
        bool filterChanged = ApplyRecordFilter(groupId, record);

        PublishPassageFacts(groupId,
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

                if (!TryBuildGroupRecord(groupId, tick, out AutoGroupRecord record))
                {
                    continue;
                }

                aliveAutoGroups.Add(groupId);
                autoGroupIds.Add(groupId);
            }


            PruneKeysNotIn(recordByGroupId, aliveAutoGroups,
                t =>
                {
                    PublishPassageFacts(t, notifyPassageChanged: true);
                    GroupComp?.NotifyGroupLookChanged(t);
                });
            PruneKeysNotIn(pawnFilterUidByGroupId, aliveIndexedGroups);
            PruneKeysNotIn(groupModeByGroupId, aliveIndexedGroups);
        }
        finally
        {
            allGroupIds.Clear();
            SimplePool<List<int>>.Return(allGroupIds);
            aliveAutoGroups.Clear();
            SimplePool<HashSet<int>>.Return(aliveAutoGroups);

            aliveIndexedGroups.Clear();
            SimplePool<HashSet<int>>.Return(aliveIndexedGroups);
        }

    }

    private void PruneConfigNotInIndex()
    {
        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (groupComp == null)
        {
            return;
        }

        List<int> allGroupIds = SimplePool<List<int>>.Get();
        allGroupIds.Clear();
        HashSet<int> aliveIndexedGroups = SimplePool<HashSet<int>>.Get();
        aliveIndexedGroups.Clear();
        try
        {
            groupComp.GetAllGroupIds(allGroupIds);
            aliveIndexedGroups.UnionWith(allGroupIds);
            PruneKeysNotIn(pawnFilterUidByGroupId, aliveIndexedGroups);
            PruneKeysNotIn(groupModeByGroupId, aliveIndexedGroups);
        }
        finally
        {
            allGroupIds.Clear();
            SimplePool<List<int>>.Return(allGroupIds);
            aliveIndexedGroups.Clear();
            SimplePool<HashSet<int>>.Return(aliveIndexedGroups);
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
        GroupComp.CollectUniqueRootCells(groupCells, rootCells);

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

    private void ReevaluateGroupNow(int groupId)
    {
        if (map == null)
        {
            return;
        }

        if (recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            record.lastOpenReasonTick = int.MinValue;
            PruneSuspectsByFilter(groupId, record);
            WakeAutoLane();
        }

        ForceProcessAutoGroup(groupId);
    }

    private void PruneSuspectsByFilter(int groupId, AutoGroupRecord record)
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
        if (recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record))
        {
            record.nextToggleAllowedTick = tick;
            TryProcessAutoGroup(groupId, tick, record, forceProcess: true);
            WakeAutoLane();
        }
    }

    private void TryProcessAutoGroup(int groupId, int tick, AutoGroupRecord record, bool forceProcess = false)
    {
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

        if (GroupComp?.IsGroupLiftFrozen(groupId) == true)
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

    private void TryProcessDetectGroup(AutoGroupRecord record, int groupId, int tick, int interval,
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
                             tick - record.lastThreatTick < record.closeDelayTicks);
        bool raiseWanted = targetActive == raiseOnTarget;

        ApplyAutoGroupIntent(groupId, controllerCell,
            raiseWanted ? ULS_LiftActionRequest.Raise : ULS_LiftActionRequest.Lower, shape: shape);

        record.nextCheckTick = tick + interval;
    }

    private void TryProcessDoorGroup(AutoGroupRecord record, int groupId, int tick, ULS_ReadOnlyListView<IntVec3> groupCells,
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
            groupComp.GetAuthorizedLiftAction(groupId) == ULS_LiftActionRequest.None &&
            shape.RestingClosed)
        {
            RosterStillOnCells(record.doorSuspects, groupCells);
            EnterDoorDeepSleep(record);
            return;
        }

        if (!forceProcess && groupComp.HasActiveLiftInGroup(groupId, ULS_LiftActionRequest.Lower))
        {
            record.doorDueTick = tick + record.closeDelayTicks;
            return;
        }

        bool rosterKeepsOpen = RosterStillOnCells(record.doorSuspects, groupCells);
        if (rosterKeepsOpen)
        {
            record.lastOpenReasonTick = tick;
        }

        bool keepOpen = rosterKeepsOpen;
        if (record.lastOpenReasonTick != int.MinValue &&
            tick - record.lastOpenReasonTick < record.closeDelayTicks)
        {
            keepOpen = true;
        }

        ApplyAutoGroupIntent(groupId, controllerCell,
            keepOpen ? ULS_LiftActionRequest.Lower : ULS_LiftActionRequest.Raise, shape,
            allowSkip: !forceProcess);

        int alarmBase = record.lastOpenReasonTick == int.MinValue ? tick : record.lastOpenReasonTick;
        record.doorDueTick = keepOpen ? alarmBase + record.closeDelayTicks
            : tick + ULS_AutoGroupUtility.ExecutorRetryIntervalTicks;
    }

    private static void EnterDoorDeepSleep(AutoGroupRecord record)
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
            bool onCell = false;
            for (int j = 0; j < cells.Count; j++)
            {
                if (occupied.Contains(cells[j]))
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

    private static void PruneSuspects(AutoGroupRecord record)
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

        bool onTarget = !groupComp.HasActiveLiftInGroup(groupId) &&
                        (wanted == ULS_LiftActionRequest.Lower ? shape.AllLowered : shape.AllRaised);
        if (allowSkip && onTarget && groupComp.IsIntentQuiescent(groupId))
        {
            return;
        }

        if (wanted == ULS_LiftActionRequest.Lower)
        {
            groupComp.SetWantedLiftAction(groupId, ULS_LiftActionRequest.Lower);
        }
        else
        {
            groupComp.SetWantedLiftAction(groupId, ULS_LiftActionRequest.Raise);
        }

        groupComp.AuthorizeGroupIntent(groupId);
        groupComp.TryExecuteGroupIntent(groupId);
    }

    public bool TryGetDetectScanCells(int groupId, out List<IntVec3> scanCells)
    {
        return TryGetDetectScanCells(groupId, out scanCells, out _, out _);
    }

    internal bool TryGetDetectScanCells(int groupId, out List<IntVec3> scanCells,
        out ULS_OverlayDraw.ScanBandCache scanBand, out CellRect scanBounds)
    {
        scanCells = null;
        scanBand = null;
        scanBounds = CellRect.Empty;
        if (groupId < 1 || !recordByGroupId.TryGetValue(groupId, out AutoGroupRecord record) ||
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

    private void EnsureScanCells(AutoGroupRecord record, int groupId)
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
