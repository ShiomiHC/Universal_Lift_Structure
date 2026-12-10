namespace Universal_Lift_Structure;

internal enum ULS_GroupPendingState
{
    NotPending,
    Awaiting,
    Blocked
}

internal sealed class ULS_GroupLiftIntents
{
    private readonly ULS_ControllerGroupMapComponent owner;

    internal ULS_GroupLiftIntents(ULS_ControllerGroupMapComponent owner)
    {
        this.owner = owner;
    }

    private Dictionary<int, ULS_LiftActionRequest> wantedLiftActionByGroupId = new();

    private Dictionary<int, ULS_LiftActionRequest> authorizedLiftActionByGroupId = new();

    private Dictionary<int, IntVec3> intentIssuerCellByGroupId = new();

    internal void ExposeData()
    {
        List<int> wantedKeys = null;
        List<ULS_LiftActionRequest> wantedValues = null;
        Scribe_Collections.Look(ref wantedLiftActionByGroupId, "wantedLiftActionByGroupId",
            LookMode.Value, LookMode.Value, ref wantedKeys, ref wantedValues);

        List<int> authorizedKeys = null;
        List<ULS_LiftActionRequest> authorizedValues = null;
        Scribe_Collections.Look(ref authorizedLiftActionByGroupId, "authorizedLiftActionByGroupId",
            LookMode.Value, LookMode.Value, ref authorizedKeys, ref authorizedValues);

        List<int> issuerKeys = null;
        List<IntVec3> issuerValues = null;
        Scribe_Collections.Look(ref intentIssuerCellByGroupId, "intentIssuerCellByGroupId",
            LookMode.Value, LookMode.Value, ref issuerKeys, ref issuerValues);

        if (Scribe.mode is LoadSaveMode.PostLoadInit)
        {
            wantedLiftActionByGroupId ??= new();
            authorizedLiftActionByGroupId ??= new();
            intentIssuerCellByGroupId ??= new();
        }
    }

    internal void ApplyGroupKeyedRows(ULS_GroupKeyedOp op, int from, int to, HashSet<int> keys)
    {
        if (op == ULS_GroupKeyedOp.Discard && from >= 1)
        {
            DiscardGroupIntent(from);
            return;
        }

        ULS_ControllerGroupMapComponent.ApplyRow(op, wantedLiftActionByGroupId, from, to, keys);
        ULS_ControllerGroupMapComponent.ApplyRow(op, authorizedLiftActionByGroupId, from, to, keys);
        ULS_ControllerGroupMapComponent.ApplyRow(op, intentIssuerCellByGroupId, from, to, keys);
    }

    internal void CollectWantedGroupIds(List<int> into)
    {
        if (wantedLiftActionByGroupId != null)
        {
            into.AddRange(wantedLiftActionByGroupId.Keys);
        }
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

        owner.AutoComp?.WakeDoorGroup(groupId);

        if (previous != action)
        {
            MarkIntentChanged(groupId);
        }

        ConsumeIfSettled(groupId);
    }

    internal bool IsGroupAwaitingOperator(int groupId)
    {
        return GetGroupPendingState(groupId, out _) == ULS_GroupPendingState.Awaiting;
    }

    internal bool HasPendingIntent(int groupId)
    {
        if (groupId < 1 || owner.IsGroupDisabled(groupId) ||
            !owner.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells) || cells is not { Count: > 0 })
        {
            return false;
        }

        ULS_LiftActionRequest wanted = GetWantedLiftAction(groupId);
        if (wanted == ULS_LiftActionRequest.None ||
            wanted == GetAuthorizedLiftAction(groupId))
        {
            return false;
        }

        return !owner.LiftRuns.HasActiveLiftInGroup(groupId, wanted) && !ComputeGroupAligned(groupId, wanted);
    }

    internal ULS_GroupPendingState GetGroupPendingState(int groupId, out ULS_GroupLiftVerdict verdict)
    {
        verdict = null;
        if (!HasPendingIntent(groupId))
        {
            return ULS_GroupPendingState.NotPending;
        }

        verdict = owner.Commands.EvaluateCommand(groupId, GetWantedLiftAction(groupId));
        if (verdict.ok)
        {
            return ULS_GroupPendingState.Awaiting;
        }

        return ULS_GroupPendingState.Blocked;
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

    internal void AlignIntentToActiveRun(int groupId)
    {
        DiscardGroupIntent(groupId);
        ULS_LiftActionRequest running = owner.LiftRuns.HasActiveLiftInGroup(groupId, ULS_LiftActionRequest.Raise)
            ? ULS_LiftActionRequest.Raise
            : owner.LiftRuns.HasActiveLiftInGroup(groupId, ULS_LiftActionRequest.Lower)
                ? ULS_LiftActionRequest.Lower
                : ULS_LiftActionRequest.None;
        if (running != ULS_LiftActionRequest.None)
        {
            SetWantedLiftAction(groupId, running);
            AuthorizeGroupIntent(groupId);
        }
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

    internal void NotifyPhysicalChanged(int groupId)
    {
        if (groupId < 1 || !HasIntentOrRuntime(groupId))
        {
            return;
        }

        GroupIntentRuntime runtime = GetOrCreateIntentRuntime(groupId);
        runtime.alignedDirty = true;
        runtime.executePending = true;
        WakeIntentLane();
        ConsumeIfSettled(groupId);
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
        if (!owner.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells) || cells.Count == 0)
        {
            return true;
        }

        if (owner.LiftRuns.HasActiveLiftInGroup(groupId))
        {
            return false;
        }

        foreach (IntVec3 cell in cells)
        {
            if (!ULS_Utility.TryGetControllerAt(owner.map, cell, out Building_LiftController controller))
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
        if (!owner.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return false;
        }

        foreach (IntVec3 cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(owner.map, cell, out _))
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

        ULS_GroupLiftVerdict inFlightVerdict = owner.Commands.EvaluateCommand(groupId, authorized);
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

        ULS_AutoGroupMapComponent autoGroupComp = owner.AutoComp;
        bool isAutoGroup = autoGroupComp != null && autoGroupComp.TryGetGroupKind(groupId, out _);
        if (isAutoGroup && autoGroupComp.TryGetToggleCooldownEnd(groupId, now, out int cooldownEnd))
        {
            runtime.nextRetryTick = cooldownEnd;
            return false;
        }

        bool accepted = authorized == ULS_LiftActionRequest.Raise
            ? owner.Commands.TryRaiseGroupWithVerdict(groupId, showMessage, out rejectVerdict)
            : owner.Commands.TryLowerGroupWithVerdict(groupId, showMessage, out rejectVerdict);

        if (isAutoGroup && (accepted || authorized == ULS_LiftActionRequest.Lower))
        {
            autoGroupComp.NotifyGroupCommandIssued(groupId, now, authorized);
        }

        if (isAutoGroup && authorized == ULS_LiftActionRequest.Lower && rejectVerdict != null)
        {
            autoGroupComp.DoorVerdicts.NotifyDoorLowerRejected(groupId);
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

        if (owner.LiftRuns.HasActiveLiftInGroup(groupId))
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

    internal void TickGroupIntents()
    {
        int now = Find.TickManager.TicksGame;

        bool gateOpen = intentLane.IsOpen(intentRuntimeByGroupId.Count, now);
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

        intentLane.Settle(minWake);

        foreach (int groupId in dueGroupIds)
        {
            ExecuteGroupIntentInternal(groupId, showMessage: false, out _);
        }
    }

    internal void RestoreAuthorizedGroupIntents()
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
}
