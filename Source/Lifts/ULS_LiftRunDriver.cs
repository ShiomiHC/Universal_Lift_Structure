namespace Universal_Lift_Structure;

internal sealed class ULS_LiftRunDriver
{
    private readonly ULS_ControllerGroupMapComponent groupComp;

    internal ULS_LiftRunDriver(ULS_ControllerGroupMapComponent groupComp)
    {
        this.groupComp = groupComp;
    }

    internal static void MarkGroupSinkEvaluated(ULS_GroupLiftRun run, float depthRate)
    {
        run.sinkDepthRate = depthRate;
        run.sinkEvaluatedTick = Find.TickManager.TicksGame;
    }

    internal static void RaiseGroupSinkDepthRate(ULS_GroupLiftRun run, float depthRate)
    {
        if (run.SinkEvaluated && depthRate > run.sinkDepthRate)
        {
            run.sinkDepthRate = depthRate;
            run.viewVersion++;
        }
    }

    internal static void InvalidateGroupSink(ULS_GroupLiftRun run)
    {
        run.sinkDepthRate = -1f;
        run.sinkEvaluatedTick = -1;
        run.structureSinkCache.Clear();
        run.contentSinkMerged.Clear();
    }

    internal static void RaiseGroupSink(ULS_GroupLiftRun run, float sinkPerHiddenUnit, float visible01)
    {
        ULS_GroupSinkCurve raised = run.sinkCurve.Raised(sinkPerHiddenUnit, visible01);
        if (raised != run.sinkCurve)
        {
            run.sinkCurve = raised;
            run.viewVersion++;
            OwnerOf(run).LiftDriver.SinkCurveRevision++;
        }
    }

    internal int SinkCurveRevision { get; set; }

    internal static ULS_ControllerGroupMapComponent OwnerOf(ULS_GroupLiftRun run)
    {
        return run.owner ?? throw new InvalidOperationException(ULS_LogText.ThrowText(
            "ULS_Log_Throw_Internal_GroupMap_RunWithoutOwner", run.groupId));
    }

    private static void Reanchor(ULS_GroupLiftRun run, int now)
    {
        run.raised01AtAnchor = run.Raised01(now);
        run.anchorTick = now;
        RecomputeEndTick(run);
    }

    internal static void RecomputeEndTick(ULS_GroupLiftRun run)
    {
        run.endTick = run.anchorTick +
            (int)Math.Ceiling(run.DistanceAtAnchor * (double)run.ticksTotal - 1e-4);
    }

    private static float GroupSpeedFor(List<Building_LiftController> members)
    {
        float speedSum = 0f;
        int count = 0;
        foreach (Building_LiftController member in members)
        {
            if (member is { Spawned: true })
            {
                speedSum += member.PowerBlockSpeedFactor;
                count++;
            }
        }

        return count > 0 ? speedSum / count : 1f;
    }

    private static void SetRunSegments(ULS_GroupLiftRun run, float pillarFraction, float coverFraction,
        float coverLiftShare)
    {
        if (run.pillarFraction01 == pillarFraction && run.coverFraction01 == coverFraction &&
            run.coverLiftShare01 == coverLiftShare)
        {
            return;
        }

        float raised01 = run.raised01AtAnchor;
        if (raised01 > 0f && raised01 < 1f)
        {
            Span<float> from = stackalloc float[5];
            Span<float> to = stackalloc float[5];
            FillSegmentBreaks(from, run.pillarFraction01, run.coverFraction01, run.coverLiftShare01);
            FillSegmentBreaks(to, pillarFraction, coverFraction, coverLiftShare);
            int segment = 3;
            while (segment > 0 && raised01 < from[segment])
            {
                segment--;
            }

            float width = from[segment + 1] - from[segment];
            float within = width > 0f ? (raised01 - from[segment]) / width : 0f;
            run.raised01AtAnchor = Math.Clamp(to[segment] + within * (to[segment + 1] - to[segment]), 0f, 1f);
        }

        run.pillarFraction01 = pillarFraction;
        run.coverFraction01 = coverFraction;
        run.coverLiftShare01 = coverLiftShare;
    }

    private static void FillSegmentBreaks(Span<float> breaks, float pillarFraction, float coverFraction,
        float coverLiftShare)
    {
        breaks[0] = 0f;
        breaks[1] = pillarFraction;
        breaks[2] = pillarFraction + coverFraction * coverLiftShare;
        breaks[3] = pillarFraction + coverFraction;
        breaks[4] = 1f;
    }

    internal void ApplyRunRate(ULS_GroupLiftRun run)
    {
        int wall = ULS_LiftDuration.TicksAtSpeed(run.baseStructureTicks, run.floorStructureTicks, GroupSpeedFor(run.members));
        bool water = run.pillarFraction01 > 0f;
        foreach (Building_LiftController member in run.members)
        {
            if (member is { Spawned: true })
            {
                water = Comp_ULS_ControllerDeck.IsWaterVariant(member);
                break;
            }
        }

        int pillar = water ? ULS_GroupLiftRun.PillarTicksFor(wall) : 0;
        int cover = ULS_GroupLiftRun.CoverTicksFor(wall, ULS_CoverCloseLayout.Span(run.members));
        int total = wall + pillar + cover;

        if (!run.frozen && !run.held)
        {
            Reanchor(run, Find.TickManager.TicksGame);
        }

        SetRunSegments(run, pillar / (float)total, cover / (float)total, ULS_GroupLiftRun.CoverLiftTicks / (float)cover);
        run.ticksTotal = total;
        UpdatePassageProgress(run, Find.TickManager.TicksGame);
        float newFactor = run.baseStructureTicks / (float)wall;
        if (newFactor != run.speedFactor)
        {
            for (int i = 0; i < run.members.Count; i++)
            {
                if (run.members[i] is { Spawned: true } member)
                {
                    member.NotifyPowerDemandChanged();
                }
            }
        }

        run.speedFactor = newFactor;
        RecomputeEndTick(run);
    }

    internal void NotifyLiftSpeedChanged(List<Building_LiftController> controllers)
    {
        if (controllers == null)
        {
            return;
        }

        using var _ = new PooledHashSet<int>(out var rewrittenGroupIds);
        foreach (Building_LiftController controller in controllers)
        {
            ULS_GroupLiftRun run = groupComp.LiftRuns.TryGetLiftRun(controller.ControllerGroupId);
            if (run != null && rewrittenGroupIds.Add(run.groupId))
            {
                ApplyRunRate(run);
            }
        }
    }

    internal ULS_GroupLiftRun BeginRun(int groupId, ULS_LiftDirection direction, int baseStructureTicks,
        int floorStructureTicks, List<Building_LiftController> holders, List<Building_LiftController> members,
        List<(Building_LiftController holder, Building structure)> mapStructures = null)
    {
        if (groupId < 1 || members is not { Count: > 0 } || groupComp.LiftRuns.TryGetLiftRun(groupId) != null)
        {
            return null;
        }

        int trayCount = ULS_GroupTrays.Build(members).trayCount;
        int baseWall = ULS_LiftDuration.ApplyTrayFactor(Math.Max(1, baseStructureTicks), trayCount);
        int floorWall = ULS_LiftDuration.ApplyTrayFactor(Math.Max(1, floorStructureTicks), trayCount);

        ULS_GroupLiftRun run = new ULS_GroupLiftRun
        {
            owner = groupComp,
            groupId = groupId,
            direction = direction,
            contentInContainer = direction == ULS_LiftDirection.Raising,
            raised01AtAnchor = direction == ULS_LiftDirection.Lowering ? 1f : 0f,
            anchorTick = Find.TickManager.TicksGame,
            baseStructureTicks = baseWall,
            floorStructureTicks = floorWall,
        };

        if (holders != null)
        {
            run.holders.AddRange(holders);
        }

        run.members.AddRange(members);

        FillRunStructures(run, mapStructures);
        List<Building> heldStructures = new List<Building>();
        run.CollectHeldStructures(heldStructures);
        foreach (Building structure in heldStructures)
        {
            run.OverhangModelFootprint(structure);
        }

        if (run.contentInContainer)
        {
            CacheRaisingLinkMasks(run);
        }

        ApplyRunRate(run);

        groupComp.RenderView.MarkInFlightPending(run);
        groupComp.LiftRuns.liftRunsByGroupId[groupId] = run;
        groupComp.RenderView.NotifyLiftRunChanged(run);

        if (direction == ULS_LiftDirection.Raising)
        {
            foreach (Building_LiftController member in members)
            {
                if (member.RestPosition == ULS_RestPosition.Lowered)
                {
                    ULS_PlatformCover.SealWithoutCarry(member);
                }
            }
        }

        run.SyncExposure(run.anchorTick, null, null);
        SyncCoverSeal(run, run.anchorTick);

        groupComp.RenderView.DirtyRunPresentation(run, narrow: true);
        AttachMemberViews(run);
        groupComp.LiftSound.StartRunSound(run, playStart: true);
        if (run.soundTier == ULS_LiftSoundTier.Full)
        {
            groupComp.LiftDust.EmitLiftDust(run, ULS_LiftDustKind.Start, direction == ULS_LiftDirection.Lowering ? 0f : 1f);
        }

        groupComp.NotifyLiftPhysicalChanged(groupId);
        return run;
    }

    internal void FillRunStructures(ULS_GroupLiftRun run,
        List<(Building_LiftController holder, Building structure)> mapStructures)
    {
        if (mapStructures != null)
        {
            for (int i = 0; i < mapStructures.Count; i++)
            {
                (Building_LiftController holder, Building structure) = mapStructures[i];
                if (holder == null || structure == null)
                {
                    continue;
                }

                run.structureByHolder[holder] = structure;
                AddStructureRecord(run, structure, structure.Position);
            }
        }

        for (int i = 0; i < run.holders.Count; i++)
        {
            Building_LiftController holder = run.holders[i];
            if (run.structureByHolder.ContainsKey(holder) || holder.LoweredEdifice is not { } structure)
            {
                continue;
            }

            run.structureByHolder[holder] = structure;
            AddStructureRecord(run, structure, holder.LoweredAnchor);
        }

        groupComp.RenderView.NotifyLiftRunChanged(run);
    }

    internal void CacheRaisingLinkMasks(ULS_GroupLiftRun run)
    {
        var placedLinks = new Dictionary<IntVec3, LinkFlags>();
        var placedDoors = new HashSet<IntVec3>();
        for (int i = 0; i < run.holders.Count; i++)
        {
            if (run.holders[i].LoweredEdifice is not { } structure ||
                !run.structureRecords.TryGetValue(structure, out ULS_LiftStructureRecord record))
            {
                continue;
            }

            Rot4 rotation = LoweredRotationOf(run, structure);
            if (structure is Building_Door)
            {
                foreach (IntVec3 cell in GenAdj.OccupiedRect(record.expectedPosition, rotation, structure.def.Size))
                {
                    placedDoors.Add(cell);
                }
            }

            LinkFlags flags = structure.def.graphicData?.linkFlags ?? LinkFlags.None;
            if (flags == LinkFlags.None)
            {
                continue;
            }

            foreach (IntVec3 cell in GenAdj.OccupiedRect(record.expectedPosition, rotation, structure.def.Size))
            {
                placedLinks[cell] = placedLinks.GetValueOrDefault(cell) | flags;
            }
        }

        for (int i = 0; i < run.holders.Count; i++)
        {
            Building_LiftController holder = run.holders[i];
            if (holder.LoweredEdifice is { } structure &&
                run.structureRecords.TryGetValue(structure, out ULS_LiftStructureRecord record))
            {
                holder.CacheLoweredLinkMaskForBuilding(structure, groupComp.map, record.expectedPosition,
                    LoweredRotationOf(run, structure), placedLinks, placedDoors);
            }
        }
    }

    private static Rot4 LoweredRotationOf(ULS_GroupLiftRun run, Building structure)
    {
        if (!run.TryGetStructureDrawPose(structure, out _, out Rot4 rotation))
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_LiftRun_RaiseLinkNoHolder",
                run.groupId, structure));
        }

        return rotation;
    }

    internal static void AddStructureRecord(ULS_GroupLiftRun run, Building structure, IntVec3 expectedPosition)
    {
        if (run.structureRecords.ContainsKey(structure))
        {
            return;
        }

        OwnerOf(run).RenderView.MarkInFlightPending(run);
        run.structureRecords.Add(structure, new ULS_LiftStructureRecord
        {
            expectedPosition = expectedPosition,
            doorOpen = structure is Building_Door { Open: true },
            doorOpenPct = structure is Building_Door door ? DoorOpenPctOf(door) : 0f,
        });
        run.ForgetContentSets();
    }

    private static float DoorOpenPctOf(Building_Door door)
    {
        int openTicks = door.TicksToOpenNow;
        if (openTicks <= 0)
        {
            return door.Open ? 1f : 0f;
        }

        int sinceOpen = openTicks - door.TicksTillFullyOpened;
        return Math.Clamp(sinceOpen / (float)openTicks, 0f, 1f);
    }

    internal void AttachMemberViews(ULS_GroupLiftRun run, bool loading = false)
    {
        for (int i = 0; i < run.members.Count; i++)
        {
            run.members[i]?.AttachLiftView(run, loading: loading);
        }
    }

    private static void InvalidateRunPassage(ULS_GroupLiftRun run)
    {
        foreach (Building_LiftController member in run.members)
        {
            member?.InvalidatePassage();
        }
    }

    internal static void UpdatePassageProgress(ULS_GroupLiftRun run, int now, bool? switchingToContainer = null)
    {
        int progress = Building_LiftController.ComputePassageProgress(run, now, switchingToContainer);
        foreach (Building_LiftController member in run.members)
        {
            member?.UpdatePassageProgress(progress);
        }
    }

    private void TickRun(ULS_GroupLiftRun run)
    {
        if (run.settled)
        {
            return;
        }

        if (run.members.Count == 0)
        {
            CompleteRun(run);
            return;
        }

        int now = Find.TickManager.TicksGame;
        int remaining = run.RemainingTicks(now);

        TickStructureIntegrity(run);
        if (run.settled)
        {
            return;
        }

        if (!run.frozen && remaining > 0)
        {
            bool powerCut = AnyMemberLiftPowerCut(run);
            if (powerCut || groupComp.IsGroupDisabled(run.groupId))
            {
                FreezeRun(run, now - 1, powerCut);
                groupComp.CoverDrop.TickCoverExposure(run, now);
                return;
            }
        }

        if (run.frozen)
        {
            groupComp.CoverDrop.TickCoverExposure(run, now);
            if (!ResumeRun(run))
            {
                return;
            }

            now = Find.TickManager.TicksGame;
            remaining = run.RemainingTicks(now);
        }

        if (run.direction == ULS_LiftDirection.Raising)
        {
            UpdateRaiseHold(run, now);
            remaining = run.RemainingTicks(now);
        }

        UpdatePassageProgress(run, now);
        SyncCoverSeal(run, now);
        bool raising = run.direction == ULS_LiftDirection.Raising;
        if (raising)
        {
            groupComp.CoverDrop.TickCoverExposure(run, now);
        }

        bool pathingCurrent = groupComp.LiftContent.ThresholdSwitchLiftSide(run, now);
        if (run.settled)
        {
            return;
        }

        if (!raising)
        {
            groupComp.CoverDrop.TickCoverExposure(run, now);
        }

        remaining = run.RemainingTicks(now);

        for (int i = 0; i < run.members.Count; i++)
        {
            Building_LiftController member = run.members[i];
            if (member is { Spawned: true })
            {
                member.TickLiftView(pathingCurrent);
            }
        }

        if (!run.held)
        {
            groupComp.LiftSound.MaintainRunSound(run);
            if (run.soundTier != ULS_LiftSoundTier.StopOnly && now % ULS_LiftDust.ProcessIntervalTicks == 0 &&
                remaining > 0 && !run.InCoverSegment(now))
            {
                groupComp.LiftDust.EmitLiftDust(run, ULS_LiftDustKind.Process, sinkFraction: null);
            }
        }

        if (remaining <= 0)
        {
            CompleteRun(run);
        }
    }

    private void UpdateRaiseHold(ULS_GroupLiftRun run, int now)
    {
        if (!run.contentInContainer)
        {
            return;
        }

        float lastStepRaised01 = 1f - 1f / Math.Max(1, run.ticksTotal);
        float holdRaised01 = Math.Min(run.ThresholdRaised01, lastStepRaised01);

        if (run.held)
        {
            if (groupComp.LiftContent.RaiseFootprintOccupied(run))
            {
                return;
            }

            run.anchorTick = now;
            SetRunHeld(run, false);
            RecomputeEndTick(run);
            return;
        }

        if (run.Raised01(now) <= holdRaised01 || !groupComp.LiftContent.RaiseFootprintOccupied(run))
        {
            return;
        }

        run.raised01AtAnchor = Math.Clamp(run.Raised01(now - 1), holdRaised01, lastStepRaised01);
        run.anchorTick = now;
        SetRunHeld(run, true);
        RecomputeEndTick(run);
    }

    private void TickStructureIntegrity(ULS_GroupLiftRun run)
    {
        if (run.structureByHolder.Count == 0)
        {
            return;
        }

        using var _1 = new PooledList<Building>(out var lost);
        using var _2 = new PooledHashSet<Building>(out var seen);
        foreach (KeyValuePair<Building_LiftController, Building> pair in run.structureByHolder)
        {
            if (!IsStructureStillInPlace(run, pair.Value) && seen.Add(pair.Value))
            {
                lost.Add(pair.Value);
            }
        }

        for (int i = 0; i < lost.Count; i++)
        {
            Building structure = lost[i];
            using var _3 = new PooledList<Building_LiftController>(out var holders);
            foreach (KeyValuePair<Building_LiftController, Building> pair in run.structureByHolder)
            {
                if (ReferenceEquals(pair.Value, structure))
                {
                    holders.Add(pair.Key);
                }
            }

            for (int j = 0; j < holders.Count; j++)
            {
                DetachHolderFromRun(holders[j]);
            }
        }
    }

    private bool IsStructureStillInPlace(ULS_GroupLiftRun run, Building structure)
    {
        if (run.InContainer(structure))
        {
            return true;
        }

        if (!run.OnMap(structure))
        {
            return false;
        }

        return !run.structureRecords.TryGetValue(structure, out ULS_LiftStructureRecord record) ||
               !record.expectedPosition.IsValid || structure.Position == record.expectedPosition;
    }

    internal void SetRunHeld(ULS_GroupLiftRun run, bool held)
    {
        if (run.held == held)
        {
            return;
        }

        run.held = held;
        InvalidateRunPassage(run);
        UpdatePassageProgress(run, Find.TickManager.TicksGame);
        if (held)
        {
            groupComp.LiftSound.StopRunSound(run, playStop: true);
        }

        for (int i = 0; i < run.members.Count; i++)
        {
            Building_LiftController member = run.members[i];
            if (member is { Spawned: true })
            {
                member.InvalidateGizmoCache();
                ULS_AutoGroupPathing.DirtyPathingForController(groupComp.map, member);
            }
        }

        groupComp.NotifyLiftPhysicalChanged(run.groupId);
    }

    private static void SyncCoverSeal(ULS_GroupLiftRun run, int now)
    {
        float slide01 = run.CoverSlide01(now);
        sbyte side = slide01 <= 0f ? (sbyte)1 : slide01 >= 1f ? (sbyte)2 : (sbyte)0;
        if (side == 0 || side == run.coverSealSide)
        {
            return;
        }

        run.coverSealSide = side;
        for (int i = 0; i < run.members.Count; i++)
        {
            Building_LiftController member = run.members[i];
            if (member is not { Spawned: true })
            {
                continue;
            }

            if (side == 1)
            {
                ULS_PlatformCover.Open(member);
            }
            else
            {
                ULS_PlatformCover.Close(member);
            }
        }
    }

    private static float SettledPlatformDepth(ULS_GroupLiftRun run, ULS_RestPosition restPosition)
    {
        return restPosition == ULS_RestPosition.Lowered ? ULS_LiftPresenter.For(run).SettledPlatformDepth(run) : -1f;
    }

    private static void SettleRest(Building_LiftController member, ULS_RestPosition restPosition, float platformDepth)
    {
        if (member == null)
        {
            return;
        }

        member.restPlatformDepth = platformDepth;
        member.SetRestPosition(restPosition);
        if (!member.Spawned)
        {
            return;
        }

        if (restPosition == ULS_RestPosition.Lowered)
        {
            ULS_PlatformCover.Close(member);
        }
        else
        {
            ULS_PlatformCover.Open(member);
        }
    }

    private void CompleteRun(ULS_GroupLiftRun run)
    {
        if (run.settled)
        {
            return;
        }

        groupComp.LiftDust.EmitLiftDust(run, ULS_LiftDustKind.End, run.direction == ULS_LiftDirection.Lowering ? 1f : 0f);
        SettleRun(run);
        if (run.direction == ULS_LiftDirection.Lowering)
        {
            groupComp.AutoComp?.NotifyDoorGroupOpened(run.groupId);
        }

        groupComp.NotifyLiftPhysicalChanged(run.groupId);
    }

    internal static ULS_RestPosition RestForSide(ULS_GroupLiftRun run)
    {
        return run.contentInContainer ? ULS_RestPosition.Lowered : ULS_RestPosition.Raised;
    }

    internal void CancelRun(ULS_GroupLiftRun run)
    {
        if (run == null || run.settled)
        {
            return;
        }

        SettleRun(run);
        groupComp.NotifyLiftPhysicalChanged(run.groupId);
    }

    private void SettleRun(ULS_GroupLiftRun run)
    {
        ULS_RestPosition restPosition = RestForSide(run);
        float platformDepth = SettledPlatformDepth(run, restPosition);
        if (restPosition == ULS_RestPosition.Lowered)
        {
            groupComp.CoverDrop.LowerInExposedCandidates(run);
        }

        groupComp.RenderView.MarkInFlightPending(run);
        run.settled = true;
        InvalidateRunPassage(run);
        groupComp.NotifyControllerSurfaceChanged();
        ULS_LiftPresenter.NotifyShaftFixturesChanged(run);

        groupComp.RenderView.FlushDeferredMeshDirty(run);
        List<Building_LiftController> members = new List<Building_LiftController>(run.members);
        run.members.Clear();
        run.holders.Clear();
        RemoveRun(run);
        groupComp.LiftSound.StopRunSound(run, playStop: true);

        foreach (Building_LiftController member in members)
        {
            SettleRest(member, restPosition, platformDepth);
        }

        foreach (Building_LiftController member in members)
        {
            member?.DetachLiftView();
        }

        run.structureByHolder.Clear();
        groupComp.RenderView.MarkInFlightPending(run);
        run.structureRecords.Clear();

        foreach (Building_LiftController member in members)
        {
            if (member is { Spawned: true })
            {
                member.TryGetComp<Comp_ULS_ControllerDeck>()?.SyncToLoweredState();
            }
        }

        if (restPosition == ULS_RestPosition.Raised)
        {
            foreach (Building_LiftController member in members)
            {
                member?.ClearLoweredLinkMaskCache();
            }
        }
    }

    internal bool ReverseRun(ULS_GroupLiftRun run)
    {
        using var attachmentBatch = new ULS_StructureTransit.AttachmentBatch();
        if (run == null || run.settled || run.frozen && !ResumeRun(run))
        {
            return false;
        }

        int now = Find.TickManager.TicksGame;
        if (run.direction == ULS_LiftDirection.Raising && run.Raised01(now) <= 0f)
        {
            CancelRun(run);
            return true;
        }

        bool toRaising = run.direction == ULS_LiftDirection.Lowering;

        Reanchor(run, now);
        run.direction = toRaising ? ULS_LiftDirection.Raising : ULS_LiftDirection.Lowering;
        InvalidateRunPassage(run);
        UpdatePassageProgress(run, now);
        SetRunHeld(run, false);
        RecomputeEndTick(run);

        foreach (Building_LiftController member in run.members)
        {
            if (member is { Spawned: true })
            {
                member.OnLiftRunReversed();
                if (toRaising)
                {
                    member.TryGetComp<Comp_ULS_ControllerDeck>()?.OnRaiseStarted();
                }
            }
        }

        if (toRaising)
        {
            TickStructureIntegrity(run);
            run.retryExposed = true;
            groupComp.CoverDrop.TickCoverExposure(run, now);
        }

        if (ULS_LiftRunSound.SoundTierFor(run.RemainingTicks(now)) == ULS_LiftSoundTier.Full)
        {
            groupComp.LiftDust.EmitLiftDust(run, ULS_LiftDustKind.Start, sinkFraction: null);
        }

        groupComp.NotifyLiftPhysicalChanged(run.groupId);
        return true;
    }

    private void FreezeRun(ULS_GroupLiftRun run, int freezeTick, bool powerCut)
    {
        if (run == null || run.settled || run.frozen)
        {
            return;
        }

        Reanchor(run, freezeTick);
        run.frozen = true;
        InvalidateRunPassage(run);
        UpdatePassageProgress(run, freezeTick);

        Building_LiftController messageTarget = null;
        foreach (Building_LiftController member in run.members)
        {
            if (member is { Spawned: true })
            {
                messageTarget ??= member;
                member.OnLiftRunFrozen();
            }
        }

        groupComp.LiftSound.StopRunSound(run, playStop: true);

        if (powerCut && messageTarget != null)
        {
            Building_LiftController.MessageReject("ULS_Message_Lift_Paused", messageTarget);
        }

        groupComp.NotifyLiftPhysicalChanged(run.groupId);
    }

    private bool ResumeRun(ULS_GroupLiftRun run)
    {
        if (run == null || run.settled || !run.frozen || groupComp.IsGroupDisabled(run.groupId))
        {
            return false;
        }

        foreach (Building_LiftController member in run.members)
        {
            if (member is { Spawned: true } && !member.LiftPowerAvailable)
            {
                return false;
            }
        }

        run.anchorTick = Find.TickManager.TicksGame;
        run.frozen = false;
        InvalidateRunPassage(run);
        ApplyRunRate(run);

        foreach (Building_LiftController member in run.members)
        {
            if (member is { Spawned: true })
            {
                member.OnLiftRunResumed();
            }
        }

        groupComp.LiftSound.StartRunSound(run, playStart: true);

        groupComp.NotifyLiftPhysicalChanged(run.groupId);
        groupComp.AutoComp?.NotifyGroupLiftUnfrozen(run.groupId);
        return true;
    }

    internal bool DetachMemberFromRun(Building_LiftController member)
    {
        using var attachmentBatch = new ULS_StructureTransit.AttachmentBatch();
        ULS_GroupLiftRun run = member?.AttachedLiftRun;
        if (run == null || run.settled)
        {
            return false;
        }

        ULS_LiftPresenter.NotifyShaftFixturesChanged(run);
        ULS_RestPosition restPosition = RestForSide(run);
        float platformDepth = SettledPlatformDepth(run, restPosition);
        run.members.Remove(member);
        run.holders.Remove(member);
        RemoveStructureHolderEntries(run, member);
        groupComp.RenderView.NotifyLiftRunChanged(run);
        if (ReferenceEquals(run.soundAnchor, member))
        {
            groupComp.LiftSound.StopRunSound(run, playStop: false);
        }

        SettleRest(member, restPosition, platformDepth);
        member.DetachLiftView();

        if (run.members.Count == 0)
        {
            CompleteRun(run);
        }

        return true;
    }

    internal void DetachHolderFromRun(Building_LiftController holder)
    {
        using var attachmentBatch = new ULS_StructureTransit.AttachmentBatch();
        ULS_GroupLiftRun run = holder?.AttachedLiftRun;
        if (run == null || run.settled || !run.holders.Remove(holder))
        {
            return;
        }

        RemoveStructureHolderEntries(run, holder);
        groupComp.RenderView.NotifyLiftRunChanged(run);
        RefreshRunMembersPassage(run);

        if (run.members.Count == 0)
        {
            CompleteRun(run);
        }
        else
        {
            ULS_LiftPresenter.NotifyShaftFixturesChanged(run);
        }
    }

    private void RefreshRunMembersPassage(ULS_GroupLiftRun run)
    {
        using ULS_AutoGroupPathing.DeferredDirtyScope deferred = ULS_AutoGroupPathing.JoinDeferDirty(groupComp.map);
        for (int i = 0; i < run.members.Count; i++)
        {
            Building_LiftController member = run.members[i];
            if (member is { Spawned: true } && member.RefreshPassageFacts())
            {
                ULS_AutoGroupPathing.NotifyPassageChangedForController(groupComp.map, member);
            }
        }
    }

    private void RemoveStructureHolderEntries(ULS_GroupLiftRun run, Building_LiftController holder)
    {
        Building structure = run.structureByHolder.Remove(holder, out Building mapped)
            ? mapped
            : holder.LoweredEdifice;
        if (structure != null && !run.structureByHolder.ContainsValue(structure))
        {
            groupComp.RenderView.MarkInFlightPending(run);
            run.structureRecords.Remove(structure);
        }

        groupComp.RenderView.NotifyLiftRunChanged(run);
    }

    internal bool DetachStructureForDestroy(Building_LiftController holder, out Building structure)
    {
        structure = null;
        ULS_GroupLiftRun run = holder?.AttachedLiftRun;
        if (run == null || run.settled || !run.structureByHolder.TryGetValue(holder, out structure) ||
            !run.OnMap(structure))
        {
            return false;
        }

        using var _ = new PooledList<Building_LiftController>(out var holders);
        foreach (KeyValuePair<Building_LiftController, Building> pair in run.structureByHolder)
        {
            if (ReferenceEquals(pair.Value, structure))
            {
                holders.Add(pair.Key);
            }
        }

        for (int i = 0; i < holders.Count; i++)
        {
            run.holders.Remove(holders[i]);
            run.structureByHolder.Remove(holders[i]);
            if (ReferenceEquals(run.soundAnchor, holders[i]))
            {
                groupComp.LiftSound.StopRunSound(run, playStop: false);
            }
        }

        groupComp.RenderView.MarkInFlightPending(run);
        run.structureRecords.Remove(structure);
        groupComp.RenderView.NotifyLiftRunChanged(run);
        RefreshRunMembersPassage(run);
        ULS_LiftPresenter.NotifyShaftFixturesChanged(run);
        return true;
    }

    private void RemoveRun(ULS_GroupLiftRun run)
    {
        ULS_PlatformContentDraw.RetireRunCaptures(run);
        groupComp.RenderView.CellIndex.Unregister(run.drawPlan);
        groupComp.RenderView.CellIndex.Unregister(run.cracks);
        groupComp.RenderView.ForgetShadowReachReader(run);
        groupComp.RenderView.ForgetNeighborCastCandidates(run);
        groupComp.RenderView.CellIndex.Unregister(run.neighborSourceMemo);
        if (groupComp.LiftRuns.liftRunsByGroupId.TryGetValue(run.groupId, out ULS_GroupLiftRun current) &&
            ReferenceEquals(current, run))
        {
            groupComp.RenderView.MarkInFlightPending(run);
            groupComp.LiftRuns.liftRunsByGroupId.Remove(run.groupId);
            groupComp.RenderView.NotifyLiftRunChanged(run);
            groupComp.RenderView.CheckInFlightAfterRemoval(run);
        }

        if (run.frozen)
        {
            groupComp.AutoComp?.NotifyGroupLiftUnfrozen(run.groupId);
        }

        ULS_LiftSunShadowDraw.ReleaseRun(run);
    }

    private static bool AnyMemberLiftPowerCut(ULS_GroupLiftRun run)
    {
        foreach (Building_LiftController member in run.members)
        {
            if (member is { Spawned: true } && !member.LiftPowerAvailable)
            {
                return true;
            }
        }

        return false;
    }

    internal void TickLiftRuns()
    {
        if (!groupComp.LiftRuns.liftRunsLoadBound)
        {
            groupComp.LiftRuns.liftRunsLoadBound = true;
            groupComp.LiftRuns.BindLoadedLiftRuns();
        }

        groupComp.Landing.SettleLanding();
        if (groupComp.Landing.pendingRunsByGroupId.Count > 0)
        {
            groupComp.Landing.BindPendingRuns();
        }

        if (groupComp.LiftRuns.liftRunsByGroupId.Count == 0)
        {
            return;
        }

        using var _ = new PooledList<ULS_GroupLiftRun>(out var toTick);
        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.liftRunsByGroupId.Values)
        {
            if (!run.settled)
            {
                toTick.Add(run);
            }
        }

        foreach (ULS_GroupLiftRun run in toTick)
        {
            TickRun(run);
        }
    }
}
