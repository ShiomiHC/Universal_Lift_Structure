using System.Reflection.Emit;
using Verse.AI;

namespace Universal_Lift_Structure;

[HarmonyPatch]
public static class Patch_AutoGroupPathFollower
{
    [HarmonyPatch(typeof(Pawn_PathFollower), "SetupMoveIntoNextCell")]
    [HarmonyPrefix]
    public static bool SetupMoveIntoNextCell_Prefix(Pawn_PathFollower __instance, Pawn ___pawn, PawnPath ___curPath)
    {
        if (___curPath.NodesLeftCount <= 1)
        {
            return true;
        }

        IntVec3 cell = ___curPath.Peek(1);
        if (cell == __instance.nextCell)
        {
            if (___curPath.NodesLeftCount <= 2)
            {
                return true;
            }

            cell = ___curPath.Peek(2);
        }

        if (PathBlocker(___pawn, cell, out _) is not { } target)
        {
            return true;
        }

        Bash(__instance, ___pawn, target);
        return false;
    }

    [HarmonyPatch(typeof(Pawn_PathFollower), "SetupMoveIntoNextCell")]
    [HarmonyPostfix]
    public static void SetupMoveIntoNextCell_Postfix(Pawn_PathFollower __instance, Pawn ___pawn,
        PawnPath ___curPath)
    {
        ULS_AutoGroupPathing.NotifySetupMove(___pawn, __instance.nextCell,
            ULS_RemainingPath.FromPawnPath(___curPath));
    }


    private static readonly AccessTools.FieldRef<Pawn_PathFollower, float> MovePercentRef =
        AccessTools.FieldRefAccess<Pawn_PathFollower, float>("cachedMovePercentage");

    private static ULS_EntryVerdict JudgeNextCell(Pawn_PathFollower pather, Pawn pawn, bool pushNext, bool pushExit,
        out IntVec3 judgedCell, out ULS_GroupLiftRun cover, out Building target)
    {
        cover = null;
        IntVec3 nextCell = pather.nextCell;
        ULS_EntryVerdict entry = ULS_AutoGroupPathing.EvaluateEntry(pawn, nextCell, pushNext);
        judgedCell = nextCell;
        target = EntryBlocker(pawn, nextCell, entry);
        if (target != null)
        {
            return entry;
        }

        if (entry.kind is ULS_EntryKind.Pass or ULS_EntryKind.Wait)
        {
            ULS_RemainingPath path = ULS_RemainingPath.FromPawnPath(pather.curPath);
            if (path.NodesLeft > 0 && path.Peek(0) == nextCell)
            {
                IntVec3 destination = path.Peek(path.NodesLeft - 1);
                if (ULS_PassageRules.PassThroughOnlyAt(pawn.Map, destination) &&
                    ULS_PassageRules.Evaluate(pawn.Map, destination) is
                        { raising: false, controller: { AttachedLiftRun: { } run } terminal } &&
                    ULS_PassageRules.Evaluate(pawn.Map, nextCell).controller?.AttachedLiftRun == run &&
                    !IgnoresCover(pawn, terminal))
                {
                    judgedCell = destination;
                    entry = TerminalWait(terminal);
                }
                else if (entry.passThroughOnly)
                {
                    entry = JudgeExit(pather, pawn, path, pushExit, out judgedCell, out cover);
                }
            }
        }

        return entry;
    }

    private static bool HaltBeforeNextCell(Pawn_PathFollower pather, Pawn pawn, bool entering)
    {
        IntVec3 nextCell = pather.nextCell;
        if (pawn is not { Spawned: true } || nextCell == pawn.Position)
        {
            return false;
        }

        ULS_EntryVerdict entry = JudgeNextCell(pather, pawn, entering, pushExit: true, out IntVec3 judgedCell,
            out var cover, out Building target);
        if (target != null)
        {
            if (entering)
            {
                Bash(pather, pawn, target);
            }
            else
            {
                pather.nextCellCostLeft = 0f;
            }

            return true;
        }

        if (entry.kind == ULS_EntryKind.Blocked)
        {
            Building edifice = judgedCell.GetEdifice(pawn.Map);
            if (edifice != null && edifice.BlocksPawn(pawn) && (WouldBash(pawn, edifice) ||
                judgedCell == nextCell && !ULS_PassageRules.EvaluateFor(pawn.Map, judgedCell, pawn).raising))
            {
                return false;
            }

            pather.ResetToCurrentPosition();
            return true;
        }

        if (entry.kind != ULS_EntryKind.Wait || entry.ticks <= 0)
        {
            if (entry.kind != ULS_EntryKind.Pass)
            {
                return false;
            }

            if (entering)
            {
                return TryChargePhysicalOnEntry(pather, pawn, nextCell);
            }

            ContinueStep(pather, pawn, nextCell);
            return false;
        }

        if (entering)
        {
            float stepCost = Math.Max(Patch_PawnMoveCost_DeferPhysical.MoveCostWithoutPhysical(pawn, nextCell), 1f);
            pather.nextCellCostTotal = stepCost;
            pather.nextCellCostLeft = stepCost;
            MovePercentRef(pather) = 0f;
        }
        else
        {
            RememberHold(pather, pawn, judgedCell, cover);
        }

        return true;
    }

    private static bool WouldBash(Pawn pawn, Building edifice) =>
        pawn.CurJob is { canBashDoors: true } || pawn.HostileTo(edifice);

    private static bool IgnoresCover(Pawn pawn, Building_LiftController controller) => WouldBash(pawn, controller);

    private static Building PathBlocker(Pawn pawn, IntVec3 cell, out bool blocked)
    {
        ULS_CellPassage passage = ULS_PassageRules.EvaluateFor(pawn.Map, cell, pawn);
        ULS_PawnPassageKind kind = passage.ForPawn(pawn).kind;
        blocked = kind == ULS_PawnPassageKind.Blocked;
        return blocked || kind == ULS_PawnPassageKind.Wait ? BashTarget(pawn, cell, passage, blocked) : null;
    }

    private static Building EntryBlocker(Pawn pawn, IntVec3 cell, ULS_EntryVerdict entry) =>
        entry.kind is ULS_EntryKind.Blocked or ULS_EntryKind.Wait
            ? BashTarget(pawn, cell, ULS_PassageRules.EvaluateFor(pawn.Map, cell, pawn), entry.kind == ULS_EntryKind.Blocked)
            : null;

    private static Building BashTarget(Pawn pawn, IntVec3 cell, in ULS_CellPassage passage, bool blocked)
    {
        if (UniversalLiftStructureMod.Settings.liftsInterruptEnemyPathing || passage.PhysicallyOpen)
        {
            return null;
        }

        if (!blocked && (passage.phase == ULS_PassagePhase.Closed ||
            passage.phase == ULS_PassagePhase.Moving && !passage.raising &&
            passage.groupKind is ULS_PassageGroupKind.Door or ULS_PassageGroupKind.DetectLower &&
            ULS_PassageRules.TryPawnMatchesGroupFilter(passage.controller, pawn)))
        {
            return null;
        }

        Building wall = pawn.Map.edificeGrid[cell];
        if (wall is null or Building_LiftController ||
            passage.phase == ULS_PassagePhase.Closed && !ULS_LoweredContents.WouldCollectDef(wall.def) ||
            (wall is Building_Door
                ? !passage.inTransitDoor || passage.openDoorInTransit
                : wall.def.passability != Traversability.Impassable))
        {
            return null;
        }

        return WouldBash(pawn, wall) ? wall : null;
    }

    private static void Bash(Pawn_PathFollower pather, Pawn pawn, Building target)
    {
        pather.StopDead();
        Job job = JobMaker.MakeJob(JobDefOf.AttackMelee, target);
        job.expiryInterval = 300;
        pawn.jobs.StartJob(job, JobCondition.Incompletable);
    }

    private static ULS_EntryVerdict JudgeExit(Pawn_PathFollower pather, Pawn pawn, ULS_RemainingPath path,
        bool push, out IntVec3 cell, out ULS_GroupLiftRun cover)
    {
        cover = null;
        Map map = pawn.Map;
        cell = path.Peek(0);
        bool closing = ULS_PassageRules.Evaluate(map, cell).controller?.AttachedLiftRun is { Closing: true };
        int exitIndex = 1;
        for (; exitIndex < path.NodesLeft; exitIndex++)
        {
            cell = path.Peek(exitIndex);
            if (!ULS_PassageRules.PassThroughOnlyAt(map, cell))
            {
                ULS_EntryVerdict exit = ULS_AutoGroupPathing.EvaluateEntry(pawn, cell, push);
                if (exit.kind is ULS_EntryKind.Blocked or ULS_EntryKind.Wait)
                {
                    return EntryBlocker(pawn, cell, exit) != null ? new ULS_EntryVerdict(ULS_EntryKind.Pass, 0) : exit;
                }

                break;
            }

            closing = closing || ULS_PassageRules.Evaluate(map, cell).controller?.AttachedLiftRun is { Closing: true };
        }

        if (exitIndex == path.NodesLeft && ULS_PassageRules.Evaluate(map, cell) is
            { raising: false, controller: { } terminal } && !IgnoresCover(pawn, terminal))
        {
            return TerminalWait(terminal);
        }

        if (!closing || ULS_PassageRules.PassThroughOnlyAt(map, pawn.Position) &&
            ULS_PassageRules.Evaluate(map, pawn.Position).controller?.AttachedLiftRun is { Closing: true } underfoot &&
            underfoot.WasExposed(pawn.Position))
        {
            return new ULS_EntryVerdict(ULS_EntryKind.Pass, 0);
        }

        ref ClearedStep cleared = ref clearedSteps[pawn.thingIDNumber & (clearedSteps.Length - 1)];
        if (cleared.Covers(pather))
        {
            return new ULS_EntryVerdict(ULS_EntryKind.Pass, 0);
        }

        float payment = CostToPayThisTick(pather);
        float remaining = (1f - MovePercentRef(pather)) *
                          Patch_PawnMoveCost_DeferPhysical.MoveCostWithPhysical(pawn, path.Peek(0));
        int leave = Find.TickManager.TicksGame + 2 + StepTicks(remaining, payment);
        for (int i = 1; i <= exitIndex && i < path.NodesLeft; i++)
        {
            IntVec3 from = path.Peek(i - 1);
            IntVec3 to = path.Peek(i);
            ULS_GroupLiftRun run = ULS_PassageRules.Evaluate(map, from).controller?.AttachedLiftRun;
            bool collecting = run is { Closing: true };
            if (collecting && !run.WasExposed(from))
            {
                break;
            }

            float cost = Patch_PawnMoveCost_DeferPhysical.MoveCostWithPhysical(pawn, to);
            if (from.x != to.x && from.z != to.z && (pawn.Position.x == to.x || pawn.Position.z == to.z))
            {
                cost *= (float)pawn.TicksPerMoveDiagonal / pawn.TicksPerMoveCardinal;
            }

            leave += StepTicks(cost, Math.Min(payment, 1f));
            if (i == exitIndex && to.GetDoor(map) is { SlowsPawns: true } door &&
                (!door.Open || door.TicksTillFullyOpened > 0) && door.PawnCanOpen(pawn))
            {
                leave += door.TicksToOpenNow;
            }

            if (collecting && WillCollect(run, from, leave, out cell) &&
                !IgnoresCover(pawn, ULS_PassageRules.Evaluate(map, cell).controller))
            {
                cover = run;
                return new ULS_EntryVerdict(ULS_EntryKind.Wait, 1);
            }
        }

        cleared = new ClearedStep { pather = pather, path = pather.curPath, nextCell = pather.nextCell };
        anyHold = true;
        return new ULS_EntryVerdict(ULS_EntryKind.Pass, 0);
    }

    private static int StepTicks(float cost, float payment) => Math.Max(1, (int)MathF.Ceiling(cost / payment));

    private static bool WillCollect(ULS_GroupLiftRun run, IntVec3 from, int leave, out IntVec3 trigger)
    {
        trigger = from;
        if (from.GetEdifice(run.owner.map) is { } furniture && ULS_LoweredContents.IsMultiCell(furniture.def) &&
            !ULS_LiftRunContent.FollowsThreshold(furniture) &&
            ULS_LoweredContents.ShouldCollect(furniture, run.MemberCells, run.StructureSet))
        {
            trigger = run.FirstToClose(from, furniture.OccupiedRect());
        }

        return run.CoveredBy(trigger, leave);
    }

    private static ULS_EntryVerdict TerminalWait(Building_LiftController terminal) =>
        new(ULS_EntryKind.Wait, Math.Max(terminal.TicksUntilSettled(), 1));

    private static readonly Func<Pawn_PathFollower, float> CostToPayThisTick =
        AccessTools.MethodDelegate<Func<Pawn_PathFollower, float>>(
            AccessTools.Method(typeof(Pawn_PathFollower), "CostToPayThisTick")
            ?? throw new MissingMethodException(nameof(Pawn_PathFollower), "CostToPayThisTick"));

    private static void ContinueStep(Pawn_PathFollower pather, Pawn pawn, IntVec3 nextCell)
    {
        float total = pather.nextCellCostTotal;
        if (!pather.Moving || total <= 0f || nextCell.GetEdifice(pawn.Map)?.BlocksPawn(pawn) == true ||
            pather.NextCellDoorToWaitForOrManuallyOpen() != null)
        {
            return;
        }

        float paid = Math.Clamp(1f - pather.nextCellCostLeft / total, 0f, 1f);
        float progress = Math.Min(paid, MovePercentRef(pather) + CostToPayThisTick(pather) / total);
        float stepCost = ULS_PassageRules.Evaluate(pawn.Map, nextCell).phase is ULS_PassagePhase.Moving
            ? Math.Max(Patch_PawnMoveCost_DeferPhysical.MoveCostWithPhysical(pawn, nextCell), 1f)
            : total;
        if (progress >= paid && stepCost == total)
        {
            return;
        }

        pather.nextCellCostTotal = stepCost;
        pather.nextCellCostLeft = (1f - progress) * stepCost;
    }

    private static bool TryChargePhysicalOnEntry(Pawn_PathFollower pather, Pawn pawn, IntVec3 nextCell)
    {
        float full = Patch_PawnMoveCost_DeferPhysical.MoveCostWithPhysical(pawn, nextCell);
        float extra = full - pather.nextCellCostTotal;
        if (extra < 1f)
        {
            return false;
        }

        pather.nextCellCostLeft += extra;
        pather.nextCellCostTotal = full;
        return true;
    }


    [HarmonyPatch(typeof(Pawn_PathFollower), "TryEnterNextPathCell")]
    [HarmonyPrefix]
    public static bool TryEnterNextPathCell_Prefix(Pawn_PathFollower __instance, Pawn ___pawn)
    {
        holds[___pawn.thingIDNumber & (holds.Length - 1)] = default;
        clearedSteps[___pawn.thingIDNumber & (clearedSteps.Length - 1)] = default;
        return !HaltBeforeNextCell(__instance, ___pawn, entering: true);
    }


    private struct Hold
    {
        internal Pawn_PathFollower pather;
        internal PawnPath path;
        internal IntVec3 nextCell;
        internal Building_LiftController next;
        internal Building_LiftController judged;
        internal object nextResult;
        internal object judgedResult;
        internal ULS_GroupLiftRun cover;
        internal IntVec3 judgedCell;
    }

    private struct ClearedStep
    {
        internal Pawn_PathFollower pather;
        internal PawnPath path;
        internal IntVec3 nextCell;

        internal readonly bool Covers(Pawn_PathFollower other) =>
            pather == other && path == other.curPath && nextCell == other.nextCell;
    }

    private static readonly ClearedStep[] clearedSteps = new ClearedStep[256];
    private static readonly Hold[] holds = new Hold[64];
    private static bool anyHold;

    internal static bool HoldsEmpty => !anyHold;

    internal static void ClearHolds()
    {
        Array.Clear(holds, 0, holds.Length);
        Array.Clear(clearedSteps, 0, clearedSteps.Length);
        anyHold = false;
    }

    private static bool StillHeld(Pawn_PathFollower pather, Pawn pawn)
    {
        if (!anyHold)
        {
            return false;
        }

        ref Hold hold = ref holds[pawn.thingIDNumber & (holds.Length - 1)];
        return hold.pather == pather && hold.path == pather.curPath && hold.nextCell == pather.nextCell &&
               hold.nextCell != pawn.Position && ULS_PassageRules.ResultToken(hold.next) == hold.nextResult &&
               ULS_PassageRules.ResultToken(hold.judged) == hold.judgedResult &&
               (hold.cover == null || hold.cover.WasExposed(hold.judgedCell));
    }

    private static void RememberHold(Pawn_PathFollower pather, Pawn pawn, IntVec3 judgedCell, ULS_GroupLiftRun cover)
    {
        Building_LiftController next = ULS_PassageRules.Evaluate(pawn.Map, pather.nextCell).controller;
        Building_LiftController judged = ULS_PassageRules.Evaluate(pawn.Map, judgedCell).controller;
        if (ULS_PassageRules.ResultToken(next) is not { } nextResult || ULS_PassageRules.ResultToken(judged) is not { } judgedResult ||
            judged.AttachedLiftRun == null)
        {
            return;
        }

        holds[pawn.thingIDNumber & (holds.Length - 1)] = new Hold
        {
            pather = pather, path = pather.curPath, nextCell = pather.nextCell,
            next = next, judged = judged, nextResult = nextResult, judgedResult = judgedResult,
            cover = cover, judgedCell = judgedCell
        };
        anyHold = true;
    }

    [HarmonyPatch(typeof(Pawn_PathFollower), "TrySetMovePercent")]
    [HarmonyPrefix]
    public static bool TrySetMovePercent_Prefix(Pawn_PathFollower __instance, Pawn ___pawn)
    {
        return !StillHeld(__instance, ___pawn) && !HaltBeforeNextCell(__instance, ___pawn, entering: false);
    }

    [HarmonyPatch(typeof(Pawn_PathFollower), nameof(Pawn_PathFollower.StartPath))]
    [HarmonyPrefix]
    public static void StartPath_Prefix(Pawn_PathFollower __instance, Pawn ___pawn, LocalTargetInfo dest)
    {
        if (!__instance.Moving || ___pawn is not { Spawned: true } || __instance.nextCell == ___pawn.Position ||
            __instance.Destination == dest)
        {
            return;
        }

        if (JudgeNextCell(__instance, ___pawn, pushNext: false, pushExit: false, out _, out _, out _).kind == ULS_EntryKind.Wait)
        {
            __instance.nextCellCostLeft = __instance.nextCellCostTotal;
        }
    }

    [HarmonyPatch(typeof(Pawn_PathFollower), "NeedNewPath")]
    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> NeedNewPath_Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        var codes = instructions.ToList();
        var peek = AccessTools.Method(typeof(PawnPath), nameof(PawnPath.Peek));
        int index = peek == null ? -1 : codes.FindIndex(ins => ins.Calls(peek));
        if (index < 0 || index != codes.FindLastIndex(ins => ins.Calls(peek)) ||
            index + 2 >= codes.Count || !codes[index + 1].IsStloc())
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_LookAhead_NodeSite",
                ULS_LogLocate.VanillaSite("Pawn_PathFollower.NeedNewPath",
                    ULS_LogText.Fragment("ULS_Log_Frag_LookAhead_NodeSite"))));
        }

        Label resume = generator.DefineLabel();
        LocalBuilder reroute = generator.DeclareLocal(typeof(bool));
        codes[index + 2].labels.Add(resume);
        codes.InsertRange(index + 2, [
            new CodeInstruction(OpCodes.Ldarg_0),
            CodeInstruction.LoadField(typeof(Pawn_PathFollower), "pawn"),
            CodeInstruction.LoadLocal(codes[index + 1].LocalIndex()),
            new CodeInstruction(OpCodes.Ldloca, reroute),
            CodeInstruction.Call(typeof(Patch_AutoGroupPathFollower), nameof(StopLookAhead)),
            new CodeInstruction(OpCodes.Brfalse, resume),
            new CodeInstruction(OpCodes.Ldloc, reroute),
            new CodeInstruction(OpCodes.Ret)
        ]);
        return codes;
    }

    internal static bool StopLookAhead(Pawn pawn, IntVec3 cell, out bool reroute)
    {
        bool bash = PathBlocker(pawn, cell, out bool blocked) != null;
        reroute = blocked && !bash;
        return bash || blocked;
    }
}
