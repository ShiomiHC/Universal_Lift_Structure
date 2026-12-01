namespace Universal_Lift_Structure;

public partial class ULS_ControllerGroupMapComponent
{
    private bool legacyGroupsConverted;

    internal void ConvertLegacyGroupsOnLoad()
    {
        if (legacyGroupsConverted)
        {
            return;
        }

        legacyGroupsConverted = true;

        using var _ = new PooledList<Building_LiftController>(out var controllers);
        using var _1 = new PooledHashSet<int>(out var usedGroupIds);
        foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial))
        {
            if (thing is Building_LiftController { Destroyed: false } controller)
            {
                controllers.Add(controller);
                if (controller.ControllerGroupId is >= 1 and <= MaxGroupId)
                {
                    usedGroupIds.Add(controller.ControllerGroupId);
                }
            }
        }

        int nextCandidate = 1;
        bool changed = RenumberOutOfRangeGroups(controllers, usedGroupIds, ref nextCandidate);
        LowerLegacyHolderFootprints(controllers);
        changed |= SplitMixedGroups(controllers, usedGroupIds, ref nextCandidate);
        changed |= SplitDeckVariantGroups(controllers, usedGroupIds, ref nextCandidate);
        changed |= UnifyGroupRestPositions(controllers, usedGroupIds, ref nextCandidate);
        if (changed)
        {
            indexBuilt = false;
        }
    }

    private bool RenumberOutOfRangeGroups(List<Building_LiftController> controllers, HashSet<int> usedGroupIds,
        ref int nextCandidate)
    {
        ULS_AutoGroupMapComponent autoComp = AutoComp;
        Dictionary<int, int> newGroupIdByOld = new();
        bool changed = false;
        foreach (Building_LiftController controller in controllers)
        {
            int oldGroupId = controller.ControllerGroupId;
            if (oldGroupId <= MaxGroupId)
            {
                continue;
            }

            if (!newGroupIdByOld.TryGetValue(oldGroupId, out int newGroupId))
            {
                if (TryTakeFreeGroupId(usedGroupIds, ref nextCandidate, out newGroupId))
                {
                    MoveGroupKeyedState(oldGroupId, newGroupId);
                    autoComp?.MoveGroupConfig(oldGroupId, newGroupId);
                    MoveSavedLiftRun(oldGroupId, newGroupId);
                    ULS_LogText.Report("ULS_Log_Info_Gameplay_GroupMap_OutOfRangeRenumbered", oldGroupId, MaxGroupId, newGroupId, map);
                }
                else
                {
                    newGroupId = oldGroupId;
                    ULS_LogText.Report("ULS_Log_Error_Gameplay_GroupMap_OutOfRangeNoFree", oldGroupId, MaxGroupId, MaxGroupId, map);
                }

                newGroupIdByOld.Add(oldGroupId, newGroupId);
            }

            if (newGroupId != oldGroupId)
            {
                controller.ControllerGroupId = newGroupId;
                changed = true;
            }
        }

        return changed;
    }

    private bool SplitMixedGroups(List<Building_LiftController> controllers, HashSet<int> usedGroupIds,
        ref int nextCandidate)
    {
        HashSet<int> groupsWithAuto = new();
        Dictionary<int, List<Building_LiftController>> manualByGroupId = new();
        foreach (Building_LiftController controller in controllers)
        {
            int groupId = controller.ControllerGroupId;
            if (groupId < 1)
            {
                continue;
            }

            if (ULS_AutoGroupUtility.IsAutoController(controller))
            {
                groupsWithAuto.Add(groupId);
            }
            else
            {
                if (!manualByGroupId.TryGetValue(groupId, out List<Building_LiftController> manual))
                {
                    manual = new List<Building_LiftController>();
                    manualByGroupId.Add(groupId, manual);
                }

                manual.Add(controller);
            }
        }

        ULS_AutoGroupMapComponent autoComp = AutoComp;
        bool changed = false;
        foreach ((int groupId, List<Building_LiftController> manual) in manualByGroupId)
        {
            if (!groupsWithAuto.Contains(groupId))
            {
                continue;
            }

            if (!TryTakeFreeGroupId(usedGroupIds, ref nextCandidate, out int newGroupId))
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_GroupMap_MixedNoFree", groupId, MaxGroupId, map);
                continue;
            }

            CopyGroupKeyedState(groupId, newGroupId);
            autoComp?.ClearGroupConfig(newGroupId);
            SplitSavedLiftRun(groupId, newGroupId, manual);
            foreach (Building_LiftController controller in manual)
            {
                controller.ControllerGroupId = newGroupId;
            }

            ULS_LogText.Report("ULS_Log_Info_Gameplay_GroupMap_MixedSplit", groupId, manual.Count, newGroupId, map);
            changed = true;
        }

        return changed;
    }

    private bool SplitDeckVariantGroups(List<Building_LiftController> controllers, HashSet<int> usedGroupIds,
        ref int nextCandidate)
    {
        HashSet<int> groupsWithLand = new();
        Dictionary<int, List<Building_LiftController>> waterByGroupId = new();
        foreach (Building_LiftController controller in controllers)
        {
            int groupId = controller.ControllerGroupId;
            if (groupId < 1)
            {
                continue;
            }

            if (!Comp_ULS_ControllerDeck.IsWaterVariant(controller))
            {
                groupsWithLand.Add(groupId);
                continue;
            }

            if (!waterByGroupId.TryGetValue(groupId, out List<Building_LiftController> water))
            {
                water = new List<Building_LiftController>();
                waterByGroupId.Add(groupId, water);
            }

            water.Add(controller);
        }

        ULS_AutoGroupMapComponent autoComp = AutoComp;
        bool changed = false;
        foreach ((int groupId, List<Building_LiftController> water) in waterByGroupId)
        {
            if (!groupsWithLand.Contains(groupId))
            {
                continue;
            }

            if (!TryTakeFreeGroupId(usedGroupIds, ref nextCandidate, out int newGroupId))
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_GroupMap_DeckMixedNoFree", groupId, MaxGroupId, map);
                continue;
            }

            CopyGroupKeyedState(groupId, newGroupId);
            autoComp?.CopyGroupConfig(groupId, newGroupId);
            SplitSavedLiftRun(groupId, newGroupId, water);
            foreach (Building_LiftController controller in water)
            {
                controller.ControllerGroupId = newGroupId;
            }

            ULS_LogText.Report("ULS_Log_Info_Gameplay_GroupMap_DeckMixedSplit", groupId, water.Count, newGroupId, map);
            changed = true;
        }

        return changed;
    }

    private void LowerLegacyHolderFootprints(List<Building_LiftController> controllers)
    {
        foreach (Building_LiftController holder in controllers)
        {
            if (holder.LegacyMultiCellRecord is not { } record)
            {
                continue;
            }

            foreach (IntVec3 cell in ULS_LoweredPlacement.FootprintAt(record.thing, holder.Position, record.rotation))
            {
                if (cell.InBounds(map) &&
                    ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
                {
                    controller.SetRestPosition(ULS_RestPosition.Lowered);
                }
            }
        }
    }

    private bool UnifyGroupRestPositions(List<Building_LiftController> controllers, HashSet<int> usedGroupIds,
        ref int nextCandidate)
    {
        Dictionary<int, List<Building_LiftController>> membersByGroupId = new();
        foreach (Building_LiftController controller in controllers)
        {
            int groupId = controller.ControllerGroupId;
            if (groupId < 1)
            {
                continue;
            }

            if (!membersByGroupId.TryGetValue(groupId, out List<Building_LiftController> members))
            {
                members = new List<Building_LiftController>();
                membersByGroupId.Add(groupId, members);
            }

            members.Add(controller);
        }

        ULS_AutoGroupMapComponent autoComp = AutoComp;
        bool changed = false;
        foreach ((int groupId, List<Building_LiftController> members) in membersByGroupId)
        {
            if (HasSavedLiftRun(groupId) ||
                members.Any(m => m.LegacyMirrorState != ULS_LegacyLiftProcessState.None) ||
                !members.Any(m => m.RestPosition == ULS_RestPosition.Lowered))
            {
                continue;
            }

            List<Building_LiftController> bearing = null;
            int lowered = 0;
            foreach (Building_LiftController member in members)
            {
                if (member.RestPosition == ULS_RestPosition.Lowered)
                {
                    continue;
                }

                if (map.edificeGrid[member.Position] != null)
                {
                    (bearing ??= new List<Building_LiftController>()).Add(member);
                    continue;
                }

                member.SetRestPosition(ULS_RestPosition.Lowered);
                member.TryGetComp<Comp_ULS_ControllerDeck>()?.SyncToLoweredState(map);
                ULS_AutoGroupPathing.DirtyPathingForController(map, member);
                lowered++;
            }

            if (lowered > 0)
            {
                ULS_LogText.Report("ULS_Log_Info_Gameplay_GroupMap_RestPositionLowered", groupId, lowered, map);
            }

            if (bearing == null)
            {
                continue;
            }

            if (!TryTakeFreeGroupId(usedGroupIds, ref nextCandidate, out int newGroupId))
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_GroupMap_RestPositionNoFree", groupId, bearing.Count, MaxGroupId, map);
                continue;
            }

            CopyGroupKeyedState(groupId, newGroupId);
            autoComp?.CopyGroupConfig(groupId, newGroupId);
            foreach (Building_LiftController member in bearing)
            {
                member.ControllerGroupId = newGroupId;
            }

            ULS_LogText.Report("ULS_Log_Info_Gameplay_GroupMap_RestPositionSplit", groupId, bearing.Count, newGroupId, map);
            changed = true;
        }

        return changed;
    }

    private void SplitSavedLiftRun(int groupId, int newGroupId, List<Building_LiftController> movers)
    {
        if (liftRunSaveRecords == null)
        {
            return;
        }

        HashSet<Building_LiftController> moving = new(movers);
        List<ULS_LiftRunSaveRecord> added = null;
        foreach (ULS_LiftRunSaveRecord record in liftRunSaveRecords)
        {
            if (record == null || record.groupId != groupId || record.memberCells == null)
            {
                continue;
            }

            List<IntVec3> stayCells = new();
            List<IntVec3> moveCells = new();
            foreach (IntVec3 cell in record.memberCells)
            {
                bool moves = ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) &&
                             moving.Contains(controller);
                (moves ? moveCells : stayCells).Add(cell);
            }

            if (moveCells.Count == 0)
            {
                continue;
            }

            if (stayCells.Count == 0)
            {
                record.groupId = newGroupId;
                continue;
            }

            List<ULS_LiftHolderEntry> stayHolders = new();
            List<ULS_LiftHolderEntry> moveHolders = new();
            if (record.holderEntries != null)
            {
                foreach (ULS_LiftHolderEntry entry in record.holderEntries)
                {
                    (entry != null && moving.Contains(entry.holder) ? moveHolders : stayHolders).Add(entry);
                }
            }

            (added ??= new List<ULS_LiftRunSaveRecord>()).Add(new ULS_LiftRunSaveRecord
            {
                groupId = newGroupId,
                progress = record.progress.Clone(),
                anchorTick = record.anchorTick,
                ticksTotal = record.ticksTotal,
                memberCells = moveCells,
                holderEntries = moveHolders
            });
            record.memberCells = stayCells;
            record.holderEntries = stayHolders;
        }

        if (added != null)
        {
            liftRunSaveRecords.AddRange(added);
        }
    }

    private void MoveSavedLiftRun(int groupId, int newGroupId)
    {
        if (liftRunSaveRecords == null)
        {
            return;
        }

        foreach (ULS_LiftRunSaveRecord record in liftRunSaveRecords)
        {
            if (record != null && record.groupId == groupId)
            {
                record.groupId = newGroupId;
            }
        }
    }

    private bool HasSavedLiftRun(int groupId)
    {
        return liftRunSaveRecords != null && liftRunSaveRecords.Any(r => r != null && r.groupId == groupId);
    }

    private static bool TryTakeFreeGroupId(HashSet<int> usedGroupIds, ref int nextCandidate, out int groupId)
    {
        while (usedGroupIds.Contains(nextCandidate))
        {
            nextCandidate++;
        }

        groupId = nextCandidate;
        if (groupId > MaxGroupId)
        {
            return false;
        }

        usedGroupIds.Add(groupId);
        return true;
    }

    private void MoveGroupKeyedState(int fromGroupId, int toGroupId)
    {
        MoveKey(wantedLiftActionByGroupId, fromGroupId, toGroupId);
        MoveKey(authorizedLiftActionByGroupId, fromGroupId, toGroupId);
        MoveKey(intentIssuerCellByGroupId, fromGroupId, toGroupId);
        if (disabledGroupIds != null)
        {
            bool disabled = disabledGroupIds.Remove(fromGroupId);
            disabledGroupIds.Remove(toGroupId);
            if (disabled)
            {
                disabledGroupIds.Add(toGroupId);
            }
        }
    }

    internal static void MoveKey<T>(Dictionary<int, T> table, int fromKey, int toKey)
    {
        if (table == null)
        {
            return;
        }

        table.Remove(toKey);
        if (table.Remove(fromKey, out T value))
        {
            table[toKey] = value;
        }
    }

    private void CopyGroupKeyedState(int fromGroupId, int toGroupId)
    {
        CopyKey(wantedLiftActionByGroupId, fromGroupId, toGroupId);
        CopyKey(authorizedLiftActionByGroupId, fromGroupId, toGroupId);
        CopyKey(intentIssuerCellByGroupId, fromGroupId, toGroupId);
        if (disabledGroupIds != null)
        {
            disabledGroupIds.Remove(toGroupId);
            if (disabledGroupIds.Contains(fromGroupId))
            {
                disabledGroupIds.Add(toGroupId);
            }
        }
    }

    private static void CopyKey<T>(Dictionary<int, T> table, int fromKey, int toKey)
    {
        if (table == null)
        {
            return;
        }

        table.Remove(toKey);
        if (table.TryGetValue(fromKey, out T value))
        {
            table[toKey] = value;
        }
    }

    private void MigrateMemberLiftIntentsAfterLoad()
    {
        using var _ = new PooledList<int>(out var groupIds);
        GetAllGroupIds(groupIds);
        using var _requests = new PooledList<ULS_LegacyLiftRequest>(out var legacyRequests);
        map?.GetComponent<ULS_LegacyLiftRequestMapComponent>()?.TakeLegacyRequests(legacyRequests);

        foreach (int groupId in groupIds)
        {
            if (!TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
            {
                continue;
            }

            bool alreadyHasGroupIntent = GetWantedLiftAction(groupId) != ULS_LiftActionRequest.None;
            ULS_LiftActionRequest migrated = ULS_LiftActionRequest.None;

            foreach (IntVec3 cell in cells)
            {
                if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController member))
                {
                    continue;
                }

                ULS_LiftActionRequest memberAction = member.LegacyWantedLiftAction;
                if (memberAction != ULS_LiftActionRequest.None)
                {
                    if (migrated == ULS_LiftActionRequest.None)
                    {
                        migrated = memberAction;
                    }
                    else if (migrated != memberAction)
                    {
                        ULS_LogText.Report("ULS_Log_Warning_Gameplay_GroupMap_IntentConflict", groupId, migrated, cell, memberAction);
                    }
                }

                member.ClearLegacyLiftIntentFields();
            }

            if (!alreadyHasGroupIntent && migrated == ULS_LiftActionRequest.None)
            {
                foreach (ULS_LegacyLiftRequest request in legacyRequests)
                {
                    if (ULS_LegacyLiftRequestMapComponent.ResolveGroupId(request) != groupId)
                    {
                        continue;
                    }

                    migrated = request.type == ULS_LegacyLiftRequestType.RaiseGroup
                        ? ULS_LiftActionRequest.Raise
                        : ULS_LiftActionRequest.Lower;
                    break;
                }
            }

            if (!alreadyHasGroupIntent && migrated != ULS_LiftActionRequest.None)
            {
                SetWantedLiftAction(groupId, migrated);
            }
        }

        DeleteLegacyFlickDesignations();
    }

    private void DeleteLegacyFlickDesignations()
    {
        if (map?.designationManager == null)
        {
            return;
        }

        using var _ = new PooledList<Designation>(out var legacyDesignations);
        foreach (Designation designation in map.designationManager.AllDesignations)
        {
            if (designation.def == ULS_LegacyDesignationDefOf.ULS_FlickLiftStructure)
            {
                legacyDesignations.Add(designation);
            }
        }

        foreach (Designation designation in legacyDesignations)
        {
            designation.Delete();
        }
    }

    private void MigrateLegacyLiftMirrors()
    {
        using var _ = new PooledList<int>(out var groupIds);
        GetAllGroupIds(groupIds);

        foreach (int groupId in groupIds)
        {
            if (!TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
            {
                continue;
            }

            List<Building_LiftController> mirrored = null;
            bool alreadyRunning = TryGetLiftRun(groupId) != null;
            bool raising = false;
            int bestTotal = 0;
            int bestRemaining = 0;

            foreach (IntVec3 cell in cells)
            {
                if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController member))
                {
                    continue;
                }

                if (!alreadyRunning && member.LegacyMirrorState != ULS_LegacyLiftProcessState.None &&
                    member.LegacyMirrorTotal > 0)
                {
                    mirrored ??= new List<Building_LiftController>();
                    mirrored.Add(member);
                    raising |= member.LegacyMirrorState == ULS_LegacyLiftProcessState.Raising;
                    bestTotal = Math.Max(bestTotal, member.LegacyMirrorTotal);
                    bestRemaining = Math.Max(bestRemaining, member.LegacyMirrorRemaining);
                }

                member.WipeLegacyLiftMirrors();
            }

            if (mirrored == null)
            {
                continue;
            }

            List<Building_LiftController> holders = new List<Building_LiftController>();
            foreach (Building_LiftController member in mirrored)
            {
                if (member.HasLoweredEdifice)
                {
                    holders.Add(member);
                }
            }

            if (holders.Count == 0)
            {
                ULS_LogText.Report("ULS_Log_Warning_Gameplay_GroupMap_LegacyMirrorNoHolder", groupId);
                continue;
            }

            bestTotal = Math.Max(1, bestTotal);
            int walked = bestTotal - Math.Clamp(bestRemaining, 0, bestTotal);
            ULS_GroupLiftRun run = new ULS_GroupLiftRun
            {
                groupId = groupId,
                direction = raising ? ULS_LiftDirection.Raising : ULS_LiftDirection.Lowering,
                contentInContainer = true,
                raised01AtAnchor = raising ? walked / (float)bestTotal : 1f - walked / (float)bestTotal,
                anchorTick = Find.TickManager.TicksGame,
                baseStructureTicks = bestTotal,
                floorStructureTicks = bestTotal,
                pillarFraction01 = 0f,
            };
            run.holders.AddRange(holders);
            run.members.AddRange(mirrored);
            FillRunStructures(run, null);
            liftRunsByGroupId[groupId] = run;
            ApplyRunRate(run);
            NotifyLiftRunChanged(run);
            AttachMemberViews(run, loading: true);

            LongEventHandler.ExecuteWhenFinished(() => CacheRaisingLinkMasks(run));
        }
    }

    private void EnsureLoweredSupportAfterLoad()
    {
        using var _ = new PooledList<Building_LiftController>(out var holders);
        foreach (Building_LiftController controller in allControllers)
        {
            if (controller is { Spawned: true, HasAnyLowered: true })
            {
                holders.Add(controller);
            }
        }

        foreach (Building_LiftController holder in holders)
        {
            holder.EnsureLoweredSupported(map);
        }
    }

    private readonly HashSet<ULS_LoweredRecord> pendingLegacyFootprintChecks = new();

    private const int LegacyConversionRetryTicks = 250;

    private readonly Dictionary<ULS_LoweredRecord, int> legacyConversionRetryTick = new();

    private readonly HashSet<ULS_LoweredRecord> legacyConversionBlockWarned = new();

    internal int PendingLegacyFootprintChecksForGuard => pendingLegacyFootprintChecks.Count;

    private void ConvertLegacyContentsOnLoad()
    {
        Thing_ULS_ControllerContainer target = null;
        using var _ = new PooledList<ULS_LoweredRecord>(out var multiCell);
        foreach (Building_LiftController controller in allControllers)
        {
            if (controller is { Spawned: true, HasLegacyLowered: true })
            {
                if (target is not { Destroyed: false })
                {
                    target = Thing_ULS_ControllerContainer.Create();
                }

                controller.ConvertLegacyContents(map, target, multiCell);
            }
        }

        for (int i = 0; i < multiCell.Count; i++)
        {
            RequestLegacyFootprintCheck(multiCell[i]);
        }
    }

    private bool minifiedLegacyDropDone;

    private void DropMinifiedLegacyContentsOnLoad()
    {
        using var _ = new PooledList<MinifiedThing>(out var minifiedThings);
        ThingOwnerUtility.GetAllThingsRecursively(map, ThingRequest.ForGroup(ThingRequestGroup.MinifiedThing), minifiedThings);
        for (int i = 0; i < minifiedThings.Count; i++)
        {
            MinifiedThing minified = minifiedThings[i];
            if (minified.InnerThing is Building_LiftController { HasLegacyLowered: true } controller)
            {
                controller.DropLegacyContents(map, minified.PositionHeld);
            }
        }
    }

    internal void RequestLegacyFootprintCheck(ULS_LoweredRecord record)
    {
        if (record?.thing != null && ULS_LoweredContents.IsMultiCell(record.thing.def))
        {
            pendingLegacyFootprintChecks.Add(record);
        }
    }

    private void TickLegacyConversions()
    {
        if (!minifiedLegacyDropDone)
        {
            minifiedLegacyDropDone = true;
            DropMinifiedLegacyContentsOnLoad();
        }

        if (pendingLegacyFootprintChecks.Count == 0)
        {
            return;
        }

        int now = Find.TickManager.TicksGame;
        using var _ = new PooledList<ULS_LoweredRecord>(out var due);
        foreach (ULS_LoweredRecord record in pendingLegacyFootprintChecks)
        {
            if (!legacyConversionRetryTick.TryGetValue(record, out int retryTick) || retryTick <= now)
            {
                due.Add(record);
            }
        }

        for (int i = 0; i < due.Count; i++)
        {
            ProcessLegacyFootprintCheck(due[i]);
        }
    }

    private void ProcessLegacyFootprintCheck(ULS_LoweredRecord record)
    {
        if (ULS_ControllerContainers.ContainerOf(record) is not { } container || !container.Holds(record) ||
            record.thing is not Building { Destroyed: false } structure)
        {
            ForgetLegacyConversion(record);
            return;
        }

        IntVec3 anchor = ULS_LoweredPlacement.Anchor(record);
        CellRect footprint = ULS_LoweredPlacement.FootprintAt(structure, anchor, ULS_LoweredPlacement.Rotation(record));
        string structureLabel = structure.LabelCap.ToString();
        ULS_Utility.TryGetControllerAt(map, anchor, out Building_LiftController holder);

        if (holder is { InLiftProcess: true })
        {
            return;
        }

        int groupId = holder?.ControllerGroupId ?? 0;
        using var _ = new PooledList<Building_LiftController>(out var controllers);
        ThingDef baseDef = null;
        bool defMismatch = false;
        bool groupMismatch = false;
        foreach (IntVec3 cell in footprint)
        {
            if (!cell.InBounds(map) || !ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController member))
            {
                ULS_LogText.Report("ULS_Log_Error_Loss_GroupMap_LegacyMissingController", structureLabel, cell, map);
                container.DisposeRecord(record, map, ULS_LoweredDisposition.RefundInPlace);

                holder?.ClearLoweredLinkMaskCache();
                ForgetLegacyConversion(record);
                return;
            }

            baseDef ??= member.def;
            defMismatch |= member.def != baseDef;
            groupMismatch |= member.ControllerGroupId != groupId;
            if (member != holder && member.HasLoweredEdifice)
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_GroupMap_LegacyFootprintOccupied", structureLabel, cell, map);
                ForgetLegacyConversion(record);
                return;
            }

            controllers.Add(member);
        }

        if (defMismatch || groupMismatch)
        {
            string reason = ULS_LogText.Format(defMismatch
                ? "ULS_Log_Frag_GroupMap_LegacyReasonMixed"
                : "ULS_Log_Frag_GroupMap_LegacyReasonCrossGroup");
            if (TryRaiseLegacyNow(holder))
            {
                ULS_LogText.Report("ULS_Log_Warning_Gameplay_GroupMap_LegacyRaisedNow", structureLabel, reason, map);
                ForgetLegacyConversion(record);
                return;
            }

            ScheduleLegacyRetry(record, holder, structureLabel, reason);
            return;
        }

        for (int i = 0; i < controllers.Count; i++)
        {
            controllers[i].SetRestPosition(ULS_RestPosition.Lowered);
            controllers[i].TryGetComp<Comp_ULS_ControllerDeck>()?.SyncToLoweredState(map);
        }

        ULS_ControllerContainers.RefreshCoverage(map, footprint);
        NotifyLegacySettled(controllers, groupId);
        ForgetLegacyConversion(record);
    }

    private bool TryRaiseLegacyNow(Building_LiftController holder)
    {
        if (!holder.Spawned || !holder.HasLoweredEdifice)
        {
            return false;
        }

        if (ULS_LandingConflict.AnyFootprintHit(map, holder, pawnsBlock: false))
        {
            return false;
        }

        CellRect footprint = holder.GetLoweredFootprintRect();
        using var _ = new PooledList<Building_LiftController>(out var controllers);
        foreach (IntVec3 cell in footprint)
        {
            if (cell.InBounds(map) &&
                ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) &&
                !controllers.Contains(controller))
            {
                controllers.Add(controller);
            }
        }

        for (int i = 0; i < controllers.Count; i++)
        {
            controllers[i].SetRestPosition(ULS_RestPosition.Raised);
            controllers[i].TryGetComp<Comp_ULS_ControllerDeck>()?.SyncToLoweredState(map);
        }

        holder.FinalizeRaisedStructure();
        if (holder.HasLoweredEdifice)
        {
            return false;
        }

        for (int i = 0; i < controllers.Count; i++)
        {
            ULS_AutoGroupPathing.DirtyPathingForController(map, controllers[i]);
        }

        NotifyLegacySettled(controllers, holder.ControllerGroupId);
        return true;
    }

    private void NotifyLegacySettled(List<Building_LiftController> controllers, int groupId)
    {
        for (int i = 0; i < controllers.Count; i++)
        {
            foreach (IntVec3 cell in controllers[i].OccupiedRect())
            {
                map.mapDrawer.MapMeshDirty(cell, MapMeshFlagDefOf.Things, regenAdjacentCells: true,
                    regenAdjacentSections: true);
                map.mapDrawer.MapMeshDirty(cell, MapMeshFlagDefOf.Buildings, regenAdjacentCells: true,
                    regenAdjacentSections: true);
            }
        }

        AutoComp?.NotifyGroupMembershipChanged(groupId);
    }

    private void ScheduleLegacyRetry(ULS_LoweredRecord record, Building_LiftController holder, string structureLabel, string reason)
    {
        legacyConversionRetryTick[record] = Find.TickManager.TicksGame + LegacyConversionRetryTicks;
        if (!legacyConversionBlockWarned.Add(record))
        {
            return;
        }

        List<(IntVec3 cell, Thing blocker)> hits = new List<(IntVec3, Thing)>();
        ULS_LandingConflict.CollectFootprintHits(map, holder, pawnsBlock: false, hits);
        (IntVec3 cell, Thing blocker) first = hits.Count > 0 ? hits[0] : (IntVec3.Invalid, null);
        ULS_LogText.Report("ULS_Log_Error_Gameplay_GroupMap_LegacyBlocked", structureLabel, reason, first.cell,
            (object)first.blocker?.ToString() ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_None"),
            LegacyConversionRetryTicks, map);
    }

    private void ForgetLegacyConversion(ULS_LoweredRecord record)
    {
        pendingLegacyFootprintChecks.Remove(record);
        legacyConversionRetryTick.Remove(record);
        legacyConversionBlockWarned.Remove(record);
    }

    private void BackfillLegacyControllerDecks()
    {
        int deckBackfilled = 0;
        foreach (Building_LiftController controller in allControllers)
        {
            if (controller.TryGetComp<Comp_ULS_ControllerDeck>().BackfillAfterLoad(map))
            {
                deckBackfilled++;
            }
        }

        if (deckBackfilled > 0)
        {
            ULS_LogText.Report("ULS_Log_Info_Gameplay_GroupMap_DeckBackfilled", deckBackfilled, map);
        }
    }
}
