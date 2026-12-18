using System.Reflection;
using System.Reflection.Emit;
using Verse.AI;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(PawnPathUtility), nameof(PawnPathUtility.FirstBlockingBuilding))]
public static class Patch_FirstBlockingBuilding
{
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo getEdifice = AccessTools.Method(typeof(GridsUtility), nameof(GridsUtility.GetEdifice),
            new[] { typeof(IntVec3), typeof(Map) });

        int hits = 0;
        foreach (CodeInstruction ins in instructions)
        {
            if (ins.Calls(getEdifice))
            {
                hits++;
                yield return new CodeInstruction(OpCodes.Ldarg_2);
                ins.opcode = OpCodes.Call;
                ins.operand = AccessTools.Method(typeof(Patch_FirstBlockingBuilding), nameof(BlockingEdifice));
            }

            yield return ins;
        }

        if (hits != 1)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_FirstBlockingBuilding_ReplaceSites", ULS_LogLocate.VanillaSite("PawnPathUtility.FirstBlockingBuilding", ULS_LogText.Fragment("ULS_Log_Frag_FirstBlockingBuilding_ReplaceSite"))));
        }
    }

    internal static Building BlockingEdifice(IntVec3 c, Map map, Pawn pawn)
    {
        Building edifice = c.GetEdifice(map);
        if (edifice == null)
        {
            return null;
        }

        ULS_CellPassage passage = ULS_PassageRules.EvaluateFor(map, c, pawn);
        return passage.Grid == ULS_GridVerdict.Walkable &&
               passage.ForPawn(pawn).kind != ULS_PawnPassageKind.Blocked
            ? null
            : edifice;
    }
}
