namespace Universal_Lift_Structure;

internal sealed partial class ULS_AutoGroupConfig
{
    private readonly ULS_AutoGroupMapComponent autoComp;

    internal ULS_AutoGroupConfig(ULS_AutoGroupMapComponent autoComp)
    {
        this.autoComp = autoComp;
    }

    private Dictionary<int, string> pawnFilterUidByGroupId = new();

    private Dictionary<int, ULS_PassageGroupKind> groupModeByGroupId = new();

    internal void ExposeData()
    {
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

    public void SetGroupPawnFilter(int groupId, string uid)
    {
        if (groupId < 1)
        {
            return;
        }

        WriteGroupPawnFilter(groupId, uid);
        autoComp.ReevaluateGroupNow(groupId);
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

        if (autoComp.recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
        {
            ApplyRecordFilter(groupId, record, out bool colorChanged);
            NotifyFilterChanged(groupId, colorChanged);
        }

        autoComp.PassageFacts.PublishPassageFacts(groupId, notifyPassageChanged: true);
    }

    private void NotifyFilterChanged(int groupId, bool colorChanged)
    {
        if (colorChanged)
        {
            autoComp.GroupComp?.NotifyGroupLookChanged(groupId, ULS_LookEvent.Color);
        }
        else
        {
            autoComp.GroupComp?.InvalidateGroupVerdicts(groupId);
        }
    }

    internal bool ApplyRecordFilter(int groupId, ULS_AutoGroupRecord record, out bool colorChanged)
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
                    autoComp.map, groupId, chosen);
                followsDefault = true;
            }
        }

        if (filter == null && record.kind != ULS_PassageGroupKind.Manual)
        {
            string defaultUid = ULS_PawnFilters.DefaultUidFor(record.kind);
            filter = ULS_PawnFilters.Resolve(defaultUid) ??
                     throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_PawnFilter_DefaultNotInLibrary", defaultUid));
        }

        ULS_PawnFilterRule rule = filter?.rule ?? default;
        Color color = filter?.color ?? default;
        int slot = filter == null ? -1 : ULS_TargetColors.SlotOf(color);
        colorChanged = record.filterColor != color || record.filterColorSlot != slot;
        bool changed = record.filterUid != filter?.uid || !record.filterRule.Equals(rule) ||
                       colorChanged || record.filterFollowsDefault != followsDefault;
        record.filterUid = filter?.uid;
        record.filterRule = rule;
        record.filterColor = color;
        record.filterColorSlot = slot;
        record.filterFollowsDefault = followsDefault;
        return changed;
    }

    private const int MissingFilterErrorKeyBase = 0x55534600;

    internal void NotifyPawnFiltersChanged()
    {
        using var pooled = new PooledList<(int, bool)>(out var changedGroups);
        foreach (KeyValuePair<int, ULS_AutoGroupRecord> entry in autoComp.recordByGroupId)
        {
            if (ApplyRecordFilter(entry.Key, entry.Value, out bool colorChanged))
            {
                changedGroups.Add((entry.Key, colorChanged));
            }
        }

        foreach ((int groupId, bool colorChanged) in changedGroups)
        {
            autoComp.PassageFacts.PublishPassageFacts(groupId, notifyPassageChanged: true);
            NotifyFilterChanged(groupId, colorChanged);
            autoComp.ReevaluateGroupNow(groupId);
        }
    }

    internal int CountGroupsUsingPawnFilter(string uid)
    {
        int count = 0;
        foreach (ULS_AutoGroupRecord record in autoComp.recordByGroupId.Values)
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

        bool manualToggled = autoComp.TryGetGroupKind(groupId, out ULS_PassageGroupKind previous) &&
                             (previous == ULS_PassageGroupKind.Manual) != (kind == ULS_PassageGroupKind.Manual);
        WriteGroupMode(groupId, kind);
        if (manualToggled)
        {
            autoComp.GroupComp?.Intents.AlignIntentToActiveRun(groupId);
        }

        autoComp.ReevaluateGroupNow(groupId);
    }

    private void WriteGroupMode(int groupId, ULS_PassageGroupKind kind)
    {
        if (!kind.IsConfigurableMode())
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_AutoGroup_ModeNotConfigurable"));
        }

        groupModeByGroupId ??= new();
        groupModeByGroupId[groupId] = kind;

        bool lookChanged = false;
        bool colorChanged = false;
        if (autoComp.recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
        {
            bool wasManual = record.kind == ULS_PassageGroupKind.Manual;
            autoComp.SetRecordKind(groupId, record, kind);
            ApplyRecordFilter(groupId, record, out colorChanged);
            lookChanged = wasManual != (kind == ULS_PassageGroupKind.Manual);
        }

        autoComp.PassageFacts.PublishPassageFacts(groupId, notifyPassageChanged: true);
        if (lookChanged)
        {
            autoComp.GroupComp?.NotifyGroupLookChanged(groupId);
        }
        else
        {
            NotifyFilterChanged(groupId, colorChanged);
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
            ULS_LogText.Report("ULS_Log_Error_Save_AutoGroup_CorruptModeEntry", autoComp.map, groupId, groupModeByGroupId[groupId]);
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
        bool disabled = autoComp.GroupComp?.IsGroupDisabled(groupId) == true;
        crate.Put(member.thingIDNumber, new ULS_TransferCrateRow(mode, pawnFilterUid, disabled)
        {
            trayOrder = autoComp.GroupComp?.trayOrderByGroupId.GetValueOrDefault(groupId)?.Copy(),
            trayNames = autoComp.GroupComp?.trayNamesByGroupId.GetValueOrDefault(groupId)?.Copy()
        });
    }

    internal void ApplyGroupKeyedRows(ULS_GroupKeyedOp op, int from, int to, HashSet<int> keys)
    {
        ULS_ControllerGroupMapComponent.ApplyRow(op, pawnFilterUidByGroupId, from, to, keys);
        ULS_ControllerGroupMapComponent.ApplyRow(op, groupModeByGroupId, from, to, keys);
    }
}
