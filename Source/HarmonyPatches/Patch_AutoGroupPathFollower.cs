using Verse.AI;

namespace Universal_Lift_Structure;

[HarmonyPatch]
public static class Patch_AutoGroupPathFollower
{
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

    private static bool HaltBeforeNextCell(Pawn_PathFollower pather, Pawn pawn, bool entering)
    {
        IntVec3 nextCell = pather.nextCell;
        if (pawn is not { Spawned: true } || nextCell == pawn.Position)
        {
            return false;
        }

        ULS_EntryVerdict entry = ULS_AutoGroupPathing.EvaluateEntry(pawn, nextCell, pushApproach: entering);
        if (entry.kind == ULS_EntryKind.Blocked)
        {
            Building edifice = nextCell.GetEdifice(pawn.Map);
            if (edifice != null && edifice.BlocksPawn(pawn))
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
            pawn.stances.SetStance(new Stance_Cooldown(entry.ticks, pawn, null)
            {
                neverAimWeapon = true
            });
        }

        return true;
    }

    private static readonly Func<Pawn_PathFollower, float> CostToPayThisTick =
        AccessTools.MethodDelegate<Func<Pawn_PathFollower, float>>(
            AccessTools.Method(typeof(Pawn_PathFollower), "CostToPayThisTick")
            ?? throw new MissingMethodException(nameof(Pawn_PathFollower), "CostToPayThisTick"));

    private static void ContinueStep(Pawn_PathFollower pather, Pawn pawn, IntVec3 nextCell)
    {
        float total = pather.nextCellCostTotal;
        if (!pather.Moving || total <= 0f)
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
        return !HaltBeforeNextCell(__instance, ___pawn, entering: true);
    }


    [HarmonyPatch(typeof(Pawn_PathFollower), "TrySetMovePercent")]
    [HarmonyPrefix]
    public static bool TrySetMovePercent_Prefix(Pawn_PathFollower __instance, Pawn ___pawn)
    {
        return !HaltBeforeNextCell(__instance, ___pawn, entering: false);
    }

    private const int LookAheadNodes = 20;

    [HarmonyPatch(typeof(Pawn_PathFollower), "NeedNewPath")]
    [HarmonyPostfix]
    public static void NeedNewPath_Postfix(Pawn ___pawn, PawnPath ___curPath, ref bool __result)
    {
        if (__result || ___pawn is not { Spawned: true } || ___curPath == null || !___curPath.Found)
        {
            return;
        }

        int nodesLeft = ___curPath.NodesLeftCount;
        int look = Math.Min(LookAheadNodes, nodesLeft);
        Map map = ___pawn.Map;
        for (int i = 0; i < look; i++)
        {
            if (ULS_PassageRules.Evaluate(map, ___curPath.Peek(i)).ForPawn(___pawn).kind ==
                ULS_PawnPassageKind.Blocked)
            {
                __result = true;
                return;
            }
        }
    }
}
