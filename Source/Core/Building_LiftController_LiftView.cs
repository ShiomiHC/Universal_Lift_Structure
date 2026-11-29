namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    private ULS_GroupLiftRun attachedLiftRun;

    private bool pathGridHalfOpenPassable;

    private int pathGridCostBand;

    private int lastShadowBand = -1;

    private int lastShadowCastBand = int.MinValue;

    private bool lastPillarSegment;

    private const int LiftShadowBands = 60;


    internal ULS_GroupLiftRun AttachedLiftRun =>
        attachedLiftRun is { settled: false } ? attachedLiftRun : null;

    private bool TryReadRun(out ULS_GroupLiftRun run, out ULS_LiftDirection direction, out int ticksTotal,
        out int remaining)
    {
        run = AttachedLiftRun;
        if (run == null)
        {
            direction = default;
            ticksTotal = 0;
            remaining = 0;
            return false;
        }

        direction = run.direction;
        ticksTotal = run.ticksTotal;
        remaining = run.RemainingTicks(Find.TickManager.TicksGame);
        return true;
    }

    internal bool InLiftProcess => AttachedLiftRun != null;

    internal ULS_LiftPhase PresentedPhase
    {
        get
        {
            ULS_GroupLiftRun run = AttachedLiftRun;
            if (run == null || ULS_LiftPresentation.AnimationActive)
            {
                return LiftPhase;
            }

            return ULS_ControllerGroupMapComponent.RestForSide(run) == ULS_RestPosition.Lowered
                ? ULS_LiftPhase.Lowered
                : ULS_LiftPhase.Raised;
        }
    }

    internal bool IsRaisingProcess => AttachedLiftRun is { direction: ULS_LiftDirection.Raising };

    internal bool IsLiftFrozen => AttachedLiftRun is { frozen: true };

    internal bool IsLiftHeld => AttachedLiftRun is { held: true, frozen: false };

    internal float GetOpenness01()
    {
        ULS_GroupLiftRun run = AttachedLiftRun;
        if (run == null)
        {
            return CoveringLoweredEdifice != null ? 1f : 0f;
        }

        return run.Openness01(Find.TickManager.TicksGame);
    }

    internal float GetStructureOpenness01()
    {
        ULS_GroupLiftRun run = AttachedLiftRun;
        if (run == null)
        {
            return CoveringLoweredEdifice != null ? 1f : 0f;
        }

        return run.StructureOpenness01(Find.TickManager.TicksGame);
    }

    internal bool IsInPillarSegment =>
        AttachedLiftRun is { } run && run.InPillarSegment(Find.TickManager.TicksGame);

    internal float GetPillarSink01()
    {
        return AttachedLiftRun?.PillarSink01(Find.TickManager.TicksGame) ?? 0f;
    }

    internal int TicksUntilHalfOpenPassable()
    {
        ULS_GroupLiftRun run = AttachedLiftRun;
        if (run == null || run.direction != ULS_LiftDirection.Lowering)
        {
            return 0;
        }

        float distanceRaised01 = run.Raised01(Find.TickManager.TicksGame) - run.ThresholdRaised01;
        return Math.Max(0, (int)Math.Ceiling(distanceRaised01 * (double)run.ticksTotal - 1e-4));
    }

    internal int TicksUntilRaiseSettled()
    {
        return TryReadRun(out _, out ULS_LiftDirection direction, out _, out int remaining) &&
               direction == ULS_LiftDirection.Raising
            ? remaining
            : 0;
    }

    internal int LiftGateRemainingForGuard()
    {
        return TryReadRun(out _, out _, out _, out int remaining) ? remaining : 0;
    }

    internal string LiftGateStateForGuard()
    {
        bool hasSchedule = TryReadRun(out _, out ULS_LiftDirection direction, out int total, out int remaining);
        return ULS_LogText.Format("ULS_Log_Frag_LiftController_GateStateForGuard",
            hasSchedule ? direction.ToString() : ULS_LogText.Format("ULS_Log_Frag_LiftController_NoSchedule"),
            hasSchedule ? total.ToString() : "-",
            hasSchedule ? remaining.ToString() : "-",
            GetOpenness01().ToString("0.00"),
            InLiftProcess,
            IsLiftFrozen,
            HasLoweredEdifice,
            LiftPowerAvailable);
    }

    private int passageLiftTicksEstimate = ULS_LiftDuration.PlatformTicks(ULS_LiftDuration.DefaultPlatformHeight);

    private ThingDef passageLoweredDef;

    private bool passageLoweredDoorOpen;

    private float passageStructureHeight = ULS_LiftDuration.DefaultPlatformHeight;

    internal int PassageLiftTicksEstimate => passageLiftTicksEstimate;

    internal ThingDef PassageLoweredDef => passageLoweredDef;

    internal bool PassageLoweredDoorOpen => passageLoweredDoorOpen;

    internal float PassageStructureHeight => passageStructureHeight;

    internal bool PassageHasLowered => passageLoweredDef != null;

    internal float PassageOpenness01()
    {
        ULS_GroupLiftRun run = AttachedLiftRun;
        if (run == null)
        {
            return passageLoweredDef != null ? 1f : 0f;
        }

        return run.Openness01(Find.TickManager.TicksGame);
    }

    internal float PassageStructureOpenness01()
    {
        ULS_GroupLiftRun run = AttachedLiftRun;
        if (run == null)
        {
            return passageLoweredDef != null ? 1f : 0f;
        }

        return run.StructureOpenness01(Find.TickManager.TicksGame);
    }

    private Building CurrentPassageLowered(out bool doorOpen)
    {
        ULS_GroupLiftRun run = AttachedLiftRun;
        Building covering = CoveringEdifice();
        doorOpen = run != null
            ? covering != null && run.DoorOpenFor(covering)
            : covering is Building_Door { Open: true };
        return covering;
    }

    internal bool PassageFactsStale(out string detail)
    {
        Building lowered = CurrentPassageLowered(out bool doorOpen);
        if (lowered?.def == passageLoweredDef && doorOpen == passageLoweredDoorOpen)
        {
            detail = null;
            return false;
        }

        detail = ULS_LogText.Format("ULS_Log_Frag_LiftController_PassageFactsStale",
            (object)passageLoweredDef?.defName ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_Empty"),
            passageLoweredDoorOpen ? ULS_LogText.Format("ULS_Log_Frag_LiftController_DoorOpen") : "",
            (object)lowered?.def.defName ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_Empty"),
            doorOpen ? ULS_LogText.Format("ULS_Log_Frag_LiftController_DoorOpen") : "");
        return true;
    }

    internal void NotifyPassageCoverageChanged()
    {
        RefreshPassageFacts();
        InvalidateGizmoCache();
        ULS_AutoGroupPathing.NotifyPassageChangedForController(Map, this);
    }

    internal bool RefreshPassageFacts()
    {
        ThingDef previousDef = passageLoweredDef;
        bool previousDoorOpen = passageLoweredDoorOpen;
        Building lowered = CurrentPassageLowered(out passageLoweredDoorOpen);
        passageLoweredDef = lowered?.def;

        Map map = Map;
        Thing subject = map == null ? null : map.edificeGrid[Position] ?? lowered;
        passageLiftTicksEstimate = EstimateLiftTicksFor(subject);
        passageStructureHeight = subject == null
            ? ULS_LiftDuration.DefaultPlatformHeight
            : ULS_LiftDuration.PlatformHeight(subject);
        return previousDef != passageLoweredDef || previousDoorOpen != passageLoweredDoorOpen;
    }

    internal int EstimateLiftTicksForCurrentEdifice()
    {
        Map map = Map;
        return EstimateLiftTicksFor(map == null ? null : map.edificeGrid[Position] ?? CoveringLoweredEdifice);
    }

    private int EstimateLiftTicksFor(Thing subject)
    {
        if (Map == null)
        {
            return ULS_LiftDuration.PlatformTicks(ULS_LiftDuration.DefaultPlatformHeight);
        }

        int baseTicks = subject == null
            ? ULS_LiftDuration.PlatformTicks(ULS_LiftDuration.DefaultPlatformHeight)
            : Math.Max(CalculateLiftTicks(subject),
                ULS_LiftDuration.PlatformTicks(ULS_LiftDuration.PlatformHeight(subject)));
        int floorTicks = CalculateLiftFloorTicks(subject);

        int wallTicks = ULS_LiftDuration.TicksAtSpeed(baseTicks, floorTicks, PowerBlockSpeedFactor);

        int span = GroupComp?.GroupCoverSpan(ControllerGroupId) ?? 1;
        return wallTicks + ULS_GroupLiftRun.CoverTicksFor(wallTicks, span) +
               (Comp_ULS_ControllerDeck.IsWaterVariant(this)
                   ? ULS_GroupLiftRun.PillarTicksFor(wallTicks)
                   : 0);
    }

    internal bool TryGetLiftRaised01(out float raised01, out bool isRaising)
    {
        ULS_GroupLiftRun run = AttachedLiftRun;
        if (run == null)
        {
            raised01 = 0f;
            isRaising = false;
            return false;
        }

        raised01 = run.Raised01(Find.TickManager.TicksGame);
        isRaising = run.direction == ULS_LiftDirection.Raising;
        return true;
    }

    internal static int CalculateLiftTicks(Thing thing)
    {
        return thing == null
            ? ULS_LiftDuration.PlatformTicks(ULS_LiftDuration.DefaultPlatformHeight)
            : ULS_LiftDuration.CalculateStructureTicks(thing);
    }

    internal static int CalculateLiftFloorTicks(Thing thing)
    {
        return thing == null ? ULS_LiftDuration.DefaultFloorTicks : ULS_LiftDuration.FloorTicks(thing);
    }

    internal void AttachLiftView(ULS_GroupLiftRun run, Building_LiftController inheritFrom = null,
        bool loading = false)
    {
        attachedLiftRun = run;
        if (Spawned)
        {
            GroupComp?.NotifyControllerSurfaceChanged();
        }

        if (inheritFrom != null)
        {
            pathGridHalfOpenPassable = inheritFrom.pathGridHalfOpenPassable;
            pathGridCostBand = inheritFrom.pathGridCostBand;
            lastShadowBand = inheritFrom.lastShadowBand;
            lastShadowCastBand = inheritFrom.lastShadowCastBand;
            lastPillarSegment = inheritFrom.lastPillarSegment;
        }
        else
        {
            int now = Find.TickManager.TicksGame;
            pathGridHalfOpenPassable = run.Openness01(now) >= ULS_AutoGroupPathing.PassThroughThreshold01;
            pathGridCostBand = ULS_CellPassage.CostBandKey(run.InPillarSegment(now), 1f - GetStructureOpenness01(),
                GetPillarSink01());
            lastPillarSegment = run.InPillarSegment(now);
        }

        NotifyPowerDemandChanged();

        Map map = Map;
        InvalidateGizmoCache();
        RefreshPassageFacts();
        ULS_AutoGroupPathing.DirtyPathingForController(map, this);

        lastShadowBand = loading || !ULS_LiftPresentation.AnimationActive
            ? -1
            : LiftShadowBandKey();
        DirtyLiftShadowMesh();

        if (run.direction == ULS_LiftDirection.Raising && !loading)
        {
            MaterializeLowered();
        }

        DirtyLoweredGhost();
        if (lastPillarSegment)
        {
            DirtyPillarNeighborhood();
        }

        if (run.direction == ULS_LiftDirection.Raising)
        {
            this.TryGetComp<Comp_ULS_ControllerDeck>()?.OnRaiseStarted();
        }
    }

    internal void TickLiftView(float openness01, bool pathingCurrent)
    {
        int now = Find.TickManager.TicksGame;
        ULS_GroupLiftRun run = AttachedLiftRun;

        bool halfOpenNow = openness01 >= ULS_AutoGroupPathing.PassThroughThreshold01;
        bool crossedPassThrough = halfOpenNow != pathGridHalfOpenPassable;
        if (crossedPassThrough)
        {
            pathGridHalfOpenPassable = halfOpenNow;
            if (!pathingCurrent)
            {
                ULS_AutoGroupPathing.NotifyPassageChangedForController(Map, this);
            }
        }

        bool pillarNow = run != null && run.InPillarSegment(now);
        if (pillarNow != lastPillarSegment)
        {
            lastPillarSegment = pillarNow;
            DirtyLiftSegmentTransition();
            if (run != null)
            {
                ULS_LiftPresenter.NotifyShaftFixturesChanged(run);
            }

            DirtyPillarNeighborhood();
        }

        int costBand = ULS_CellPassage.CostBandKey(pillarNow, 1f - GetStructureOpenness01(), GetPillarSink01());
        if (crossedPassThrough)
        {
            pathGridCostBand = costBand;
        }
        else if (costBand != pathGridCostBand)
        {
            pathGridCostBand = costBand;
            if (!pathingCurrent)
            {
                ULS_AutoGroupPathing.DirtyPathCostForController(Map, this);
            }
        }

        if (Map != Find.CurrentMap)
        {
            return;
        }

        if (!ULS_LiftPresentation.AnimationActive)
        {
            lastShadowBand = -1;
            return;
        }

        int band = LiftShadowBandKey();
        int castBand = ULS_LiftClipRenderer.ShadowCastBand();
        if (band != lastShadowBand || castBand != lastShadowCastBand)
        {
            lastShadowBand = band;
            lastShadowCastBand = castBand;
            GroupComp?.NotifyLiftSunShadowChanged(attachedLiftRun);
        }
    }

    internal void CatchUpLiftShadow()
    {
        if (!ULS_LiftPresentation.AnimationActive)
        {
            lastShadowBand = -1;
            return;
        }

        lastShadowBand = LiftShadowBandKey();
        lastShadowCastBand = ULS_LiftClipRenderer.ShadowCastBand();
        GroupComp?.NotifyLiftSunShadowChanged(attachedLiftRun);
    }

    private void DirtyLiftSegmentTransition()
    {
        Map map = Map;
        if (map == null)
        {
            return;
        }

        bool ownsGround = attachedLiftRun?.ownsGround == true;
        CellRect footprint = TryGetHeldFootprint(out CellRect held) ? held.Encapsulate(this.OccupiedRect()) : this.OccupiedRect();
        foreach (IntVec3 cell in footprint)
        {
            if (cell.InBounds(map))
            {
                map.mapDrawer.MapMeshDirty(cell, MapMeshFlagDefOf.Buildings, regenAdjacentCells: true,
                    regenAdjacentSections: false);
                if (ownsGround)
                {
                    map.mapDrawer.MapMeshDirty(cell, ULS_ControllerGroupMapComponent.GroundFlags,
                        regenAdjacentCells: true, regenAdjacentSections: false);
                }
            }
        }

        foreach (IntVec3 cell in this.OccupiedRect())
        {
            if (cell.InBounds(map))
            {
                map.mapDrawer.MapMeshDirty(cell, MapMeshFlagDefOf.Things, regenAdjacentCells: false,
                    regenAdjacentSections: false);
            }
        }

        GroupComp?.NotifyLiftSunShadowChanged(attachedLiftRun);
    }

    private void DirtyPillarNeighborhood()
    {
        Map map = Map;
        if (map == null || !Comp_ULS_ControllerDeck.IsWaterVariant(this))
        {
            return;
        }

        map.mapDrawer.MapMeshDirty(Position, (ulong)MapMeshFlagDefOf.Things | (ulong)MapMeshFlagDefOf.Terrain,
            regenAdjacentCells: true, regenAdjacentSections: false);
        IntVec3 anchor = Position;
        foreach (IntVec3 cell in this.OccupiedRect())
        {
            if (cell != anchor && cell.InBounds(map))
            {
                map.mapDrawer.MapMeshDirty(cell,
                    (ulong)MapMeshFlagDefOf.Things | (ulong)MapMeshFlagDefOf.Terrain,
                    regenAdjacentCells: true, regenAdjacentSections: false);
            }
        }
    }

    private int LiftShadowBandKey()
    {
        ULS_GroupLiftRun run = AttachedLiftRun;
        TryGetLiftVisible01(out float visible01);
        return LiftShadowBandFor(ULS_LiftPresenter.For(run).SunShadow01(run, this, visible01)) *
               (ULS_LiftClipRenderer.VisibleSteps + 1) + LiftShaftDepthBand();
    }

    private int LiftShaftDepthBand()
    {
        return TryGetLiftVisible01(out float visible01) ? ULS_LiftClipRenderer.StepFor(visible01) : 0;
    }

    private static int LiftShadowBandFor(float shadow01)
    {
        return Math.Clamp((int)MathF.Floor(shadow01 * LiftShadowBands), 0, LiftShadowBands);
    }

    internal float GetLiftSunShadow01()
    {
        ULS_GroupLiftRun run = AttachedLiftRun;
        if (run == null || !TryGetHeldStructure(out Building held, out _) ||
            !TryGetLiftVisible01(out float visible01) ||
            !ULS_GroupSinkSources.TryGetStructureSink(run, held, out float ownSinkPerHiddenUnit, out _))
        {
            return Math.Clamp(1f - GetStructureOpenness01(), 0f, 1f);
        }

        float ownTotal = ownSinkPerHiddenUnit * (1f - ULS_LiftClipRenderer.LoweredLevel);
        float drop = ULS_LiftClipRenderer.GroupSinkCurve(run).Drop(visible01);
        return ownTotal > 0f ? Math.Clamp(1f - drop / ownTotal, 0f, 1f) : 0f;
    }

    internal void DetachLiftView()
    {
        CellRect shadowFootprint = default;
        Building heldStructure = null;
        bool hadShadowFootprint = attachedLiftRun != null && TryGetHeldStructure(out heldStructure, out shadowFootprint);
        bool wasPillarSegment = lastPillarSegment;
        bool ownedGround = attachedLiftRun?.ownsGround == true;
        bool wasInFlight = AttachedLiftRun != null;

        attachedLiftRun = null;
        if (wasInFlight && Spawned)
        {
            GroupComp?.NotifyControllerSurfaceChanged();
        }

        pathGridHalfOpenPassable = false;
        lastShadowBand = -1;
        lastShadowCastBand = int.MinValue;
        lastPillarSegment = false;

        NotifyPowerDemandChanged();
        InvalidateGizmoCache();

        Map map = Map;
        if (map == null)
        {
            return;
        }

        CellRect selfDirty = hadShadowFootprint ? shadowFootprint : this.OccupiedRect();
        GroupComp?.DirtyStructureAppearance(selfDirty,
            thingsAdjacent: ownedGround || ULS_ControllerGroupMapComponent.MayToggleShown(this),
            buildingsAdjacent: ULS_ControllerGroupMapComponent.CastsNeighborEdgeShadow(heldStructure));
        DirtyLoweredGhost();

        if (ownedGround)
        {
            foreach (IntVec3 cell in selfDirty)
            {
                if (cell.InBounds(map))
                {
                    map.mapDrawer.MapMeshDirty(cell, ULS_ControllerGroupMapComponent.GroundFlags,
                        regenAdjacentCells: true, regenAdjacentSections: false);
                }
            }
        }

        if (wasPillarSegment)
        {
            DirtyPillarNeighborhood();
        }

        RefreshPassageFacts();
        ULS_AutoGroupPathing.DirtyPathingForController(map, this);
    }

    internal void OnLiftRunFrozen()
    {
        InvalidateGizmoCache();
        ULS_AutoGroupPathing.DirtyPathingForController(Map, this);
        CatchUpLiftShadow();
    }

    internal void OnLiftRunResumed()
    {
        InvalidateGizmoCache();
        NotifyPowerDemandChanged();
        ULS_AutoGroupPathing.DirtyPathingForController(Map, this);
    }

    internal void OnLiftRunReversed()
    {
        InvalidateGizmoCache();
        ULS_AutoGroupPathing.DirtyPathingForController(Map, this);
    }

    internal void FinalizeRaisedStructure()
    {
        Map map = Map;
        if (!Spawned || map == null || !HasLoweredEdifice)
        {
            return;
        }

        TmpFinalizeHits.Clear();
        ULS_LandingConflict.CollectFootprintHits(map, this, pawnsBlock: false, TmpFinalizeHits);
        if (TmpFinalizeHits.Count == 0)
        {
            RaiseNoMessage(map);
            return;
        }

        (IntVec3 hitCell, Thing blocker) = TmpFinalizeHits[0];
        TmpFinalizeHits.Clear();
        ULS_LogText.Report("ULS_Log_Error_Gameplay_LiftController_LandingConflictKeptLowered", controllerGroupId, Position, hitCell,
            blocker.ToString());
    }

    [ULS_ScratchBuffer]
    private static readonly List<(IntVec3 cell, Thing blocker)> TmpFinalizeHits = new();

    private void DirtyLiftShadowMesh()
    {
        Map map = Map;
        if (map == null)
        {
            return;
        }

        bool hasShadow = TryGetLiftShadowFootprint(out Building lowered, out CellRect shadowFootprint);
        bool adjacent = hasShadow && ULS_ControllerGroupMapComponent.CastsNeighborEdgeShadow(lowered);
        foreach (IntVec3 cell in this.OccupiedRect())
        {
            if (cell.InBounds(map))
            {
                map.mapDrawer.MapMeshDirty(cell, MapMeshFlagDefOf.Buildings, adjacent, regenAdjacentSections: false);
            }
        }

        if (hasShadow)
        {
            foreach (IntVec3 shadowCell in shadowFootprint)
            {
                if (shadowCell.InBounds(map))
                {
                    map.mapDrawer.MapMeshDirty(shadowCell, MapMeshFlagDefOf.Buildings, adjacent,
                        regenAdjacentSections: false);
                }
            }
        }
    }

    internal bool TryGetLiftShadowFootprint(out Building lowered, out CellRect footprint)
    {
        lowered = null;
        footprint = default;
        ULS_GroupLiftRun run = AttachedLiftRun;
        if (run == null || IsInPillarSegment || !TryGetHeldStructure(out lowered, out _) ||
            !run.TryGetStructureDrawPose(lowered, out IntVec3 cell, out Rot4 rot))
        {
            return false;
        }

        footprint = GenAdj.OccupiedRect(cell, rot, lowered.def.Size);
        return true;
    }

    internal bool TryGetHeldFootprint(out CellRect footprint)
    {
        return TryGetHeldStructure(out Building _, out footprint);
    }

    private bool TryGetHeldStructure(out Building lowered, out CellRect footprint)
    {
        lowered = null;
        footprint = default;

        Building held = GroupComp?.StructureFor(this) ?? LoweredEdifice;
        if (held == null || held.def == null)
        {
            return false;
        }

        lowered = held;
        ULS_GroupLiftRun run = AttachedLiftRun;
        if (run != null && !run.contentInContainer)
        {
            footprint = GenAdj.OccupiedRect(held.Position, held.Rotation, held.def.Size);
            return true;
        }

        footprint = GenAdj.OccupiedRect(LoweredAnchor, LoweredRotation, held.def.Size);
        return true;
    }

}
