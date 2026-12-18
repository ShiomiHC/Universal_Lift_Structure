namespace Universal_Lift_Structure;

internal enum ULS_TraySwitchRequestResult
{
    Rejected,
    NoChange,
    Revoked,
    Accepted
}

internal sealed partial class ULS_GroupLiftIntents
{
    private Dictionary<int, int> wantedTrayByGroupId = new();
    private HashSet<int> trayAuthorizedGroupIds = new();
    private Dictionary<int, int> traySwitchDueTickByGroupId = new();

    private readonly Dictionary<int, int> traySwitchDurationByGroupId = new();

    internal float TraySwitchProgress(int groupId, int trayCount)
    {
        if (!traySwitchDueTickByGroupId.TryGetValue(groupId, out int due)) return 0f;
        int remaining = due - Find.TickManager.TicksGame;
        if (!traySwitchDurationByGroupId.TryGetValue(groupId, out int duration))
            duration = Math.Max(remaining, trayCount * UniversalLiftStructureMod.Settings.traySwitchTicksPerTray);
        return duration == 0 ? 0f : Math.Clamp(1f - (float)remaining / duration, 0f, 1f);
    }

    internal bool TryGetTraySwitch(int groupId, out int targetTray, out bool authorized, out int dueTick)
    {
        authorized = trayAuthorizedGroupIds.Contains(groupId);
        dueTick = traySwitchDueTickByGroupId.GetValueOrDefault(groupId, -1);
        return wantedTrayByGroupId.TryGetValue(groupId, out targetTray);
    }

    internal bool IsTraySwitching(int groupId) => traySwitchDueTickByGroupId.ContainsKey(groupId);
    internal bool ShowTrayWarning(int groupId) => traySwitchDueTickByGroupId.TryGetValue(groupId, out int due) &&
        due > Find.TickManager.TicksGame;
    internal bool AnyTraySwitching => traySwitchDueTickByGroupId.Count != 0;
    internal bool HasPendingTraySwitch(int groupId) => wantedTrayByGroupId.ContainsKey(groupId) &&
        !trayAuthorizedGroupIds.Contains(groupId);

    internal ULS_TraySwitchRequestResult RequestTraySwitch(int groupId, int targetTray,
        out ULS_GroupLiftVerdict rejectVerdict)
    {
        rejectVerdict = owner.Commands.EvaluateGroupIdentity(groupId);
        if (!rejectVerdict.ok)
        {
            rejectVerdict.lowering = true;
            return ULS_TraySwitchRequestResult.Rejected;
        }

        rejectVerdict = null;
        if (!ULS_GroupTrays.TryGetState(owner.map, groupId, out var state) || !state.Contains(targetTray))
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_GroupTrays_UnknownTarget", groupId, targetTray);
            return ULS_TraySwitchRequestResult.Rejected;
        }

        var verdict = owner.Commands.EvaluateSwitch(groupId, targetTray);
        if (verdict.reason is ULS_LiftRejectReason.TrayNotReady or ULS_LiftRejectReason.TrayRemoving)
        {
            rejectVerdict = verdict;
            return ULS_TraySwitchRequestResult.Rejected;
        }

        bool pending = wantedTrayByGroupId.TryGetValue(groupId, out int previous);
        if (targetTray == state.currentTray)
        {
            if (!pending)
            {
                return ULS_TraySwitchRequestResult.NoChange;
            }

            DiscardTraySwitch(groupId);
            return ULS_TraySwitchRequestResult.Revoked;
        }

        if (pending && previous == targetTray)
        {
            return ULS_TraySwitchRequestResult.Accepted;
        }

        wantedTrayByGroupId[groupId] = targetTray;
        if (GetWantedLiftAction(groupId) == ULS_LiftActionRequest.None)
        {
            bool raise = owner.LiftRuns.HasActiveLiftInGroup(groupId, ULS_LiftActionRequest.Raise) ||
                         ComputeGroupAligned(groupId, ULS_LiftActionRequest.Raise);
            SetWantedLiftAction(groupId, raise ? ULS_LiftActionRequest.Raise : ULS_LiftActionRequest.Lower);
        }

        if (IsTraySwitching(groupId))
        {
            StartTraySwitchTimer(groupId, state, Find.TickManager.TicksGame);
        }

        owner.AutoComp?.WakeDoorGroup(groupId);
        MarkIntentChanged(groupId);
        owner.InvalidateGroupVerdicts(groupId);
        return ULS_TraySwitchRequestResult.Accepted;
    }

    internal void RecordTrayIssuer(int groupId, IntVec3 cell) => intentIssuerCellByGroupId[groupId] = cell;

    internal void AuthorizeTraySwitch(int groupId)
    {
        if (wantedTrayByGroupId.ContainsKey(groupId))
        {
            trayAuthorizedGroupIds.Add(groupId);
        }

        AuthorizeGroupIntent(groupId);
    }

    private void ClearTrayRows(int groupId)
    {
        wantedTrayByGroupId.Remove(groupId);
        trayAuthorizedGroupIds.Remove(groupId);
        ClearTraySwitchTimer(groupId);
    }

    internal void DiscardTraySwitch(int groupId)
    {
        if (!wantedTrayByGroupId.ContainsKey(groupId))
        {
            return;
        }

        ClearTrayRows(groupId);
        RefreshAuthorization(groupId);
        MarkIntentChanged(groupId);
        owner.InvalidateGroupVerdicts(groupId);
        if (owner.AutoComp?.TryGetGroupKind(groupId, out var kind) == true && kind != ULS_PassageGroupKind.Manual)
        {
            DiscardGroupIntent(groupId);
            owner.AutoComp.NotifyTraySwitchEnded(groupId);
        }
        else
        {
            ConsumeIfSettled(groupId);
        }
    }

    private int StartTraySwitchTimer(int groupId, ULS_GroupTrayState state, int now)
    {
        int duration = state.trayCount * UniversalLiftStructureMod.Settings.traySwitchTicksPerTray;
        bool refresh = !IsTraySwitching(groupId) || !ShowTrayWarning(groupId) || duration == 0;
        traySwitchDurationByGroupId[groupId] = duration;
        traySwitchDueTickByGroupId[groupId] = now + duration;
        if (refresh)
        {
            DirtyTrayGlow(groupId);
        }

        return now + duration;
    }

    private void ClearTraySwitchTimer(int groupId)
    {
        traySwitchDurationByGroupId.Remove(groupId);
        if (traySwitchDueTickByGroupId.Remove(groupId))
        {
            DirtyTrayGlow(groupId);
        }
    }

    private void DirtyTrayGlow(int groupId)
    {
        if (owner.controllerCellsByGroupId.TryGetValue(groupId, out var cells))
        {
            foreach (IntVec3 cell in cells)
            {
                owner.Dirty.Look(cell, ULS_LookEvent.Warning, groupId);
            }
        }
    }

    private bool? ExecuteTraySwitch(int groupId, GroupIntentRuntime runtime, int now, bool ticking,
        bool showMessage, out ULS_GroupLiftVerdict rejectVerdict)
    {
        rejectVerdict = null;
        int target = wantedTrayByGroupId[groupId];
        var verdict = owner.Commands.EvaluateSwitch(groupId, target, out var state);
        if (state?.currentTray != target)
        {
            if (verdict.reason is ULS_LiftRejectReason.TrayNotReady or ULS_LiftRejectReason.TrayRemoving)
            {
                ULS_LogText.Report(verdict.reason == ULS_LiftRejectReason.TrayRemoving
                    ? "ULS_Log_Error_Gameplay_GroupTrays_TargetRemoving"
                    : "ULS_Log_Error_Gameplay_GroupTrays_TargetIncomplete", groupId, target);
                DiscardTraySwitch(groupId);
                rejectVerdict = verdict;
                return false;
            }

            if (!verdict.settled && IsTraySwitching(groupId))
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_GroupTrays_SwitchNotLowered", groupId);
                ClearTraySwitchTimer(groupId);
            }

            if (!verdict.ok)
            {
                runtime.nextRetryTick = now + IntentRetryIntervalTicks;
                rejectVerdict = verdict;
                if (showMessage)
                {
                    owner.Commands.ReportVerdict(groupId, verdict);
                }

                owner.AutoComp?.DoorVerdicts.NotifyDoorLowerRejected(groupId);
                return false;
            }

            if (!verdict.settled)
            {
                return ExecuteDirection(groupId, runtime, now, ULS_LiftActionRequest.Lower, showMessage,
                    out rejectVerdict, verdict);
            }

            if (!traySwitchDueTickByGroupId.TryGetValue(groupId, out int due))
            {
                due = StartTraySwitchTimer(groupId, state, now);
            }

            if (!ticking || now < due)
            {
                runtime.nextRetryTick = Math.Max(now, due);
                return true;
            }

            var block = ULS_GroupTrays.Switch(owner.map, groupId, target);
            if (block != ULS_TraySwitchBlock.None)
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_GroupTrays_SwitchFailed", groupId, target, block);
                DiscardTraySwitch(groupId);
                return false;
            }
        }

        DiscardTraySwitch(groupId);
        return GetAuthorizedLiftAction(groupId) == ULS_LiftActionRequest.None ? true : null;
    }

    internal void RepairTrayRows()
    {
        foreach (var (id, target) in wantedTrayByGroupId)
        {
            if (GetWantedLiftAction(id) == ULS_LiftActionRequest.None ||
                !ULS_GroupTrays.TryGetState(owner.map, id, out var state) ||
                state.currentTray == target || state.removing.ContainsKey(target) || !state.IsReady(target))
            {
                wantedTrayByGroupId.Remove(id);
                ULS_LogText.Report("ULS_Log_Warning_Save_GroupTrays_InvalidTarget", id, target);
            }
        }

        foreach (int id in trayAuthorizedGroupIds)
        {
            if (!wantedTrayByGroupId.ContainsKey(id))
            {
                trayAuthorizedGroupIds.Remove(id);
                ULS_LogText.Report("ULS_Log_Warning_Save_GroupTrays_OrphanAuthorization", id);
            }
        }

        foreach (int id in traySwitchDueTickByGroupId.Keys)
        {
            if (!trayAuthorizedGroupIds.Contains(id))
            {
                traySwitchDurationByGroupId.Remove(id);
                traySwitchDueTickByGroupId.Remove(id);
                ULS_LogText.Report("ULS_Log_Warning_Save_GroupTrays_SwitchUnauthorized", id);
            }
        }
    }

    internal void RepairTraySwitchTimers()
    {
        foreach (int id in traySwitchDueTickByGroupId.Keys)
        {
            if (!owner.Commands.AtLoweredRest(id))
            {
                traySwitchDurationByGroupId.Remove(id);
                traySwitchDueTickByGroupId.Remove(id);
                ULS_LogText.Report("ULS_Log_Warning_Save_GroupTrays_SwitchNotLowered", id);
            }
        }
    }
}
