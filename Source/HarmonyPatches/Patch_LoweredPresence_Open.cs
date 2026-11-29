using System.Reflection;

namespace Universal_Lift_Structure;

[HarmonyPatch]
internal static class Patch_LoweredPresence_Open
{
    private static IEnumerable<MethodBase> TargetMethods() => ULS_LoweredPresenceTargets.All();

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        MethodBase __originalMethod) =>
        ULS_LoweredPresence.Retarget(instructions, __originalMethod);

    private static void Cleanup()
    {
        ULS_LoweredPresenceTargets.PatchMilliseconds = ULS_LoweredPresenceTargets.PatchClock?.Elapsed.TotalMilliseconds ?? 0d;
    }
}
