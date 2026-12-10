using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using IsoRim;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[HarmonyPatch(typeof(WallBoxes), nameof(WallBoxes.BlockHeightAt))]
internal static class Patch_IsoRimBlockHeightLift
{
    private static void Postfix(Map map, IntVec3 c, ref float __result)
    {
        if (!(__result > 0f))
        {
            return;
        }

        if (!ULS_IsoRimTakeover.Enabled)
        {
            if (ULS_IsoRimLiftSkip.Cell(map, c))
            {
                __result = 0f;
            }

            return;
        }

        ULS_IsoRimLiftIndex index = ULS_IsoRimLiftPresenter.Instance.Index;
        if (index.TryGetRunAt(map, c, out ULS_GroupLiftRun run) && !ReferenceEquals(run, index.BakingRun))
        {
            __result = 0f;
        }
    }
}

[ULS_PresentationPatch]
[HarmonyPatch]
internal static class Patch_IsoRimModelLinksLift
{
    private static MethodBase target;

    private static bool Prepare()
    {
        target = AccessTools.Method(typeof(ModelBaker), "Links", new[] { typeof(Thing), typeof(IntVec3) });
        if (target == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_LinksMissing", ULS_IsoRimLocate.Member("ModelBaker.Links"));
            return false;
        }

        return true;
    }

    private static MethodBase TargetMethod()
    {
        return target;
    }

    private static void Postfix(Thing t, IntVec3 c, ref bool __result)
    {
        if (!__result)
        {
            return;
        }

        if (!ULS_IsoRimTakeover.Enabled)
        {
            if (ULS_IsoRimLiftSkip.Cell(t.Map, c))
            {
                __result = false;
            }

            return;
        }

        ULS_IsoRimLiftIndex index = ULS_IsoRimLiftPresenter.Instance.Index;
        ULS_GroupLiftRun baking = index.BakingRun;
        bool taken = index.TryGetRunAt(t.Map, c, out ULS_GroupLiftRun run);
        if (baking != null ? !taken || !ReferenceEquals(run, baking) : taken)
        {
            __result = false;
        }
    }
}

[HarmonyPatch(typeof(IsoRim.Patches), nameof(IsoRim.Patches.TakePrintFrom_Prefix))]
internal static class Patch_IsoRimPrintSkipLiftStructure
{
    private static bool Prefix(Thing __1, ref bool __2, ref bool __result)
    {
        if (ULS_IsoRimLiftSkip.Thing(__1))
        {
            __2 = false;
            __result = true;
            return false;
        }

        if (ULS_IsoRimWallColumn.ReplacesThing(__1))
        {
            __2 = false;
            __result = false;
            return false;
        }

        return true;
    }
}

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch(typeof(SectionLayer_IsoRimBodies), nameof(SectionLayer_IsoRimBodies.Regenerate))]
internal static class Patch_IsoRimBodiesSkipLift
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    private static AccessTools.FieldRef<Dictionary<int, bool>> baked;

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        MethodInfo handles = AccessTools.Method(typeof(SectionLayer_IsoRimBodies), nameof(SectionLayer_IsoRimBodies.Handles));
        FieldInfo bakedField = AccessTools.Field(typeof(SectionLayer_IsoRimBodies), "baked");
        List<int> sites = new List<int>();
        for (int i = 0; handles != null && i < codes.Count; i++)
        {
            if (codes[i].Calls(handles))
            {
                sites.Add(i);
            }
        }

        if (sites.Count != 1 || bakedField == null || !bakedField.IsStatic || bakedField.FieldType != typeof(Dictionary<int, bool>))
        {
            Fallback.Record("SectionLayer_IsoRimBodies.Regenerate", injected: false);
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_HandlesSites", ULS_IsoRimLocate.Site("SectionLayer_IsoRimBodies.Regenerate", ULS_LogText.Fragment("ULS_Log_Frag_IsoRim_HandlesSite")));
            return codes;
        }

        baked = AccessTools.StaticFieldRefAccess<Dictionary<int, bool>>(bakedField);
        codes[sites[0]].operand = AccessTools.Method(typeof(Patch_IsoRimBodiesSkipLift), nameof(HandlesUnlessLifting));
        Fallback.Record("SectionLayer_IsoRimBodies.Regenerate", injected: true);
        return codes;
    }

    internal static bool HandlesUnlessLifting(Thing t)
    {
        bool handles = SectionLayer_IsoRimBodies.Handles(t);
        if (!handles || !ULS_IsoRimLiftSkip.Thing(t))
        {
            return handles;
        }

        baked()[t.thingIDNumber] = SectionLayer_IsoRimBodies.Lit(t);
        return false;
    }
}
