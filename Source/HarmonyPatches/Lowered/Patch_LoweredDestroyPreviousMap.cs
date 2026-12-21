using System.Reflection;
using System.Reflection.Emit;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(ThingWithComps), nameof(ThingWithComps.Destroy))]
internal static class Patch_LoweredDestroyPreviousMap
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo mapHeld = AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.MapHeld));
        MethodInfo replacement = AccessTools.Method(typeof(ULS_LoweredDisposal), nameof(ULS_LoweredDisposal.MapHeldForDestroy));
        int hits = 0;
        foreach (CodeInstruction ci in instructions)
        {
            if (ci.Calls(mapHeld))
            {
                ci.opcode = OpCodes.Call;
                ci.operand = replacement;
                hits++;
            }

            yield return ci;
        }

        if (hits != 1)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_LoweredDisposal_MissingSite",
                ULS_LogLocate.VanillaSite("ThingWithComps.Destroy",
                    ULS_LogText.Fragment("ULS_Log_Frag_LoweredDisposal_PreviousMapSite"))));
        }
    }
}
