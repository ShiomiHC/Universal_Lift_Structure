namespace Universal_Lift_Structure;

internal sealed partial class ULS_LiftRunContent
{
    private readonly ULS_ControllerGroupMapComponent groupComp;

    internal ULS_LiftRunContent(ULS_ControllerGroupMapComponent groupComp)
    {
        this.groupComp = groupComp;
    }

    internal bool ThresholdSwitchLiftSide(ULS_GroupLiftRun run, int now)
    {
        bool wantsContainer = run.WantsContainer(now);
        if (wantsContainer == run.contentInContainer)
        {
            return false;
        }

        using ULS_AutoGroupPathing.DeferredDirtyScope deferred = ULS_AutoGroupPathing.DeferDirty(groupComp.map);
        using ULS_ControllerContainerMapComponent.ContentBatchScope contentBatch =
            ULS_ControllerContainerMapComponent.For(groupComp.map)?.BeginContentBatch() ?? default;
        if (wantsContainer)
        {
            ULS_LiftRunDriver.UpdatePassageProgress(run, now, switchingToContainer: true);
            if (!TryLowerInRunContent(run, out string failPoint, out int leftovers))
            {
                contentBatch.Dispose();
                deferred.Dispose();
                ULS_LogText.Report("ULS_Log_Error_Gameplay_LiftRun_LowerInContentFailed", run.groupId,
                    ULS_LogText.Format("ULS_Log_Frag_LiftRun_LowerInAtThreshold"), failPoint,
                    ULS_LogText.Format("ULS_Log_Frag_LiftRun_LowerInRunCancelled") +
                    (leftovers > 0 ? ULS_LogText.Format("ULS_Log_Frag_LiftRun_LowerInRollbackLeftover", leftovers) : ""));
                int groupId = run.groupId;
                groupComp.LiftDriver.CancelRun(run);
                groupComp.Intents.RevokeLowerAuthorization(groupId);
                return false;
            }
        }
        else if (!TryPlaceRunContent(run, now))
        {
            return false;
        }

        contentBatch.Dispose();
        if (!wantsContainer && run.held)
        {
            run.anchorTick = now;
            groupComp.LiftDriver.SetRunHeld(run, false);
            ULS_LiftRunDriver.RecomputeEndTick(run);
        }

        run.contentInContainer = wantsContainer;
        ULS_LiftRunDriver.InvalidateGroupSink(run);
        RefreshContent(run, sideFlipped: true);
        groupComp.RenderView.DirtyRunPresentation(run, handOver: true);
        return true;
    }

    internal void RefreshContent(ULS_GroupLiftRun run, bool sideFlipped = false)
    {
        groupComp.RenderView.NotifyLiftRunChanged(run);

        if (sideFlipped)
        {
            for (int i = 0; i < run.members.Count; i++)
            {
                if (run.members[i] is { Spawned: true } member)
                {
                    member.RefreshPassageFacts();
                }
            }

            ULS_AutoGroupPathing.NotifyPassageChanged(groupComp.map, run.groupId);
        }

        groupComp.NotifyLiftPhysicalChanged(run.groupId);
        groupComp.LiftSound.ReselectRunSoundAnchor(run);
    }

    private bool TryLowerInRunContent(ULS_GroupLiftRun run, out string failPoint, out int leftovers)
    {
        using var _1 = new PooledList<Thing>(out var contents);
        using var _2 = new PooledList<ULS_ContentDrawPose>(out var poses);
        CollectThresholdContents(run, contents);
        foreach (Thing thing in contents)
        {
            poses.Add(ULS_LoweredContents.IsContentKind(thing) ? ULS_PlatformContentDraw.CapturePose(thing) : default);
        }

        Thing_ULS_ControllerContainer batch = Thing_ULS_ControllerContainer.Create();
        using var hold = batch.HoldOpen();
        if (!TryLowerBatch(run, contents, poses, batch, out failPoint, out leftovers))
        {
            return false;
        }

        ULS_LoweredContents.DestroyLooseFires(groupComp.map, run.members);
        return true;
    }

    private bool TryLowerBatch(ULS_GroupLiftRun run, List<Thing> contents, List<ULS_ContentDrawPose> poses,
        Thing_ULS_ControllerContainer batch, out string failPoint, out int leftovers)
    {
        failPoint = null;
        leftovers = 0;
        using var _1 = new PooledList<Building>(out var structures);
        foreach (Thing thing in contents)
        {
            if (ULS_LoweredContents.IsEdificeThing(thing))
            {
                structures.Add((Building)thing);
            }
        }

        for (int i = 0; i < structures.Count; i++)
        {
            Building structure = structures[i];
            Building_LiftController atAnchor = !ULS_LoweredContents.IsMultiCell(structure.def)
                ? HolderForStructure(run, structure)
                : ULS_Utility.TryGetControllerAt(groupComp.map, structure.Position, out Building_LiftController anchorHolder)
                    ? anchorHolder
                    : null;
            if (atAnchor != null && !atAnchor.TryGetLoweredLinkMask(structure.Position, out _))
            {
                atAnchor.CacheLoweredLinkMaskForBuilding(structure, groupComp.map);
            }
        }

        using var _3 = new PooledHashSet<Building>(out var runEdifices);
        for (int i = 0; i < structures.Count; i++)
        {
            Building structure = structures[i];
            if (ULS_LoweredContents.IsMultiCell(structure.def))
            {
                Building_LiftController anchorHolder = HolderForStructure(run, structure);
                if (anchorHolder == null || anchorHolder.Position != structure.Position)
                {
                    failPoint = ULS_LogText.Format("ULS_Log_Frag_LiftRun_MultiCellNoAnchorHolder", structure.LabelCap,
                        structure.Position);
                    return false;
                }
            }

            runEdifices.Add(structure);
        }

        using var _5 = new PooledList<(Building_LiftController holder, ULS_LoweredRecord record)>(out var lowered);
        using var _7 = new PooledList<ULS_LoweredRecord>(out var nested);
        using var _8 = new PooledList<Pawn>(out var pendingCommits);
        using ULS_LiftRenderView.ThresholdMeshDirtyScope _10 = groupComp.RenderView.BeginThresholdMeshDirtyScope(run);
        for (int i = 0; i < contents.Count; i++)
        {
            Thing content = contents[i];
            if (content.Destroyed || !content.Spawned)
            {
                continue;
            }

            Building_LiftController holder = content is Building edifice && runEdifices.Contains(edifice)
                ? HolderForStructure(run, edifice)
                : ULS_Utility.TryGetControllerAt(groupComp.map, content.Position, out Building_LiftController atCell) ? atCell : null;
            nested.Clear();
            ULS_LoweredRecord loweredRecord = null;
            bool accepted;
            using (new ULS_SettleFacts.Transfer(groupComp.Dirty.ActiveTransfer, content))
            {
                accepted = holder != null && holder.LowerInThing(content, batch, IntVec3.Invalid, out loweredRecord, nested, pendingCommits);
            }
            if (!accepted)
            {
                OrderHostsFirst(lowered, reverse: true);
                for (int j = lowered.Count - 1; j >= 0; j--)
                {
                    ULS_PlatformContentDraw.MoveCaptureToRun(lowered[j].record, run);
                    using var rollback = new ULS_SettleFacts.Transfer(groupComp.Dirty.ActiveTransfer,
                        lowered[j].record.thing, lowered[j].record);
                    if (!lowered[j].holder.RaiseOutRecord(lowered[j].record, groupComp.map))
                    {
                        ULS_PlatformContentDraw.MoveCaptureToRecord(run, lowered[j].record.thing, lowered[j].record);
                        leftovers++;
                    }
                    else if (lowered[j].record.thing is Building { Spawned: true, def.blockLight: true } building &&
                             run.structureRecords.ContainsKey(building))
                    {
                        ULS_RenderDirty.SetLightBlocking(building, blocks: false);
                    }
                }

                failPoint = ULS_LogText.Format("ULS_Log_Frag_LiftRun_ContentLowerInRejected", content.LabelCap,
                    content.Position);
                return false;
            }

            for (int k = 0; k < nested.Count; k++)
            {
                lowered.Add((holder, nested[k]));
                ULS_PlatformContentDraw.MoveCaptureToRecord(run, nested[k].thing, nested[k]);
            }

            lowered.Add((holder, loweredRecord));
            ULS_PlatformContentDraw.MoveCaptureToRecord(run, content, loweredRecord);
            if (poses[i].captured)
            {
                poses[i].WriteTo(loweredRecord);
            }
        }

        for (int i = 0; i < pendingCommits.Count; i++)
        {
            Building_LiftController.CommitLoweredPawn(pendingCommits[i]);
        }

        return true;
    }

    private static Building_LiftController HolderForStructure(ULS_GroupLiftRun run, Building structure)
    {
        foreach (KeyValuePair<Building_LiftController, Building> pair in run.structureByHolder)
        {
            if (ReferenceEquals(pair.Value, structure))
            {
                return pair.Key;
            }
        }

        return null;
    }

    private bool TryPlaceRunContent(ULS_GroupLiftRun run, int now)
    {
        if (RaiseFootprintOccupied(run))
        {
            if (run.direction == ULS_LiftDirection.Raising)
            {
                HoldRunAtThreshold(run, now);
            }

            return false;
        }

        using var _ = new PooledList<(Building_LiftController holder, ULS_LoweredRecord record)>(out var records);
        CollectRaiseOuts(run, records);
        ULS_LiftRunDriver.UpdatePassageProgress(run, now, switchingToContainer: false);
        RaiseRecords(run, records, originalCellOnly: false);
        return true;
    }

    private static void CollectRaiseOuts(ULS_GroupLiftRun run,
        List<(Building_LiftController holder, ULS_LoweredRecord record)> raiseOuts)
    {
        for (int i = 0; i < run.members.Count; i++)
        {
            if (run.members[i] is { Spawned: true } member)
            {
                member.CollectRaiseOutRecords(raiseOuts);
            }
        }
    }

    private static void OrderHostsFirst(List<(Building_LiftController holder, ULS_LoweredRecord record)> batch, bool reverse)
    {
        using var _ = new PooledList<(Building_LiftController holder, ULS_LoweredRecord record)>(out var dependents);
        int count = 0;
        for (int i = 0; i < batch.Count; i++)
        {
            if (ULS_TransitHost.Dependent(batch[i].record.thing))
            {
                dependents.Add(batch[i]);
            }
            else
            {
                batch[count++] = batch[i];
            }
        }

        batch.RemoveRange(count, dependents.Count);
        batch.InsertRange(reverse ? 0 : count, dependents);
    }

    private void RaiseRecords(ULS_GroupLiftRun run,
        List<(Building_LiftController holder, ULS_LoweredRecord record)> raiseOuts, bool originalCellOnly)
    {
        OrderHostsFirst(raiseOuts, reverse: false);
        using var _l = new PooledList<(Building_LiftController holder, ULS_LoweredRecord record)>(out var loose);
        using ULS_LiftRenderView.ThresholdMeshDirtyScope _s = groupComp.RenderView.BeginThresholdMeshDirtyScope(run);
        for (int i = 0; i < raiseOuts.Count; i++)
        {
            (Building_LiftController holder, ULS_LoweredRecord record) = raiseOuts[i];
            if (record.thing is not { } content)
            {
                continue;
            }

            if (ULS_LoweredContents.IsStructure(content))
            {
                using var transfer = new ULS_SettleFacts.Transfer(groupComp.Dirty.ActiveTransfer, content, record);
                holder.RaiseOutRecord(record, groupComp.map);
                if (ULS_LoweredContents.IsEdificeThing(content) && content.Spawned)
                {
                    MarkStructurePlaced(run, (Building)content);
                }

                ULS_PlatformContentDraw.MoveCaptureToRun(record, run);
            }
            else
            {
                loose.Add(raiseOuts[i]);
            }
        }

        if (loose.Count != 0)
        {
            foreach (Building_LiftController member in run.members)
            {
                if (member is { Spawned: true })
                {
                    member.RefreshPassageFacts();
                }
            }
        }

        loose.Sort((a, b) => ULS_LoweredContents.CompareLowerInOrder(a.record.thing, b.record.thing));
        for (int i = 0; i < loose.Count; i++)
        {
            using var transfer = new ULS_SettleFacts.Transfer(groupComp.Dirty.ActiveTransfer, loose[i].record.thing, loose[i].record);
            if (ULS_ControllerContainers.ContainerOf(loose[i].record) is { } container &&
                container.RaiseOutRecord(loose[i].record, groupComp.map, originalCellOnly))
            {
                ULS_PlatformContentDraw.MoveCaptureToRun(loose[i].record, run);
            }
        }

        for (int i = 0; i < run.members.Count; i++)
        {
            if (run.members[i] is { Spawned: true } member)
            {
                member.InvalidateGizmoCache();
            }
        }
    }

    private void HoldRunAtThreshold(ULS_GroupLiftRun run, int now)
    {
        if (run.held)
        {
            return;
        }

        float lastStepRaised01 = 1f - 1f / Math.Max(1, run.ticksTotal);
        float holdRaised01 = Math.Min(run.ThresholdRaised01, lastStepRaised01);
        run.raised01AtAnchor = Math.Clamp(run.Raised01(now - 1), holdRaised01, lastStepRaised01);
        run.anchorTick = now;
        ULS_LiftRunDriver.RecomputeEndTick(run);
        groupComp.LiftDriver.SetRunHeld(run, true);
    }

    private static void MarkStructurePlaced(ULS_GroupLiftRun run, Building structure)
    {
        if (structure == null || !structure.Spawned)
        {
            return;
        }

        if (structure.def.blockLight)
        {
            ULS_RenderDirty.SetLightBlocking(structure, blocks: false);
        }

        if (run.structureRecords.TryGetValue(structure, out ULS_LiftStructureRecord record))
        {
            record.expectedPosition = structure.Position;
            return;
        }

        ULS_LiftRunDriver.AddStructureRecord(run, structure, structure.Position);
    }

    internal bool RaiseFootprintOccupied(ULS_GroupLiftRun run)
    {
        for (int i = 0; i < run.members.Count; i++)
        {
            Building_LiftController member = run.members[i];
            if (member is not { Spawned: true })
            {
                continue;
            }

            Building structure = groupComp.LiftRuns.StructureFor(member);
            if (ULS_LandingConflict.AnyFootprintHit(groupComp.map, member,
                ULS_LandingConflict.PawnsBlock(member, structure)))
            {
                return true;
            }
        }

        return false;
    }

    internal Thing FindFirstRaiseBlocker(Building_LiftController preferredMember)
    {
        if (TryFindMemberRaiseBlocker(preferredMember, out Thing preferredBlocker))
        {
            return preferredBlocker;
        }

        ULS_GroupLiftRun run = preferredMember?.AttachedLiftRun;
        if (run == null)
        {
            return null;
        }

        for (int i = 0; i < run.members.Count; i++)
        {
            Building_LiftController member = run.members[i];
            if (member != preferredMember && TryFindMemberRaiseBlocker(member, out Thing memberBlocker))
            {
                return memberBlocker;
            }
        }

        return null;
    }

    private bool TryFindMemberRaiseBlocker(Building_LiftController member, out Thing blocker)
    {
        blocker = null;
        if (member is not { Spawned: true })
        {
            return false;
        }

        Building structure = groupComp.LiftRuns.StructureFor(member);
        return ULS_LandingConflict.TryGetFirstFootprintHit(groupComp.map, member,
            ULS_LandingConflict.PawnsBlock(member, structure), out blocker);
    }
}
