namespace Universal_Lift_Structure;

internal sealed class ULS_GroupLanding
{
    private readonly ULS_ControllerGroupMapComponent groupComp;

    internal ULS_GroupLanding(ULS_ControllerGroupMapComponent groupComp)
    {
        this.groupComp = groupComp;
    }

    internal readonly Dictionary<int, ULS_PendingLiftRun> pendingRunsByGroupId =
        new Dictionary<int, ULS_PendingLiftRun>();

    private void ClaimTransferRun(int groupId, ULS_TransferCrateRunRow row, Building_LiftController holder, IntVec3 cell)
    {
        if (groupId < 1 || row == null)
        {
            return;
        }

        if (!pendingRunsByGroupId.TryGetValue(groupId, out ULS_PendingLiftRun pending))
        {
            pending = new ULS_PendingLiftRun { progress = row.progress };
            pendingRunsByGroupId[groupId] = pending;
        }

        if (cell.IsValid && !pending.memberCells.Contains(cell))
        {
            pending.memberCells.Add(cell);
        }

        if (holder == null || row.structure is not { } structure)
        {
            return;
        }

        if (structure is { Destroyed: false, Spawned: true } && row.structureRecord != null)
        {
            row.structureRecord.expectedPosition = structure.Position;
        }

        pending.holderEntries.Add(new ULS_LiftHolderEntry
        {
            holder = holder,
            structure = structure,
            record = row.structureRecord,
        });
    }

    internal void CompleteLanding()
    {
        SettleLanding();
        if (pendingRunsByGroupId.Count > 0)
        {
            BindPendingRuns();
        }
    }

    internal void BindPendingRuns()
    {
        using var _ = new PooledList<int>(out var groupIds);
        foreach (int groupId in pendingRunsByGroupId.Keys)
        {
            groupIds.Add(groupId);
        }

        foreach (int groupId in groupIds)
        {
            ULS_PendingLiftRun pending = pendingRunsByGroupId[groupId];
            pendingRunsByGroupId.Remove(groupId);

            if (groupComp.LiftRuns.TryGetLiftRun(groupId) != null ||
                !groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
            {
                continue;
            }

            List<Building_LiftController> holders = new List<Building_LiftController>();
            using var _2 = new PooledHashSet<Building_LiftController>(out var memberSet);
            foreach (IntVec3 cell in cells)
            {
                if (!ULS_Utility.TryGetControllerAt(groupComp.map, cell, out Building_LiftController root) ||
                    !root.HasLoweredEdifice)
                {
                    continue;
                }

                holders.Add(root);
                memberSet.Add(root);
                foreach (IntVec3 footprintCell in root.GetLoweredFootprintRect())
                {
                    if (footprintCell.InBounds(groupComp.map) &&
                        ULS_Utility.TryGetControllerAt(groupComp.map, footprintCell, out Building_LiftController member))
                    {
                        memberSet.Add(member);
                    }
                }
            }

            foreach (IntVec3 memberCell in pending.memberCells)
            {
                if (memberCell.InBounds(groupComp.map) &&
                    ULS_Utility.TryGetControllerAt(groupComp.map, memberCell,
                        out Building_LiftController member))
                {
                    memberSet.Add(member);
                }
            }

            List<Building_LiftController> members = new List<Building_LiftController>(memberSet);
            if (members.Count == 0)
            {
                ULS_LogText.Report("ULS_Log_Warning_Gameplay_LiftRun_LandingRowNoHolder", groupId);
                continue;
            }

            ULS_GroupLiftRun run = new ULS_GroupLiftRun
            {
                owner = groupComp,
                groupId = groupId,
                anchorTick = Find.TickManager.TicksGame,
            };
            ULS_LiftRunStore.ApplyRunProgress(run, pending.progress);
            run.holders.AddRange(holders);
            run.members.AddRange(members);

            groupComp.LiftRuns.RestoreRunStructures(run, pending.holderEntries, reanchorMultiCell: true, warnDropped: false);

            groupComp.LiftDriver.ApplyRunRate(run);
            run.SyncExposure(run.anchorTick, null, null);
            run.retryExposed = true;
            run.reconcileLanding = true;
            groupComp.RenderView.MarkInFlightPending(run);
            groupComp.LiftRuns.liftRunsByGroupId[groupId] = run;
            groupComp.RenderView.NotifyLiftRunChanged(run);
            groupComp.LiftDriver.AttachMemberViews(run);
            groupComp.NotifyLiftPhysicalChanged(groupId);
            groupComp.RenderView.DirtyRunPresentation(run);
        }
    }

    internal void RemapIncomingGroupIds(IReadOnlyList<Building_LiftController> incoming)
    {
        if (!groupComp.indexBuilt && !groupComp.rebuildInProgress)
        {
            groupComp.EnsureIndex();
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
                if (groupComp.controllerCellsByGroupId.ContainsKey(originalGroupId))
                {
                    landedGroupId = groupComp.AllocateFreeGroupId(reserved);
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
    internal readonly HashSet<int> landingConfigGroupIds = new();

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
                !crate.Consume(controller.thingIDNumber, out var row))
            {
                continue;
            }

            groupComp.AutoComp?.Config.ApplyTransferredConfig(groupId, row.mode, row.pawnFilterUid);
            if (row.trayOrder != null) groupComp.trayOrderByGroupId[groupId] = row.trayOrder;
            if (row.trayNames != null) groupComp.trayNamesByGroupId[groupId] = row.trayNames;
            landingConfigGroupIds.Add(groupId);
            if (row.disabled)
            {
                groupComp.disabledGroupIds ??= new();
                groupComp.disabledGroupIds.Add(groupId);
            }
        }
    }

    internal void SettleLanding()
    {
        if (landingIncoming.Count == 0 && landingConfigGroupIds.Count == 0)
        {
            return;
        }

        foreach (int groupId in landingConfigGroupIds)
        {
            if (!groupComp.controllerCellsByGroupId.ContainsKey(groupId))
            {
                ULS_LogText.Report("ULS_Log_Error_Save_GroupMap_LandingConfigNoMember", groupComp.map, groupId);
                groupComp.DiscardGroupKeyedState(groupId);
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

            if (!controller.Spawned || controller.Map != groupComp.map)
            {
                ULS_LogText.Report("ULS_Log_Error_Save_GroupMap_LandingRunRowDropped", groupComp.map, controller);
                continue;
            }

            ClaimTransferRun(controller.ControllerGroupId, row, controller, controller.Position);
        }

        landingIncoming.Clear();
    }
}
