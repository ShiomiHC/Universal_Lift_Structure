using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using IsoRim;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch(typeof(SectionLayer_IsoRimWalls), nameof(SectionLayer_IsoRimWalls.Regenerate))]
internal static class Patch_IsoRimWallsSkipLiftStructure
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        MethodInfo filter = AccessTools.Method(typeof(Patch_IsoRimWallsSkipLiftStructure), nameof(NullIfLifting));
        int injected = 0;
        for (int i = codes.Count - 1; i >= 0; i--)
        {
            if (codes[i].operand is MethodInfo method && method.Name == nameof(GridsUtility.GetEdifice) &&
                method.ReturnType == typeof(Building))
            {
                codes.Insert(i + 1, new CodeInstruction(OpCodes.Call, filter));
                injected++;
            }
        }

        Fallback.Record("SectionLayer_IsoRimWalls.Regenerate", injected > 0);
        if (injected == 0)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_WallsInjectionSite", ULS_IsoRimLocate.Site("SectionLayer_IsoRimWalls.Regenerate", ULS_LogText.Fragment("ULS_Log_Frag_IsoRim_WallsInjectionSite")));
        }

        return codes;
    }

    internal static Building NullIfLifting(Building building)
    {
        if (building == null)
        {
            return building;
        }

        if (ULS_IsoRimLiftSkip.Structure(building) ||
            ULS_IsoRimTakeover.Enabled && ULS_FloorCompatHooks.IsLiftColumn?.Invoke(building.Map, building.Position) == true)
        {
            return null;
        }

        return building;
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(ShadowHeights), "Work")]
internal static class Patch_IsoRimShadowHeightsLift
{
    private const int ExpectedSites = 2;

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        MethodInfo original = AccessTools.Method(typeof(WallBoxes), nameof(WallBoxes.BuiltHeightAt));
        MethodInfo replacement = AccessTools.Method(typeof(Patch_IsoRimShadowHeightsLift), nameof(BuiltHeightAt));
        List<int> sites = new List<int>();
        for (int i = 0; i < codes.Count; i++)
        {
            if (codes[i].Calls(original))
            {
                sites.Add(i);
            }
        }

        if (sites.Count != ExpectedSites)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_BuiltHeightSites", ULS_IsoRimLocate.Site("ShadowHeights.Work", ULS_LogText.Fragment("ULS_Log_Frag_IsoRim_BuiltHeightSite")));
            return codes;
        }

        foreach (int site in sites)
        {
            codes[site].operand = replacement;
        }

        return codes;
    }

    internal static float BuiltHeightAt(Map map, IntVec3 c)
    {
        float height = WallBoxes.BuiltHeightAt(map, c);
        if (!(height > 0f))
        {
            return height;
        }

        if (!ULS_IsoRimTakeover.Enabled)
        {
            return ULS_IsoRimLiftSkip.Cell(map, c) ? 0f : height;
        }

        return ULS_IsoRimLiftPresenter.Instance.Index.TryGetRunAt(map, c, out ULS_GroupLiftRun run)
            ? ULS_IsoRimLiftPresenter.Instance.ScreenShadowHeight(run, height)
            : height;
    }
}
