using System;
using System.Reflection;
using HarmonyLib;
using IsoRim;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimSlabHoleScope
{
    [ULS_ScratchBuffer, ThreadStatic] internal static Map map;
}

[ULS_PresentationPatch]
[HarmonyPatch]
internal static class Patch_IsoRimSlabHoles_BuildSlab
{
    private static MethodBase target;

    private static bool Prepare()
    {
        target = AccessTools.Method(typeof(Floors), "BuildSlab");
        if (target == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_SlabHoleTargetMissing", ULS_IsoRimLocate.Member("Floors.BuildSlab"));
            return false;
        }

        return true;
    }

    private static MethodBase TargetMethod()
    {
        return target;
    }

    private static void Prefix(Section section)
    {
        ULS_IsoRimSlabHoleScope.map = section.map;
    }

    private static void Finalizer()
    {
        ULS_IsoRimSlabHoleScope.map = null;
    }
}

[ULS_PresentationPatch]
[HarmonyPatch]
internal static class Patch_IsoRimSlabHoles_SlabGeometry
{
    private static MethodBase target;

    private static bool Prepare()
    {
        target = AccessTools.Method(typeof(Floors), "SlabGeometry");
        if (target == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_SlabHoleTargetMissing", ULS_IsoRimLocate.Member("Floors.SlabGeometry"));
            return false;
        }

        return true;
    }

    private static MethodBase TargetMethod()
    {
        return target;
    }

    private static void Prefix(ref Predicate<IntVec3> floored)
    {
        Map map = ULS_IsoRimSlabHoleScope.map;
        ULS_IsoRimLiftIndex index = ULS_IsoRimLiftPresenter.Instance.Index;
        if (map == null || !index.HasSlabHoles(map))
        {
            return;
        }

        Predicate<IntVec3> inner = floored;
        floored = c => inner(c) && !index.IsSlabHole(map, c);
    }
}
