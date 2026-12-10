using System.Reflection;
using System.Reflection.Emit;

namespace Universal_Lift_Structure;

[ULS_PresentationPatch]
[HarmonyPatch("Verse.SectionLayer_SunShadows", "Regenerate")]
internal static class Patch_SectionLayer_SunShadows_SkipLiftStructure
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        int at = FindBuildingLoad(codes);
        if (at < 0)
        {
            ULS_LogText.Report("ULS_Log_Warning_Internal_SunShadows_NoInjectionPoint", ULS_LogLocate.VanillaSite("SectionLayer_SunShadows.Regenerate", ULS_LogText.Fragment("ULS_Log_Frag_SunShadows_InjectionSite")));
            return codes;
        }

        MethodInfo suppress = AccessTools.Method(typeof(ULS_SunShadowSkip), nameof(ULS_SunShadowSkip.NullIfHeld));
        codes.Insert(at + 1, new CodeInstruction(OpCodes.Call, suppress));
        return codes;
    }

    private static int FindBuildingLoad(List<CodeInstruction> codes)
    {
        int found = -1;
        for (int i = 1; i + 4 < codes.Count; i++)
        {
            if (codes[i].opcode != OpCodes.Ldelem_Ref ||
                !codes[i + 1].IsStloc() ||
                !codes[i + 2].IsLdloc() ||
                codes[i + 2].LocalIndex() != codes[i + 1].LocalIndex() ||
                codes[i + 3].opcode != OpCodes.Brfalse ||
                codes[i + 3].operand is not Label)
            {
                continue;
            }

            if (codes[i - 1].operand is not MethodInfo indexer || indexer.DeclaringType != typeof(CellIndices) ||
                indexer.Name != nameof(CellIndices.CellToIndex))
            {
                continue;
            }

            if (found >= 0)
            {
                return -1;
            }

            found = i;
        }

        return found;
    }
}

[HarmonyPatch("Verse.SectionLayer_SunShadows", "Regenerate")]
internal static class Patch_SectionLayer_SunShadows_InvalidateLiftSunShadow
{
    private static readonly AccessTools.FieldRef<SectionLayer, Section> SectionRef =
        ULS_VisualBinding.FieldRef<SectionLayer, Section>("section",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_SunShadows_RegenSectionMissing",
                ULS_LogLocate.VanillaMember("SectionLayer.section")));

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(object __instance)
    {
        if (SectionRef != null && SectionRef((SectionLayer)__instance) is { map: { } map } section)
        {
            map.GetComponent<ULS_ControllerGroupMapComponent>()?.RenderView.NoteSunShadowLayerRegenerated(section,
                (SectionLayer)__instance, held: false);
        }
    }
}
