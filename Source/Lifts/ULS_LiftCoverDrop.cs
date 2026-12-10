namespace Universal_Lift_Structure;

internal sealed class ULS_LiftCoverDrop
{
    private readonly ULS_ControllerGroupMapComponent groupComp;

    internal ULS_LiftCoverDrop(ULS_ControllerGroupMapComponent groupComp)
    {
        this.groupComp = groupComp;
    }

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LoweredRecord> coveringScratch = new List<ULS_LoweredRecord>();

    internal bool IsDropCandidate(Thing thing, ULS_GroupLiftRun run)
    {
        if (thing is not { Spawned: true } || run.settled || !run.MemberCells.Contains(thing.Position))
        {
            return false;
        }

        if (thing is Pawn or Corpse)
        {
            if (!ULS_LoweredContents.WouldCollectDef(thing.def) || !FootprintInside(thing, run.MemberCells))
            {
                return false;
            }
        }
        else if (!ULS_LoweredContents.IsContentKind(thing) ||
                 !ULS_LoweredContents.ShouldCollect(thing, run.MemberCells, run.StructureSet))
        {
            return false;
        }

        return !run.contentInContainer || !IsLandingConflict(thing);
    }

    internal static bool OnTray(Thing thing, ULS_GroupLiftRun run, int now)
    {
        return !run.contentInContainer || run.FootprintExposed(thing, now);
    }

    internal bool IsTrayBound(Thing thing, ULS_GroupLiftRun run, int now)
    {
        return OnTray(thing, run, now) && IsDropCandidate(thing, run);
    }

    private bool IsLandingConflict(Thing thing)
    {
        coveringScratch.Clear();
        foreach (IntVec3 cell in thing.OccupiedRect())
        {
            ULS_ControllerContainers.RecordsCovering(groupComp.map, cell, coveringScratch);
        }

        bool conflict = false;
        for (int i = 0; i < coveringScratch.Count && !conflict; i++)
        {
            ULS_LoweredRecord record = coveringScratch[i];
            if (record.thing is not { } lowered || !ULS_LoweredContents.IsStructure(lowered))
            {
                continue;
            }

            bool pawnsBlock = ULS_LoweredContents.IsEdificeThing(lowered) && lowered is Building building &&
                              ULS_Utility.TryGetControllerAt(groupComp.map, ULS_LoweredPlacement.Anchor(record),
                                  out Building_LiftController holder) &&
                              ULS_LandingConflict.PawnsBlock(holder, building);
            conflict = ULS_LandingConflict.Blocks(lowered.def, pawnsBlock, thing);
        }

        coveringScratch.Clear();
        return conflict;
    }

    private static bool FootprintInside(Thing thing, HashSet<IntVec3> cells)
    {
        foreach (IntVec3 cell in thing.OccupiedRect())
        {
            if (!cells.Contains(cell))
            {
                return false;
            }
        }

        return true;
    }

    [ULS_ScratchBuffer]
    private static readonly List<IntVec3> flipScratch = new List<IntVec3>();

    internal void TickCoverExposure(ULS_GroupLiftRun run, int now)
    {
        float offset = run.CoverOffsetQ(now);
        float synced = run.exposureSyncedOffsetQ;
        run.exposureSyncedOffsetQ = offset;
        if (float.IsNaN(synced) || offset == synced)
        {
            return;
        }

        flipScratch.Clear();
        run.CollectExposureFlips(synced, offset, flipScratch);
        if (offset < synced && flipScratch.Count > 0)
        {
            LowerInCandidatesAt(run, flipScratch);
        }

        if (flipScratch.Count > 0 && ULS_LiftPresentation.AnimationActive)
        {
            DirtyFlippedCandidates(run, flipScratch);
        }

        flipScratch.Clear();
    }

    private void DirtyFlippedCandidates(ULS_GroupLiftRun run, List<IntVec3> cells)
    {
        for (int i = 0; i < cells.Count; i++)
        {
            List<Thing> things = groupComp.map.thingGrid.ThingsListAtFast(cells[i]);
            for (int j = 0; j < things.Count; j++)
            {
                Thing thing = things[j];
                if (thing is not (Pawn or Corpse) && IsDropCandidate(thing, run))
                {
                    groupComp.map.mapDrawer.MapMeshDirty(thing.Position, MapMeshFlagDefOf.Things);
                }
            }
        }
    }

    private void LowerInCandidatesAt(ULS_GroupLiftRun run, List<IntVec3> cells)
    {
        using var _1 = new PooledList<Thing>(out var contents);
        using var _2 = new PooledHashSet<Thing>(out var seen);
        for (int c = 0; c < cells.Count; c++)
        {
            List<Thing> things = groupComp.map.thingGrid.ThingsListAtFast(cells[c]);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (seen.Add(thing) && IsDropCandidate(thing, run))
                {
                    contents.Add(thing);
                }
            }
        }

        using ULS_AutoGroupPathing.DeferredDirtyScope deferred = ULS_AutoGroupPathing.DeferDirty(groupComp.map);
        using ULS_ControllerContainerMapComponent.ContentBatchScope contentBatch =
            ULS_ControllerContainerMapComponent.For(groupComp.map)?.BeginContentBatch() ?? default;
        ULS_LoweredContents.DestroyLooseFiresAt(groupComp.map, cells);
        if (contents.Count == 0)
        {
            return;
        }

        contents.Sort(ULS_LoweredContents.CompareLowerInOrder);
        using var _3 = new PooledList<ULS_ContentDrawPose>(out var poses);
        for (int i = 0; i < contents.Count; i++)
        {
            poses.Add(ULS_LoweredContents.IsContentKind(contents[i])
                ? ULS_PlatformContentDraw.CapturePose(contents[i])
                : default);
        }

        using var _4 = new PooledList<ULS_LoweredRecord>(out var nested);
        using var _5 = new PooledList<Pawn>(out var pendingCommits);
        Thing_ULS_ControllerContainer batch = Thing_ULS_ControllerContainer.Create();
        using Thing_ULS_ControllerContainer.HoldOpenScope _6 = batch.HoldOpen();
        using ULS_LiftRenderView.ThresholdMeshDirtyScope _7 = groupComp.RenderView.BeginThresholdMeshDirtyScope(run);
        for (int i = 0; i < contents.Count; i++)
        {
            Thing content = contents[i];
            if (content.Destroyed || !content.Spawned)
            {
                continue;
            }

            nested.Clear();
            if (!ULS_Utility.TryGetControllerAt(groupComp.map, content.Position, out Building_LiftController holder) ||
                !holder.LowerInThing(content, batch, IntVec3.Invalid, out ULS_LoweredRecord record, nested, pendingCommits))
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_LiftRun_LowerInContentFailed", run.groupId,
                    ULS_LogText.Format("ULS_Log_Frag_LiftRun_LowerInAtCoverClose"),
                    ULS_LogText.Format("ULS_Log_Frag_LiftRun_ContentLowerInRejected", content.LabelCap, content.Position),
                    ULS_LogText.Format("ULS_Log_Frag_LiftRun_LowerInLeftInPlace"));
                continue;
            }

            for (int k = 0; k < nested.Count; k++)
            {
                ULS_PlatformContentDraw.MoveCaptureToRecord(run, nested[k].thing, nested[k]);
            }

            ULS_PlatformContentDraw.MoveCaptureToRecord(run, content, record);
            if (poses[i].captured)
            {
                poses[i].WriteTo(record);
            }
        }

        for (int i = 0; i < pendingCommits.Count; i++)
        {
            Building_LiftController.CommitLoweredPawn(pendingCommits[i]);
        }

        groupComp.NotifyLiftPhysicalChanged(run.groupId);
    }

    internal void LowerInExposedCandidates(ULS_GroupLiftRun run)
    {
        int now = Find.TickManager.TicksGame;
        using var _ = new PooledList<IntVec3>(out var cells);
        foreach (IntVec3 cell in run.MemberCells)
        {
            if (run.CellExposed(cell, now))
            {
                cells.Add(cell);
            }
        }

        if (cells.Count > 0)
        {
            LowerInCandidatesAt(run, cells);
        }
    }
}
