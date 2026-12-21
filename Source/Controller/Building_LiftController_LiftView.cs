namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    private ULS_GroupLiftRun attachedLiftRun;

    internal sealed class PassageResult(ULS_CellPassage value)
    {
        internal readonly ULS_CellPassage wall = value;
        internal ULS_CellPassage value => wall.General;

        internal bool Matches(in ULS_CellPassage fresh) => wall.Matches(fresh) && value.Matches(fresh.General);
    }

    private PassageResult passageResult;

    internal PassageResult CachedPassage
    {
        get => System.Threading.Volatile.Read(ref passageResult);
        set => System.Threading.Volatile.Write(ref passageResult, value);
    }

    internal void InvalidatePassage() => CachedPassage = null;

    private volatile int passageProgress;

    private int lastNotifiedProgress;

    internal int PassageProgress => passageProgress;

    internal static bool HalfOpenAt(int progress) => progress < 0;

    internal static int BandKeyAt(int progress) => progress & int.MaxValue;

    internal static int ComputePassageProgress(ULS_GroupLiftRun run, int now, bool? switchingToContainer = null)
    {
        int key = ULS_CellPassage.CostBandKey(run.InPillarSegment(now), run.StructureHeight01(now),
            run.PillarSink01(now));
        return (switchingToContainer ?? run.contentInContainer) ? key | int.MinValue : key;
    }

    internal void UpdatePassageProgress(int progress)
    {
        if (passageProgress != progress)
        {
            passageProgress = progress;
            InvalidatePassage();
        }
    }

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

    internal int TicksUntilSettled() => AttachedLiftRun?.RemainingTicks(Find.TickManager.TicksGame) ?? 0;

    internal ULS_LiftPhase PresentedPhase
    {
        get
        {
            ULS_GroupLiftRun run = AttachedLiftRun;
            if (run == null || ULS_LiftPresentation.AnimationActive(Map))
            {
                return LiftPhase;
            }

            return ULS_LiftRunDriver.RestForSide(run) == ULS_RestPosition.Lowered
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

    internal Building PassageStructureOnMap { get; private set; }

    private Building StructureOnMap(Building covering)
    {
        if (AttachedLiftRun is { } run)
        {
            return run.OnMap(covering) ? covering : null;
        }

        return covering == null && RestPosition == ULS_RestPosition.Raised ? Map?.edificeGrid[Position] : null;
    }

    private bool passageLoweredDoorOpen;

    private float passageStructureHeight = ULS_LiftDuration.DefaultPlatformHeight;

    internal int PassageLiftTicksEstimate => passageLiftTicksEstimate;

    internal ThingDef PassageLoweredDef => passageLoweredDef;

    internal bool PassageLoweredDoorOpen => passageLoweredDoorOpen;

    internal float PassageStructureHeight => passageStructureHeight;

    internal bool PassageHasLowered => passageLoweredDef != null;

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
        bool sameLowered = lowered?.def == passageLoweredDef && doorOpen == passageLoweredDoorOpen;
        Building structureOnMap = StructureOnMap(lowered);
        if (sameLowered && structureOnMap != PassageStructureOnMap)
        {
            detail = ULS_LogText.Format("ULS_Log_Frag_LiftController_StructureOnMapStale",
                (object)PassageStructureOnMap?.ToString() ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_Empty"),
                (object)structureOnMap?.ToString() ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_Empty"));
            return true;
        }

        if (sameLowered)
        {
            var (candidate, noStanding) = PassageRestrictions(lowered, doorOpen);
            if (noStanding != PassageNoStanding || candidate != passagePassThroughCandidate ||
                candidate != GroupComp.PassThroughCandidateAt(Position, out _))
            {
                detail = ULS_LogText.Format("ULS_Log_Frag_LiftController_PassThroughStale");
                return true;
            }

            float current = PassageHeight(Map?.edificeGrid[Position] ?? lowered);
            if (current != passageStructureHeight)
            {
                detail = ULS_LogText.Format("ULS_Log_Frag_LiftController_HeightStale", passageStructureHeight, current);
                return true;
            }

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

    private static float PassageHeight(Thing subject) => subject == null
        ? ULS_LiftDuration.DefaultPlatformHeight
        : ULS_LiftDuration.PlatformHeight(subject);

    internal void NotifyPassageCoverageChanged()
    {
        RefreshPassageFacts();
        InvalidateGizmoCache();
        ULS_AutoGroupPathing.NotifyPassageChangedForController(Map, this);
    }

    private bool passagePassThroughCandidate;

    internal bool PassagePassThroughCandidate => passagePassThroughCandidate;

    internal bool PassageNoStanding { get; private set; }

    private (bool passThroughOnly, bool noStanding) PassageRestrictions(Building covering, bool doorOpen)
    {
        if (AttachedLiftRun is not { } run || !Spawned)
        {
            return default;
        }

        bool collects = UniversalLiftStructureMod.Settings.lowerPawns;
        bool displaces = DisplacesPawn(run, covering, doorOpen);
        return (collects && !displaces, collects || displaces);
    }

    private bool DisplacesPawn(ULS_GroupLiftRun run, Building covering, bool doorOpen)
    {
        if (covering != null && ULS_LandingConflict.BlocksPawn(covering.def, covering is Building_Door && !doorOpen))
        {
            return true;
        }

        if (ULS_ControllerContainerMapComponent.For(Map)?.CoveringAt(Position) is { } records)
        {
            foreach (ULS_LoweredRecord record in records)
            {
                if (record.thing is Building building && building != covering &&
                    ULS_LandingConflict.BlocksPawn(building.def, ULS_LandingConflict.PawnsBlock(this, building)))
                {
                    return true;
                }
            }
        }

        foreach (Thing thing in Map.thingGrid.ThingsListAtFast(Position))
        {
            if (thing is Building building && building != covering &&
                ULS_LandingConflict.BlocksPawn(building.def, ULS_LandingConflict.PawnsBlock(this, building)) &&
                ULS_LoweredContents.ShouldCollect(building, run.MemberCells, run.StructureSet))
            {
                return true;
            }
        }

        return false;
    }

    internal bool RefreshPassageFacts(int trayCount = 0)
    {
        ThingDef previousDef = passageLoweredDef;
        bool previousDoorOpen = passageLoweredDoorOpen;
        Building lowered = CurrentPassageLowered(out passageLoweredDoorOpen);
        Building previousStructure = PassageStructureOnMap;
        PassageStructureOnMap = StructureOnMap(lowered);
        passageLoweredDef = lowered?.def;
        bool previousCandidate = passagePassThroughCandidate;
        bool previousNoStanding = PassageNoStanding;
        (passagePassThroughCandidate, PassageNoStanding) = PassageRestrictions(lowered, passageLoweredDoorOpen);
        if (Spawned)
        {
            GroupComp.SetPassThroughCandidate(this, passagePassThroughCandidate);
        }

        RefreshPassageSubject(lowered, trayCount);
        bool coverageChanged = previousStructure != PassageStructureOnMap ||
                               previousDef != passageLoweredDef || previousDoorOpen != passageLoweredDoorOpen ||
                               previousCandidate != passagePassThroughCandidate || previousNoStanding != PassageNoStanding;
        if (coverageChanged)
        {
            InvalidatePassage();
        }

        return coverageChanged;
    }

    private void RefreshPassageSubject(Building lowered, int trayCount)
    {
        Map map = Map;
        Thing subject = map == null ? null : map.edificeGrid[Position] ?? lowered;
        passageLiftTicksEstimate = EstimateLiftTicksFor(subject, trayCount);
        float height = PassageHeight(subject);
        if (height != passageStructureHeight)
        {
            passageStructureHeight = height;
            InvalidatePassage();
        }
    }

    internal int EstimateLiftTicksForCurrentEdifice()
    {
        Map map = Map;
        return EstimateLiftTicksFor(map == null ? null : map.edificeGrid[Position] ?? CoveringLoweredEdifice);
    }

    private int EstimateLiftTicksFor(Thing subject, int trayCount = 0)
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

        if (trayCount == 0)
        {
            trayCount = GroupComp?.GroupTrayCount(controllerGroupId) ?? 0;
        }

        baseTicks = ULS_LiftDuration.ApplyTrayFactor(Math.Max(baseTicks, floorTicks), trayCount);
        floorTicks = ULS_LiftDuration.ApplyTrayFactor(floorTicks, trayCount);
        int wallTicks = ULS_LiftDuration.TicksAtSpeed(baseTicks, floorTicks, PowerBlockSpeedFactor);

        int span = GroupComp?.GroupCoverSpan(ControllerGroupId) ?? 1;
        return wallTicks + ULS_GroupLiftRun.CoverTicksFor(wallTicks, span) +
               (Comp_ULS_ControllerDeck.IsWaterVariant(this)
                   ? ULS_GroupLiftRun.PillarTicksFor(wallTicks)
                   : 0);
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

    internal void AttachLiftView(ULS_GroupLiftRun run, bool loading = false)
    {
        attachedLiftRun = run;
        InvalidatePassage();
        UpdatePassageProgress(ComputePassageProgress(run, Find.TickManager.TicksGame));
        lastNotifiedProgress = PassageProgress;
        if (Spawned)
        {
            GroupComp?.NotifyControllerSurfaceChanged();
            if (!loading && Map.GetComponent<ULS_ControllerContainerMapComponent>()?.CoveredByMultiCell(Position, ULS_TrayScope.All) == true)
            {
                GroupComp?.BumpLinkedRange();
            }
        }

        NotifyPowerDemandChanged();

        Map map = Map;
        InvalidateGizmoCache();
        RefreshPassageFacts();
        ULS_AutoGroupPathing.DirtyPathingForController(map, this);

        if (run.direction == ULS_LiftDirection.Raising && !loading)
        {
            MaterializeLowered();
        }

        DirtyLoweredGhost();
        if (BandKeyAt(lastNotifiedProgress) > ULS_CellPassage.CostBands)
        {
            DirtyPillarNeighborhood();
        }

        if (run.direction == ULS_LiftDirection.Raising)
        {
            this.TryGetComp<Comp_ULS_ControllerDeck>()?.OnRaiseStarted();
        }
    }

    internal void TickLiftView(bool pathingCurrent)
    {
        int current = PassageProgress;
        if (current == lastNotifiedProgress)
        {
            return;
        }

        if (!pathingCurrent)
        {
            if (HalfOpenAt(current) != HalfOpenAt(lastNotifiedProgress))
            {
                ULS_AutoGroupPathing.NotifyPassageChangedForController(Map, this);
            }
            else
            {
                ULS_AutoGroupPathing.DirtyPathCostForController(Map, this);
            }
        }

        if ((BandKeyAt(current) > ULS_CellPassage.CostBands) !=
            (BandKeyAt(lastNotifiedProgress) > ULS_CellPassage.CostBands))
        {
            ULS_GroupLiftRun run = AttachedLiftRun;
            DirtyLiftSegmentTransition();
            if (run != null)
            {
                ULS_LiftPresenter.NotifyShaftFixturesChanged(run);
            }

            DirtyPillarNeighborhood();
        }

        lastNotifiedProgress = current;
    }

    private void DirtyLiftSegmentTransition()
    {
        Map map = Map;
        if (map == null)
        {
            return;
        }

        if (ULS_LiftPresentation.AnimationActive(Map))
        {
            bool adjacent = TryGetHeldStructure(out Building heldStructure, out _) &&
                            ULS_LiftRenderView.CastsNeighborEdgeShadow(heldStructure);
            CellRect footprint = TryGetHeldFootprint(out CellRect held) ? held.Encapsulate(this.OccupiedRect()) : this.OccupiedRect();
            GroupComp?.Dirty.Segment(this, footprint, adjacent);
        }

        GroupComp?.RenderView.NotifyLiftRunSegmentChanged(attachedLiftRun);
    }

    private void DirtyPillarNeighborhood()
    {
        Map map = Map;
        if (map == null || !ULS_LiftPresentation.AnimationActive(Map) || !Comp_ULS_ControllerDeck.IsWaterVariant(this))
        {
            return;
        }

        GroupComp?.Dirty.Pillar(this);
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
        bool wasPillarSegment = BandKeyAt(lastNotifiedProgress) > ULS_CellPassage.CostBands;
        bool ownedGround = attachedLiftRun?.ownsGround == true;
        bool wasInFlight = AttachedLiftRun != null;

        attachedLiftRun = null;
        InvalidatePassage();
        if (wasInFlight && Spawned)
        {
            GroupComp?.NotifyControllerSurfaceChanged();
            if (Map.GetComponent<ULS_ControllerContainerMapComponent>()?.CoveredByMultiCell(Position, ULS_TrayScope.All) == true)
            {
                GroupComp?.BumpLinkedRange();
            }
        }

        NotifyPowerDemandChanged();
        InvalidateGizmoCache();

        Map map = Map;
        if (map == null)
        {
            return;
        }

        CellRect selfDirty = hadShadowFootprint ? shadowFootprint : this.OccupiedRect();
        GroupComp?.Dirty.Detach(this, ownedGround, heldStructure, selfDirty);
        DirtyLoweredGhost();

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

        Building held = GroupComp?.LiftRuns.StructureFor(this) ?? LoweredEdifice;
        if (held == null || held.def == null)
        {
            return false;
        }

        lowered = held;
        ULS_GroupLiftRun run = AttachedLiftRun;
        if (run != null && run.OnMap(held))
        {
            footprint = GenAdj.OccupiedRect(held.Position, held.Rotation, held.def.Size);
            return true;
        }

        footprint = ULS_LoweredPlacement.FootprintAt(held, LoweredAnchor, LoweredRotation);
        return true;
    }

}
