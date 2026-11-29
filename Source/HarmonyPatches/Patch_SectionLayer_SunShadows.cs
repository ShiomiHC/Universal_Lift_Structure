using System.Reflection;
using System.Reflection.Emit;

namespace Universal_Lift_Structure;

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch("Verse.SectionLayer_SunShadows", "Regenerate")]
internal static class Patch_SectionLayer_SunShadows_SkipLiftStructure
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    private static readonly FieldInfo SectionField = AccessTools.Field(typeof(SectionLayer), "section");

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        int at = FindBuildingLoad(codes);
        if (at < 0)
        {
            Fallback.MarkMissing();
            ULS_LogText.Report("ULS_Log_Warning_Internal_SunShadows_NoInjectionPoint", ULS_LogLocate.VanillaSite("SectionLayer_SunShadows.Regenerate", ULS_LogText.Fragment("ULS_Log_Frag_SunShadows_InjectionSite")));
            return codes;
        }

        MethodInfo suppress = AccessTools.Method(typeof(Patch_SectionLayer_SunShadows_SkipLiftStructure),
            nameof(NullIfInFlight));
        codes.Insert(at + 1, new CodeInstruction(OpCodes.Call, suppress));
        return codes;
    }

    internal static Building NullIfInFlight(Building building)
    {
        return Fallback.Missing ? building : ULS_SunShadowSkip.NullIfInFlight(building);
    }

    [HarmonyPriority(Priority.First)]
    private static void Postfix(object __instance)
    {
        if (!Fallback.Missing || !MatBases.SunShadow.shader.isSupported ||
            __instance is not SectionLayer layer || SectionField.GetValue(__instance) is not Section { map: { } map })
        {
            return;
        }

        Fallback.RecordSuppressed(ULS_SunShadowSkip.CullInFlight(layer.GetSubMesh(MatBases.SunShadow), map, fromTri: 0));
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
    private static readonly FieldInfo SectionField = AccessTools.Field(typeof(SectionLayer), "section");

    private static void Postfix(object __instance)
    {
        if (SectionField.GetValue(__instance) is Section { map: { } map } section)
        {
            map.GetComponent<ULS_ControllerGroupMapComponent>()?.NoteSunShadowLayerRegenerated(section);
        }
    }
}
