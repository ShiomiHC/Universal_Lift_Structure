using System.Reflection;
using System.Reflection.Emit;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Verb_MeleeAttack), "TryCastShot")]
internal static class Patch_LoweredMeleeStrike
{
    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo spawnedGetter = AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.Spawned));
        MethodInfo canHitTarget = AccessTools.Method(typeof(Verb), nameof(Verb.CanHitTarget),
            new[] { typeof(LocalTargetInfo) });
        MethodInfo face = AccessTools.Method(typeof(Pawn_RotationTracker), nameof(Pawn_RotationTracker.Face),
            new[] { typeof(Vector3) });

        bool spawnedReplaced = false;
        bool canHitReplaced = false;
        bool faceReplaced = false;
        foreach (CodeInstruction instruction in instructions)
        {
            if (!spawnedReplaced && instruction.Calls(spawnedGetter))
            {
                Retarget(instruction, nameof(ULS_LoweredBreakout.SpawnedOrStriking));
                spawnedReplaced = true;
            }
            else if (instruction.Calls(canHitTarget))
            {
                Retarget(instruction, nameof(ULS_LoweredBreakout.CanHitTargetOrStriking));
                canHitReplaced = true;
            }
            else if (instruction.Calls(face))
            {
                Retarget(instruction, nameof(ULS_LoweredBreakout.FaceIfPresent));
                faceReplaced = true;
            }

            yield return instruction;
        }

        if (!spawnedReplaced || !canHitReplaced || !faceReplaced)
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_LoweredMeleeStrike_ReplaceSitesIncomplete", ULS_LogLocate.VanillaSite("Verb_MeleeAttack.TryCastShot", ULS_LogText.Fragment("ULS_Log_Frag_LoweredMeleeStrike_ReplaceSite"))));
        }
    }

    private static void Retarget(CodeInstruction instruction, string replacement)
    {
        instruction.opcode = OpCodes.Call;
        instruction.operand = AccessTools.Method(typeof(ULS_LoweredBreakout), replacement);
    }
}
