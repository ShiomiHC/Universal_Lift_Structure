using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[ULS_PresentationPatch]
[HarmonyPatch(typeof(IsoRim.Patches), nameof(IsoRim.Patches.SunShadowsRegenerate_Postfix))]
internal static class Patch_IsoRimSunShadowsSkipLiftStructure
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        List<int> sites = new List<int>();
        for (int i = 1; i < codes.Count; i++)
        {
            if (codes[i].opcode == OpCodes.Ldelem_Ref && codes[i - 1].operand is MethodInfo indexer &&
                indexer.DeclaringType == typeof(CellIndices) && indexer.Name == nameof(CellIndices.CellToIndex))
            {
                sites.Add(i);
            }
        }

        if (sites.Count != 2)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_SunShadowInjectionSite", ULS_IsoRimLocate.Site("Patches.SunShadowsRegenerate_Postfix", ULS_LogText.Fragment("ULS_Log_Frag_IsoRim_SunShadowInjectionSite")));
            return codes;
        }

        codes.Insert(sites[1] + 1, new CodeInstruction(OpCodes.Call,
            AccessTools.Method(typeof(Patch_IsoRimSunShadowsSkipLiftStructure), nameof(NullIfInFlight))));
        codes.Insert(sites[0] + 1, new CodeInstruction(OpCodes.Call,
            AccessTools.Method(typeof(Patch_IsoRimSunShadowsSkipLiftStructure), nameof(NullIfHeld))));
        return codes;
    }

    internal static Building NullIfHeld(Building building)
    {
        return ULS_SunShadowSkip.NullIfHeld(building);
    }

    internal static Building NullIfInFlight(Building building)
    {
        return ULS_SunShadowSkip.NullIfInFlight(building);
    }
}
