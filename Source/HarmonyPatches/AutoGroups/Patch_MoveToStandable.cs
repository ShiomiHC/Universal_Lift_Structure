using System.Runtime.CompilerServices;
using Verse.AI;

namespace Universal_Lift_Structure;

[HarmonyPatch]
internal static class Patch_MoveToStandable
{
    [HarmonyPatch(typeof(JobGiver_MoveToStandable), "TryGiveJob")]
    [HarmonyTranspiler]
    internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var standable = AccessTools.Method(typeof(GenGrid), nameof(GenGrid.Standable));
        var current = AccessTools.Method(typeof(Patch_MoveToStandable), nameof(CurrentCellStandable));
        bool replaced = false;
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(standable))
            {
                instruction.operand = current;
                replaced = true;
            }

            yield return instruction;
        }

        if (!replaced)
        {
            throw new MissingMethodException(nameof(JobGiver_MoveToStandable), nameof(GenGrid.Standable));
        }
    }

    private static bool CurrentCellStandable(IntVec3 cell, Map map) =>
        ULS_PassageRules.Evaluate(map, cell).noStanding ? VanillaStandable(cell, map) : cell.Standable(map);

    [HarmonyReversePatch]
    [HarmonyPatch(typeof(GenGrid), nameof(GenGrid.Standable))]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool VanillaStandable(IntVec3 c, Map map) => throw new NotImplementedException();
}
