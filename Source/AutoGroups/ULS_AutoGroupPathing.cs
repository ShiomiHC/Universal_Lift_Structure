using Verse.AI;

namespace Universal_Lift_Structure;

public enum ULS_EntryKind
{
    NotOurs,
    Pass,
    Wait,
    Blocked
}

public readonly struct ULS_EntryVerdict
{
    public readonly ULS_EntryKind kind;

    public readonly int ticks;

    public ULS_EntryVerdict(ULS_EntryKind kind, int ticks)
    {
        this.kind = kind;
        this.ticks = ticks;
    }

    public override string ToString()
    {
        return kind + (ticks > 0 ? " " + ticks + "t" : "");
    }
}

public static partial class ULS_AutoGroupPathing
{
    public static float PassThroughThreshold01
    {
        get
        {
            UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
            int percent = settings != null
                ? settings.liftPassThroughPercent
                : UniversalLiftStructureSettings.AutoGroupPassThroughPercentDefault;
            percent = Math.Clamp(percent,
                UniversalLiftStructureSettings.AutoGroupPassThroughPercentMin,
                UniversalLiftStructureSettings.AutoGroupPassThroughPercentMax);
            return percent / 100f;
        }
    }

    public static void WakeDoorGroupAt(Map map, IntVec3 cell)
    {
        if (map == null || !cell.InBounds(map))
        {
            return;
        }

        if (!ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp,
                out ULS_AutoGroupMapComponent autoComp) ||
            !groupComp.TryGetGroupIdAt(cell, out int groupId))
        {
            return;
        }

        autoComp?.WakeDoorGroup(groupId);
    }

    public static ULS_EntryVerdict EvaluateEntry(Pawn pawn, IntVec3 cell, bool pushApproach)
    {
        if (pawn is not { Spawned: true })
        {
            return new ULS_EntryVerdict(ULS_EntryKind.NotOurs, 0);
        }

        ULS_CellPassage passage = ULS_PassageRules.Evaluate(pawn.Map, cell);
        if (passage.phase == ULS_PassagePhase.Ignored || passage.controller == null)
        {
            return new ULS_EntryVerdict(ULS_EntryKind.NotOurs, 0);
        }

        ULS_PawnPassage forPawn = passage.ForPawn(pawn);
        if (forPawn.kind == ULS_PawnPassageKind.Blocked)
        {
            return new ULS_EntryVerdict(ULS_EntryKind.Blocked, 0);
        }

        if (forPawn.kind == ULS_PawnPassageKind.Wait)
        {
            return new ULS_EntryVerdict(ULS_EntryKind.Wait, forPawn.waitTicks);
        }

        if (passage.phase == ULS_PassagePhase.Closed && passage.closedPortal)
        {
            Building_LiftController controller = passage.controller;
            if (!ULS_MapComps.TryGet(pawn.Map, out ULS_ControllerGroupMapComponent groupComp,
                    out ULS_AutoGroupMapComponent autoComp) || autoComp == null)
            {
                return new ULS_EntryVerdict(ULS_EntryKind.Pass, 0);
            }

            if (pushApproach)
            {
                autoComp.NotifyDoorModePawnApproaching(
                    controller.ControllerGroupId, controller, cell, pawn);
            }

            if (!LowerStillAccepted(groupComp, autoComp, controller.ControllerGroupId))
            {
                return new ULS_EntryVerdict(ULS_EntryKind.Blocked, 0);
            }

            int ticks = controller.AuthorizedLiftAction == ULS_LiftActionRequest.None
                ? 0
                : controller.EstimateLiftTicksForCurrentEdifice();
            return ticks > 0
                ? new ULS_EntryVerdict(ULS_EntryKind.Wait, ticks)
                : new ULS_EntryVerdict(ULS_EntryKind.Pass, 0);
        }

        return new ULS_EntryVerdict(ULS_EntryKind.Pass, 0);
    }

    private static bool LowerStillAccepted(ULS_ControllerGroupMapComponent groupComp,
        ULS_AutoGroupMapComponent autoComp, int groupId)
    {
        if (groupComp.Commands.EvaluateCommand(groupId, ULS_LiftActionRequest.Lower).ok)
        {
            return true;
        }

        autoComp.DoorVerdicts.NotifyDoorLowerRejected(groupId);
        return false;
    }

    public static void NotifySetupMove(Pawn mover, IntVec3 nextCell, in ULS_RemainingPath path, int leadCells = 0)
    {
        if (mover is not { Spawned: true })
        {
            return;
        }

        MaybeLowerDoorModeAt(mover, mover.Map, nextCell, 0);
        MaybeRaiseDetectAt(mover, mover.Map, nextCell, 0);
        MaybeReverseRaisingAt(mover, mover.Map, nextCell);
        NotifyFollowingCells(mover, nextCell, path, leadCells);
        WakeDoorGroupAt(mover.Map, mover.Position);
        WakeDoorGroupAt(mover.Map, nextCell);
    }

    private static void MaybeReverseRaisingAt(Pawn mover, Map map, IntVec3 cell)
    {
        ULS_CellPassage passage = ULS_PassageRules.Evaluate(map, cell);
        if (!passage.ForPawn(mover).reverseOnEnter ||
            !ULS_MapComps.TryGet(map, out _, out ULS_AutoGroupMapComponent autoComp) || autoComp == null)
        {
            return;
        }

        Building_LiftController controller = passage.controller;
        autoComp.NotifyDoorEntryWhileRaising(controller.ControllerGroupId, controller, cell, mover);
    }

    private static void NotifyFollowingCells(Pawn pawn, IntVec3 nextCell, in ULS_RemainingPath path, int leadCells)
    {
        int nodesLeft = path.NodesLeft;
        if (nodesLeft <= 0)
        {
            return;
        }

        if (path.Peek(0) != nextCell)
        {
            ULS_LogText.ReportOnce("ULS_Log_Error_Gameplay_AutoGroup_RemainingPathNodeMismatch", 0x5C1B0204, path.Peek(0), nextCell,
                pawn);
            return;
        }

        Map map = pawn.Map;
        int moveCardinal = (int)MathF.Round(pawn.TicksPerMoveCardinal);
        int moveDiagonal = (int)MathF.Round(pawn.TicksPerMoveDiagonal);
        int ticks = StepTicks(pawn.Position, nextCell, moveCardinal, moveDiagonal);
        int leadTicks = leadCells * moveCardinal;
        IntVec3 prev = nextCell;
        for (int i = 1; i < nodesLeft; i++)
        {
            IntVec3 cell = path.Peek(i);
            MaybeLowerDoorModeAt(pawn, map, cell, Math.Max(ticks - leadTicks, 0));
            MaybeRaiseDetectAt(pawn, map, cell, ticks);
            ticks += StepTicks(prev, cell, moveCardinal, moveDiagonal);
            prev = cell;
        }
    }

    private static int StepTicks(IntVec3 from, IntVec3 to, int moveCardinal, int moveDiagonal)
    {
        return from.x != to.x && from.z != to.z ? moveDiagonal : moveCardinal;
    }

    private static void MaybeLowerDoorModeAt(Pawn pawn, Map map, IntVec3 cell, int ticksUntilCell)
    {
        if (!ULS_PassageRules.TryGetGroupedAutoControllerAt(map, cell, out Building_LiftController controller))
        {
            return;
        }

        if (!ULS_MapComps.TryGet(map, out _, out ULS_AutoGroupMapComponent autoComp) || autoComp == null ||
            !autoComp.TryGetGroupKind(controller.ControllerGroupId, out ULS_PassageGroupKind kind) ||
            kind != ULS_PassageGroupKind.Door)
        {
            return;
        }

        if (!ULS_PassageRules.TryPawnMatchesGroupFilter(controller, pawn))
        {
            return;
        }

        if (controller.LiftPhase != ULS_LiftPhase.Raised)
        {
            autoComp.NotifyDoorModePawnApproaching(controller.ControllerGroupId, controller, cell, pawn);
            return;
        }

        int liftTicks = controller.EstimateLiftTicksForCurrentEdifice();
        if (ticksUntilCell > liftTicks)
        {
            return;
        }

        autoComp.NotifyDoorModePawnApproaching(controller.ControllerGroupId, controller, cell, pawn);
    }

    private static void MaybeRaiseDetectAt(Pawn pawn, Map map, IntVec3 cell, int ticksUntilCell)
    {
        if (!ULS_PassageRules.TryGetGroupedAutoControllerAt(map, cell, out Building_LiftController controller))
        {
            return;
        }

        if (!ULS_MapComps.TryGet(map, out _, out ULS_AutoGroupMapComponent autoComp) || autoComp == null ||
            !autoComp.TryGetGroupKind(controller.ControllerGroupId, out ULS_PassageGroupKind kind) ||
            kind != ULS_PassageGroupKind.DetectRaise)
        {
            return;
        }

        if (controller.LiftPhase != ULS_LiftPhase.Lowered)
        {
            return;
        }

        if (!ULS_PassageRules.TryPawnMatchesGroupFilter(controller, pawn))
        {
            return;
        }

        int liftTicks = controller.EstimateLiftTicksForCurrentEdifice();
        if (ticksUntilCell > liftTicks)
        {
            return;
        }

        autoComp.NotifyDetectRaisePathHit(controller.ControllerGroupId);
    }
}
