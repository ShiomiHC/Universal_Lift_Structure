using Verse.AI;

namespace Universal_Lift_Structure;

public enum ULS_PassagePhase
{
    Ignored,
    Open,
    Closed,
    Moving,
    Frozen
}

public enum ULS_GridVerdict
{
    Vanilla,
    Walkable,
    Wall
}

public enum ULS_StructureClass
{
    Partition,
    Solid,
    Passable
}

public enum ULS_PassageGroupKind
{
    Door,
    DetectRaise,
    DetectLower,
    Manual
}

public static class ULS_PassageGroupKindExtensions
{
    public static bool IsDetect(this ULS_PassageGroupKind kind) =>
        kind is ULS_PassageGroupKind.DetectRaise or ULS_PassageGroupKind.DetectLower;

    public static bool IsConfigurableMode(this ULS_PassageGroupKind kind) =>
        kind is ULS_PassageGroupKind.Door or ULS_PassageGroupKind.DetectRaise or ULS_PassageGroupKind.DetectLower
            or ULS_PassageGroupKind.Manual;
}

public readonly struct ULS_GroupPassageState
{
    public static readonly ULS_GroupPassageState Manual =
        new ULS_GroupPassageState(ULS_PassageGroupKind.Manual, doorOperable: false, lowerAccepted: false);

    public readonly ULS_PassageGroupKind kind;

    public readonly bool doorOperable;

    public readonly bool lowerAccepted;

    public ULS_GroupPassageState(ULS_PassageGroupKind kind, bool doorOperable, bool lowerAccepted)
    {
        this.kind = kind;
        this.doorOperable = doorOperable;
        this.lowerAccepted = lowerAccepted;
    }
}

public enum ULS_PawnPassageKind
{
    Pass,
    Wait,
    Blocked
}

public readonly struct ULS_PawnPassage
{
    public readonly ULS_PawnPassageKind kind;

    public readonly int waitTicks;

    public readonly bool reverseOnEnter;

    public ULS_PawnPassage(ULS_PawnPassageKind kind, int waitTicks, bool reverseOnEnter)
    {
        this.kind = kind;
        this.waitTicks = waitTicks;
        this.reverseOnEnter = reverseOnEnter;
    }

    public static ULS_PawnPassage Pass(bool reverseOnEnter = false)
    {
        return new ULS_PawnPassage(ULS_PawnPassageKind.Pass, 0, reverseOnEnter);
    }

    public static ULS_PawnPassage Wait(int ticks)
    {
        return new ULS_PawnPassage(ULS_PawnPassageKind.Wait, ticks, false);
    }

    public static ULS_PawnPassage Blocked()
    {
        return new ULS_PawnPassage(ULS_PawnPassageKind.Blocked, 0, false);
    }
}

public readonly struct ULS_DigPricing
{
    private readonly bool anyOwner;

    private readonly bool playerOwnedOnly;

    private readonly int wallBase;

    private readonly float wallPerHitPoint;

    public ULS_DigPricing(TraverseMode mode, in PathFinderCostTuning tuning)
    {
        anyOwner = mode is TraverseMode.PassAllDestroyableThings or TraverseMode.PassAllDestroyableThingsNotWater;
        playerOwnedOnly = mode == TraverseMode.PassAllDestroyablePlayerOwnedThings;
        wallBase = tuning.costBlockedWallBase;
        wallPerHitPoint = tuning.costBlockedWallExtraPerHitPoint;
    }

    public ushort CostFor(Building wall)
    {
        if (!CanDig(wall))
        {
            return ushort.MaxValue;
        }

        int hitPoints = Math.Clamp(wall.HitPoints, 0, ushort.MaxValue);
        return (ushort)Math.Clamp(wallBase + (int)MathF.Round(hitPoints * wallPerHitPoint), 0, ushort.MaxValue - 1);
    }

    public bool CanDig(Building wall)
    {
        return wall != null && wall.def.destroyable &&
               (anyOwner || (playerOwnedOnly && wall.Faction is { IsPlayer: true }));
    }
}

public readonly struct ULS_CellPassage
{
    public readonly Building_LiftController controller;

    public readonly ULS_PassagePhase phase;

    public readonly bool raising;

    public readonly bool halfOpen;

    public readonly ULS_PassageGroupKind groupKind;

    public readonly ULS_StructureClass structureClass;

    public readonly int ownPathCost;

    public readonly bool closedPortal;

    public readonly bool doorOperable;

    public readonly bool inTransitDoor;

    public readonly bool openDoorInTransit;

    public readonly bool held;

    public readonly float structureHeight;

    public readonly float wallRemaining01;

    public readonly bool inPillarSegment;

    public readonly float pillarSink01;

    private readonly ULS_AutoGroupMapComponent autoComp;

    public const int HoldPawnPremium = 2000;

    public ULS_CellPassage(
        Building_LiftController controller,
        ULS_PassagePhase phase,
        bool raising,
        bool halfOpen,
        ULS_PassageGroupKind groupKind,
        ULS_StructureClass structureClass,
        int ownPathCost,
        bool closedPortal,
        bool doorOperable,
        bool inTransitDoor,
        bool openDoorInTransit,
        bool held,
        float structureHeight,
        float wallRemaining01,
        bool inPillarSegment,
        float pillarSink01,
        ULS_AutoGroupMapComponent autoComp)
    {
        this.controller = controller;
        this.phase = phase;
        this.raising = raising;
        this.halfOpen = halfOpen;
        this.groupKind = groupKind;
        this.structureClass = structureClass;
        this.ownPathCost = ownPathCost;
        this.closedPortal = closedPortal;
        this.doorOperable = doorOperable;
        this.inTransitDoor = inTransitDoor;
        this.openDoorInTransit = openDoorInTransit;
        this.held = held;
        this.structureHeight = structureHeight;
        this.wallRemaining01 = wallRemaining01;
        this.inPillarSegment = inPillarSegment;
        this.pillarSink01 = pillarSink01;
        this.autoComp = autoComp;
    }

    public bool PhysicallyOpen
    {
        get
        {
            if (phase == ULS_PassagePhase.Ignored || structureClass == ULS_StructureClass.Passable)
            {
                return true;
            }

            return phase switch
            {
                ULS_PassagePhase.Open => true,
                ULS_PassagePhase.Closed => false,
                _ => halfOpen
            };
        }
    }

    public bool FreePassage
    {
        get
        {
            if (phase == ULS_PassagePhase.Ignored || structureClass == ULS_StructureClass.Passable)
            {
                return true;
            }

            return phase switch
            {
                ULS_PassagePhase.Open => !doorOperable,
                ULS_PassagePhase.Closed => false,
                ULS_PassagePhase.Moving => halfOpen && (held || openDoorInTransit),
                _ => halfOpen
            };
        }
    }

    public ULS_GridVerdict Grid
    {
        get
        {
            if (phase is ULS_PassagePhase.Ignored or ULS_PassagePhase.Open)
            {
                return ULS_GridVerdict.Vanilla;
            }

            if (structureClass == ULS_StructureClass.Passable)
            {
                return phase == ULS_PassagePhase.Closed
                    ? ULS_GridVerdict.Vanilla
                    : ULS_GridVerdict.Walkable;
            }

            if (phase == ULS_PassagePhase.Closed)
            {
                return closedPortal ? ULS_GridVerdict.Walkable : ULS_GridVerdict.Vanilla;
            }

            if (phase == ULS_PassagePhase.Frozen && !halfOpen)
            {
                return ULS_GridVerdict.Wall;
            }

            return ULS_GridVerdict.Walkable;
        }
    }

    public const int CostBands = 10;

    public const int FullHeightStructureCost = 100;

    public const int SunkDeckCost = 30;

    public int PhysicalCost
    {
        get
        {
            if (Grid != ULS_GridVerdict.Walkable)
            {
                return 0;
            }

            if (phase is ULS_PassagePhase.Moving or ULS_PassagePhase.Frozen)
            {
                if (inPillarSegment)
                {
                    return Banded(SunkDeckCost, pillarSink01);
                }

                if (structureClass == ULS_StructureClass.Passable)
                {
                    return Banded(ownPathCost, wallRemaining01);
                }

                float h = halfOpen ? wallRemaining01 : 1f - ULS_AutoGroupPathing.PassThroughThreshold01;
                return Banded(FullHeightStructureCost * structureHeight, h);
            }

            if (phase == ULS_PassagePhase.Closed && closedPortal)
            {
                return Banded(FullHeightStructureCost * structureHeight,
                    1f - ULS_AutoGroupPathing.PassThroughThreshold01);
            }

            return 0;
        }
    }

    internal static int BandOf(float remaining01) =>
        remaining01 <= 0f
            ? 0
            : Math.Clamp((int)MathF.Ceiling(remaining01 * CostBands - 0.001f), 0, CostBands);

    private static int Banded(float fullCost, float remaining01) =>
        (int)MathF.Round(fullCost * BandOf(remaining01) / CostBands);

    internal static int CostBandKey(bool inPillarSegment, float wallRemaining01, float pillarSink01)
    {
        return inPillarSegment
            ? CostBands + 1 + BandOf(pillarSink01)
            : BandOf(wallRemaining01);
    }

    public ushort PlanCostFor(Pawn pawn, ULS_DigPricing dig = default)
    {
        if (phase == ULS_PassagePhase.Closed && Grid == ULS_GridVerdict.Vanilla)
        {
            return 0;
        }

        ULS_PawnPassage passage = ForPawn(pawn);
        if (passage.kind == ULS_PawnPassageKind.Blocked)
        {
            return phase == ULS_PassagePhase.Closed
                ? dig.CostFor(controller.Map?.edificeGrid[controller.Position])
                : ushort.MaxValue;
        }

        if (passage.kind == ULS_PawnPassageKind.Wait)
        {
            return ClampPlanCost(passage.waitTicks);
        }

        if (phase == ULS_PassagePhase.Closed && closedPortal)
        {
            return ClampPlanCost(controller.PassageLiftTicksEstimate);
        }

        return PaysHoldPremium(pawn) ? (ushort)HoldPawnPremium : (ushort)0;
    }

    public bool StandingDiggable(Map map, IntVec3 cell, in ULS_DigPricing dig)
    {
        return phase == ULS_PassagePhase.Closed &&
               map.edificeGrid[cell] is { } edifice && edifice is not Building_LiftController &&
               dig.CanDig(edifice);
    }

    private bool PaysHoldPremium(Pawn pawn)
    {
        if (!held || !halfOpen || openDoorInTransit || structureClass == ULS_StructureClass.Passable ||
            pawn is not { Spawned: true } || pawn.Drafted || pawn.HostileTo(controller.Faction))
        {
            return false;
        }

        return groupKind != ULS_PassageGroupKind.Door ||
               !ULS_PassageRules.TryPawnMatchesGroupFilter(autoComp, controller, pawn);
    }

    private bool ShutOutOfTemporaryOpening(Pawn pawn, bool match)
    {
        return groupKind == ULS_PassageGroupKind.Door &&
               doorOperable &&
               !match &&
               structureClass == ULS_StructureClass.Partition &&
               !FreePassage &&
               pawn is { Spawned: true, Drafted: false } &&
               !pawn.HostileTo(controller.Faction);
    }

    public int VehicleEntryPhysical => Portal && !inPillarSegment ? PhysicalCost : 0;

    public int VehicleGridPhysical => PhysicalCost - VehicleEntryPhysical;

    public int VehiclePlanTicks(Pawn vehicle)
    {
        if (!Portal || inPillarSegment || Grid != ULS_GridVerdict.Walkable ||
            ForPawn(vehicle).kind == ULS_PawnPassageKind.Blocked)
        {
            return 0;
        }

        return PlanCostFor(vehicle) + PhysicalCost;
    }

    private static ushort ClampPlanCost(int ticks)
    {
        return (ushort)Math.Clamp(ticks, 1, ushort.MaxValue - 1);
    }

        public bool Portal
        {
            get
            {
                if (structureClass != ULS_StructureClass.Partition)
                {
                    return false;
                }

                if (phase == ULS_PassagePhase.Open)
                {
                    return groupKind == ULS_PassageGroupKind.Door;
                }

                if (phase == ULS_PassagePhase.Closed)
                {
                    return closedPortal;
                }

                if (phase == ULS_PassagePhase.Moving)
                {
                    return true;
                }

                return phase == ULS_PassagePhase.Frozen && halfOpen;
            }
        }

    public bool SolidInWalkable =>
        Grid == ULS_GridVerdict.Walkable && !PhysicallyOpen && !inTransitDoor;

    public ULS_PawnPassage ForPawn(Pawn pawn)
    {
        if (phase == ULS_PassagePhase.Ignored || structureClass == ULS_StructureClass.Passable ||
            (phase == ULS_PassagePhase.Open && FreePassage))
        {
            return ULS_PawnPassage.Pass();
        }

        bool match = pawn is { Spawned: true } &&
                     groupKind != ULS_PassageGroupKind.Manual &&
                     ULS_PassageRules.TryPawnMatchesGroupFilter(autoComp, controller, pawn);

        if (phase == ULS_PassagePhase.Closed)
        {
            return closedPortal && match ? ULS_PawnPassage.Pass() : ULS_PawnPassage.Blocked();
        }

        if (ShutOutOfTemporaryOpening(pawn, match))
        {
            return ULS_PawnPassage.Blocked();
        }

        if (phase == ULS_PassagePhase.Open)
        {
            return ULS_PawnPassage.Pass();
        }

        if (halfOpen)
        {
            bool reverse = !openDoorInTransit &&
                           groupKind == ULS_PassageGroupKind.Door &&
                           raising &&
                           phase == ULS_PassagePhase.Moving &&
                           match;
            return ULS_PawnPassage.Pass(reverse);
        }

        if (!raising)
        {
            return ULS_PawnPassage.Wait(Math.Max(1, controller.TicksUntilHalfOpenPassable()));
        }

        if (phase == ULS_PassagePhase.Frozen)
        {
            return ULS_PawnPassage.Blocked();
        }

        if (groupKind == ULS_PassageGroupKind.Door && match)
        {
            return ULS_PawnPassage.Wait(Math.Max(1, controller.TicksUntilRaiseSettled()));
        }

        return ULS_PawnPassage.Blocked();
    }
}

public static class ULS_PassageRules
{
    public static bool SkipInGridCost(Map map, IntVec3 cell, Thing thing)
    {
        return thing is Building building && building is not Building_LiftController && map != null &&
               map.edificeGrid[cell] == building && Evaluate(map, cell).Grid == ULS_GridVerdict.Walkable;
    }

    public static ULS_CellPassage Evaluate(Map map, IntVec3 cell)
    {
        if (map == null ||
            !cell.InBounds(map) ||
            !ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp,
                out ULS_AutoGroupMapComponent autoComp))
        {
            return default;
        }

        Building_LiftController controller = groupComp.PassageControllerAt(cell);
        if (controller == null)
        {
            return default;
        }

        bool inTransit = controller.InLiftProcess;
        ThingDef structureDef = controller.PassageLoweredDef;
        bool inTransitDoor = inTransit && structureDef != null && structureDef.IsDoor;
        if (!inTransitDoor && VanillaDoorOwnsCell(map, cell))
        {
            return default;
        }

        if (inTransit && structureDef == null && map.edificeGrid[cell] != null)
        {
            return default;
        }

        ULS_PassagePhase phase;
        if (inTransit)
        {
            phase = controller.IsLiftFrozen ? ULS_PassagePhase.Frozen : ULS_PassagePhase.Moving;
        }
        else if (controller.PassageHasLowered)
        {
            phase = ULS_PassagePhase.Open;
        }
        else
        {
            phase = ULS_PassagePhase.Closed;
        }

        bool raising = (phase is ULS_PassagePhase.Moving or ULS_PassagePhase.Frozen) &&
                       controller.IsRaisingProcess;
        bool openDoorInTransit = phase is (ULS_PassagePhase.Moving or ULS_PassagePhase.Frozen) &&
                                 controller.PassageLoweredDoorOpen;
        bool halfOpen = openDoorInTransit ||
                        controller.PassageOpenness01() >= ULS_AutoGroupPathing.PassThroughThreshold01;

        float structureHeight = controller.PassageStructureHeight;
        float wallRemaining01 = inTransit ? 1f - controller.PassageStructureOpenness01() : 0f;
        bool inPillarSegment = inTransit && controller.IsInPillarSegment;
        float pillarSink01 = inTransit ? controller.GetPillarSink01() : 0f;

        ULS_GroupPassageState group = ULS_GroupPassageState.Manual;
        if (autoComp != null)
        {
            group = autoComp.PassageFacts.GetGroupPassageState(controller.ControllerGroupId);
        }

        ULS_PassageGroupKind groupKind = group.kind;

        ThingDef subject = SubjectDef(map, cell, controller, phase);
        ClassifyStructure(subject, out ULS_StructureClass structureClass, out int ownPathCost);

        bool closedPortal = phase == ULS_PassagePhase.Closed &&
                            group.lowerAccepted &&
                            structureClass == ULS_StructureClass.Partition &&
                            map.edificeGrid[cell] is { } edifice &&
                            ULS_LoweredContents.WouldCollectDef(edifice.def);

        bool held = phase == ULS_PassagePhase.Moving && controller.IsLiftHeld;

        return new ULS_CellPassage(
            controller, phase, raising, halfOpen, groupKind, structureClass, ownPathCost, closedPortal,
            group.doorOperable, inTransitDoor, openDoorInTransit, held, structureHeight, wallRemaining01, inPillarSegment,
            pillarSink01, autoComp);
    }

    public static bool TryGetPortalCell(Region region, out IntVec3 cell)
    {
        cell = IntVec3.Invalid;
        if (region == null || region.type != RegionType.Portal)
        {
            return false;
        }

        RegionGrid regions = region.Map?.regionGrid;
        if (regions == null)
        {
            return false;
        }

        IntVec3 candidate = region.extentsClose.Min;
        if (regions.GetRegionAt_NoRebuild_InvalidAllowed(candidate) != region)
        {
            return false;
        }

        cell = candidate;
        return true;
    }

    public static bool TryGetPortalPassage(Region region, out ULS_CellPassage passage)
    {
        passage = default;
        if (region?.door != null || !TryGetPortalCell(region, out IntVec3 cell))
        {
            return false;
        }

        passage = Evaluate(region.Map, cell);
        return passage.Portal;
    }

    public static ushort ProviderCostFor(Building_LiftController controller, Pawn pawn)
    {
        return controller == null ? (ushort)0 : Evaluate(controller.Map, controller.Position)
            .PlanCostFor(pawn, Patch_PathRequestPricing.Current);
    }

    public static bool VanillaDoorOwnsCell(Map map, IntVec3 cell)
    {
        return map != null && cell.InBounds(map) && cell.GetDoor(map) != null;
    }

    public static bool DefWouldPartitionRooms(ThingDef def)
    {
        if (def == null)
        {
            return false;
        }

        if (def.IsDoor)
        {
            return true;
        }

        return def.passability == Traversability.Impassable && def.Fillage == FillCategory.Full;
    }

    public static bool TryGetGroupedAutoControllerAt(Map map, IntVec3 cell, out Building_LiftController controller)
    {
        controller = null;
        if (map == null || !cell.InBounds(map) ||
            !ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController found))
        {
            return false;
        }

        if (!ULS_AutoGroupUtility.IsAutoController(found) || found.ControllerGroupId < 1)
        {
            return false;
        }

        controller = found;
        return true;
    }

    public static bool TryPawnMatchesGroupFilter(Building_LiftController controller, Pawn pawn)
    {
        if (controller == null || pawn == null)
        {
            return false;
        }

        return ULS_MapComps.TryGet(controller.Map, out _, out ULS_AutoGroupMapComponent autoComp) &&
               TryPawnMatchesGroupFilter(autoComp, controller, pawn);
    }

    internal static bool TryPawnMatchesGroupFilter(ULS_AutoGroupMapComponent autoComp, Building_LiftController controller,
        Pawn pawn)
    {
        if (autoComp == null || controller == null || pawn == null)
        {
            return false;
        }

        return autoComp.PassageFacts.TryGetPassageRule(controller.ControllerGroupId, out ULS_PawnFilterRule rule) &&
               rule.Matches(pawn);
    }

    private static ThingDef SubjectDef(Map map, IntVec3 cell, Building_LiftController controller,
        ULS_PassagePhase phase)
    {
        if (phase is ULS_PassagePhase.Moving or ULS_PassagePhase.Frozen or ULS_PassagePhase.Open)
        {
            ThingDef lowered = controller.PassageLoweredDef;
            if (lowered != null)
            {
                return lowered;
            }
        }

        return map.edificeGrid[cell]?.def;
    }

    private static void ClassifyStructure(ThingDef def, out ULS_StructureClass structureClass, out int ownPathCost)
    {
        ownPathCost = def != null ? def.pathCost : 0;
        if (def == null)
        {
            structureClass = ULS_StructureClass.Passable;
            return;
        }

        if (DefWouldPartitionRooms(def))
        {
            structureClass = ULS_StructureClass.Partition;
            return;
        }

        if (def.passability == Traversability.Impassable)
        {
            structureClass = ULS_StructureClass.Solid;
            return;
        }

        structureClass = ULS_StructureClass.Passable;
    }
}
