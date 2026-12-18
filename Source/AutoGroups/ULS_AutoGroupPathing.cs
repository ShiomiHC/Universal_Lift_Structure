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

    internal readonly bool passThroughOnly;

    public ULS_EntryVerdict(ULS_EntryKind kind, int ticks) : this(kind, ticks, false) { }

    internal ULS_EntryVerdict(ULS_EntryKind kind, int ticks, bool passThroughOnly)
    {
        this.kind = kind;
        this.ticks = ticks;
        this.passThroughOnly = passThroughOnly;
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

        ULS_CellPassage passage = ULS_PassageRules.EvaluateFor(pawn.Map, cell, pawn);
        if (passage.phase == ULS_PassagePhase.Ignored || passage.controller == null)
        {
            return new ULS_EntryVerdict(ULS_EntryKind.NotOurs, 0);
        }

        ULS_PawnPassage forPawn = passage.ForPawn(pawn);
        if (forPawn.kind == ULS_PawnPassageKind.Blocked)
        {
            return new ULS_EntryVerdict(ULS_EntryKind.Blocked, 0);
        }

        if (passage.closedPortal)
        {
            Building_LiftController controller = passage.controller;
            ULS_AutoGroupMapComponent autoComp = passage.autoComp;
            int groupId = controller.ControllerGroupId;
            if (pushApproach)
            {
                autoComp.NotifyDoorModePawnApproaching(groupId, controller, cell, pawn);
                if (!autoComp.PassageFacts.GetGroupPassageState(groupId).lowerAccepted)
                {
                    return new ULS_EntryVerdict(ULS_EntryKind.Blocked, 0);
                }
            }

            if (!autoComp.GroupComp.Commands.EvaluateCommand(groupId, ULS_LiftActionRequest.Lower).ok)
            {
                autoComp.DoorVerdicts.NotifyDoorLowerRejected(groupId);
                return new ULS_EntryVerdict(ULS_EntryKind.Blocked, 0);
            }

            return new ULS_EntryVerdict(ULS_EntryKind.Wait, Math.Max(1, controller.EstimateLiftTicksForCurrentEdifice()));
        }

        if (forPawn.kind == ULS_PawnPassageKind.Wait)
        {
            return new ULS_EntryVerdict(ULS_EntryKind.Wait, forPawn.waitTicks);
        }

        return new ULS_EntryVerdict(ULS_EntryKind.Pass, 0, passage.passThroughOnly);
    }

    public static void NotifySetupMove(Pawn mover, IntVec3 nextCell, in ULS_RemainingPath path)
    {
        if (mover is not { Spawned: true })
        {
            return;
        }

        Map map = mover.Map;
        using var groups = new PooledHashSet<int>(out var pushed);
        using var runBuffer = new PooledList<(int groupId, int start)>(out var runs);
        using var buffer = new PooledList<IntVec3>(out var cells);
        bool vehicle = ULS_VehicleCompatHooks.StepCells?.Invoke(mover, mover.Position, nextCell, true, cells) == true;
        if (!vehicle)
        {
            cells.Add(nextCell);
        }

        UpdateGroupRuns(map, cells, 0, runs);
        foreach (IntVec3 cell in cells)
        {
            MaybeLowerDoorModeAt(mover, map, cell, RunStartAt(map, cell, runs, 0), pushed);
            MaybeReverseRaisingAt(mover, map, cell);
            WakeDoorGroupAt(map, cell);
        }

        MaybeRaiseDetectAt(mover, map, nextCell, 0, pushed);
        NotifyFollowingCells(mover, nextCell, path, pushed, runs, vehicle ? cells : null);
        WakeDoorGroupAt(map, mover.Position);
    }

    private static void UpdateGroupRuns(Map map, List<IntVec3> cells, int ticks, List<(int groupId, int start)> runs)
    {
        for (int i = runs.Count - 1; i >= 0; i--)
        {
            if (!TouchesGroup(map, cells, runs[i].groupId))
            {
                runs.RemoveAt(i);
            }
        }

        foreach (IntVec3 cell in cells)
        {
            if (!ULS_PassageRules.TryGetGroupedAutoControllerAt(map, cell, out Building_LiftController controller))
            {
                continue;
            }

            int groupId = controller.ControllerGroupId;
            bool known = false;
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i].groupId == groupId)
                {
                    known = true;
                    break;
                }
            }

            if (!known)
            {
                runs.Add((groupId, ticks));
            }
        }
    }

    private static bool TouchesGroup(Map map, List<IntVec3> cells, int groupId)
    {
        foreach (IntVec3 cell in cells)
        {
            if (ULS_PassageRules.TryGetGroupedAutoControllerAt(map, cell, out Building_LiftController controller) &&
                controller.ControllerGroupId == groupId)
            {
                return true;
            }
        }

        return false;
    }

    private static int RunStartAt(Map map, IntVec3 cell, List<(int groupId, int start)> runs, int ticks)
    {
        if (ULS_PassageRules.TryGetGroupedAutoControllerAt(map, cell, out Building_LiftController controller))
        {
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i].groupId == controller.ControllerGroupId)
                {
                    return runs[i].start;
                }
            }
        }

        return ticks;
    }

    private static void MaybeReverseRaisingAt(Pawn mover, Map map, IntVec3 cell)
    {
        ULS_CellPassage passage = ULS_PassageRules.EvaluateFor(map, cell, mover);
        if (!passage.ForPawn(mover).reverseOnEnter ||
            !ULS_MapComps.TryGet(map, out _, out ULS_AutoGroupMapComponent autoComp) || autoComp == null)
        {
            return;
        }

        Building_LiftController controller = passage.controller;
        autoComp.NotifyDoorEntryWhileRaising(controller.ControllerGroupId, controller, cell, mover);
    }

    private static void NotifyFollowingCells(Pawn pawn, IntVec3 nextCell, in ULS_RemainingPath path,
        HashSet<int> pushed, List<(int groupId, int start)> runs, List<IntVec3> vehicleCells)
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
        IntVec3 prev = nextCell;
        using var buffer = new PooledList<IntVec3>(out var nodeCells);
        for (int i = 1; i < nodesLeft; i++)
        {
            IntVec3 cell = path.Peek(i);
            nodeCells.Clear();
            if (vehicleCells == null)
            {
                nodeCells.Add(cell);
            }
            else
            {
                ULS_VehicleCompatHooks.StepCells(pawn, prev, cell, false, nodeCells);
            }

            UpdateGroupRuns(map, nodeCells, ticks, runs);
            foreach (IntVec3 bodyCell in nodeCells)
            {
                MaybeLowerDoorModeAt(pawn, map, bodyCell, RunStartAt(map, bodyCell, runs, ticks), pushed);
            }

            MaybeRaiseDetectAt(pawn, map, cell, ticks, pushed);
            ticks += StepTicks(prev, cell, moveCardinal, moveDiagonal);
            prev = cell;
        }
    }

    private static int StepTicks(IntVec3 from, IntVec3 to, int moveCardinal, int moveDiagonal)
    {
        return from.x != to.x && from.z != to.z ? moveDiagonal : moveCardinal;
    }

    private static void MaybeLowerDoorModeAt(Pawn pawn, Map map, IntVec3 cell, int ticksUntilCell, HashSet<int> pushed)
    {
        if (!ULS_PassageRules.TryGetGroupedAutoControllerAt(map, cell, out Building_LiftController controller) ||
            pushed.Contains(controller.ControllerGroupId))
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

        if (controller.LiftPhase == ULS_LiftPhase.Raised && ticksUntilCell > controller.EstimateLiftTicksForCurrentEdifice())
        {
            return;
        }

        int groupId = controller.ControllerGroupId;
        if (autoComp.NotifyDoorModePawnApproaching(groupId, controller, cell, pawn))
        {
            pushed.Add(groupId);
        }
    }

    private static void MaybeRaiseDetectAt(Pawn pawn, Map map, IntVec3 cell, int ticksUntilCell, HashSet<int> pushed)
    {
        if (!ULS_PassageRules.TryGetGroupedAutoControllerAt(map, cell, out Building_LiftController controller))
        {
            return;
        }

        if (!ULS_MapComps.TryGet(map, out var groupComp, out ULS_AutoGroupMapComponent autoComp) || autoComp == null ||
            !autoComp.TryGetGroupKind(controller.ControllerGroupId, out ULS_PassageGroupKind kind) ||
            kind != ULS_PassageGroupKind.DetectRaise || !pushed.Add(controller.ControllerGroupId))
        {
            return;
        }

        if (!ULS_PassageRules.TryPawnMatchesGroupFilter(controller, pawn))
        {
            return;
        }

        int groupId = controller.ControllerGroupId;
        if (ticksUntilCell <= controller.PassageLiftTicksEstimate)
        {
            autoComp.NotifyDetectRaisePathHit(groupId, controller.LiftPhase == ULS_LiftPhase.Raised);
            return;
        }

        if (groupComp.TryGetGroupControllerCells(groupId, out var cells))
        {
            foreach (IntVec3 memberCell in cells)
            {
                if (groupComp.PassageControllerAt(memberCell) is { } member && ticksUntilCell <= member.PassageLiftTicksEstimate)
                {
                    autoComp.NotifyDetectRaisePathHit(groupId, controller.LiftPhase == ULS_LiftPhase.Raised);
                    return;
                }
            }
        }
    }
}
