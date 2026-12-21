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

        return !IsLandingConflict(thing);
    }

    internal static bool OnTray(Thing thing, ULS_GroupLiftRun run, int now)
    {
        return run.FootprintExposed(thing, now);
    }

    internal bool IsTrayBound(Thing thing, ULS_GroupLiftRun run, int now)
    {
        return OnTray(thing, run, now) && IsDropCandidate(thing, run);
    }

    internal bool OnExposedPlatform(Thing thing, ULS_GroupLiftRun run) =>
        !run.contentInContainer ||
        (OnTray(thing, run, Find.TickManager.TicksGame) && !IsLandingConflict(thing));

    internal bool IsLandingConflict(Thing thing) => IsLandingConflict(thing, thing.OccupiedRect());

    internal bool IsLandingConflict(Thing thing, CellRect footprint)
    {
        coveringScratch.Clear();
        bool vehicle = ULS_LandingConflict.IsVehicle(thing);
        foreach (IntVec3 cell in footprint)
        {
            if (vehicle && cell.InBounds(groupComp.map) && groupComp.map.edificeGrid[cell] is { } building &&
                ULS_LandingConflict.Blocks(building.def, false, thing))
            {
                coveringScratch.Clear();
                return true;
            }

            ULS_ControllerContainers.RecordsCovering(groupComp.map, cell, ULS_TrayScope.Current, coveringScratch);
        }

        bool conflict = false;
        for (int i = 0; i < coveringScratch.Count && !conflict; i++)
        {
            ULS_LoweredRecord record = coveringScratch[i];
            if (record.thing is not { } lowered || lowered == thing ||
                !(vehicle ? ULS_LoweredContents.IsStructure(lowered) : ULS_LiftRunContent.FollowsThreshold(lowered)))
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

    internal void TickCoverExposure(ULS_GroupLiftRun run, int now)
    {
        using var _1 = new PooledList<IntVec3>(out var opened);
        using var _2 = new PooledList<IntVec3>(out var closed);
        run.SyncExposure(now, opened, closed);
        run.retryExposed = false;
        if (run.contentInContainer && (opened.Count + closed.Count > 0 || run.reconcileLanding))
        {
            Transfer(run, opened, closed, now);
        }

        run.reconcileLanding = false;
        if (ULS_LiftPresentation.AnimationActive(groupComp.map))
        {
            DirtyFlippedCandidates(run, opened);
            DirtyFlippedCandidates(run, closed);
        }
    }

    private void Transfer(ULS_GroupLiftRun run, List<IntVec3> opened, List<IntVec3> closed, int now)
    {
        using var deferred = ULS_AutoGroupPathing.DeferDirty(groupComp.map);
        using var contentBatch = ULS_ControllerContainerMapComponent.For(groupComp.map)?.BeginContentBatch() ?? default;
        bool moved = opened is { Count: > 0 } && groupComp.LiftContent.RaiseCoverBatches(run, opened, now);

        if (closed.Count > 0 || run.reconcileLanding)
        {
            moved |= groupComp.LiftContent.LowerCoverBatches(run, closed);
            ULS_LoweredContents.DestroyLooseFiresAt(groupComp.map, closed);
        }

        contentBatch.Dispose();
        if (moved)
        {
            groupComp.LiftContent.RefreshContent(run);
        }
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
                    groupComp.Dirty.Cover(thing);
                }
            }
        }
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
            Transfer(run, null, cells, now);
        }
    }
}
