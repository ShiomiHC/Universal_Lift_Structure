using Verse.AI;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Pawn_PathFollower), "CostToMoveIntoCell", typeof(Pawn), typeof(IntVec3))]
public static class Patch_PawnMoveCost_DeferPhysical
{
    [ThreadStatic] private static int depth;
    [ThreadStatic] private static bool includePhysical;

    private static readonly Func<Pawn, IntVec3, float> MoveCost =
        AccessTools.MethodDelegate<Func<Pawn, IntVec3, float>>(
            AccessTools.Method(typeof(Pawn_PathFollower), "CostToMoveIntoCell",
                new[] { typeof(Pawn), typeof(IntVec3) })
            ?? throw new MissingMethodException(nameof(Pawn_PathFollower), "CostToMoveIntoCell(Pawn, IntVec3)"));

    internal static bool DeferPhysical => depth > 0 && !includePhysical;

    [HarmonyPrefix]
    public static void Prefix()
    {
        depth++;
    }

    [HarmonyFinalizer]
    public static void Finalizer()
    {
        depth--;
        if (depth == 0)
        {
            includePhysical = false;
        }
    }

    internal static float MoveCostWithoutPhysical(Pawn pawn, IntVec3 cell)
    {
        return MoveCost(pawn, cell);
    }

    internal static float MoveCostWithPhysical(Pawn pawn, IntVec3 cell)
    {
        includePhysical = true;
        float cost = MoveCost(pawn, cell);
        includePhysical = false;
        return cost;
    }
}
