using System.Reflection;
using HarmonyLib;
using IsoRim;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[ULS_PresentationPatch]
[HarmonyPatch]
internal static class Patch_IsoRimCutRedrawWallColumn
{
    private static MethodBase target;

    private static bool Prepare()
    {
        target = AccessTools.Method(typeof(Cutaway), "RedrawWalls", new[] { typeof(Map), typeof(IntVec3) });
        if (target == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_CutRedrawTargetMissing", ULS_IsoRimLocate.Member("Cutaway.RedrawWalls"));
            return false;
        }

        return true;
    }

    private static MethodBase TargetMethod()
    {
        return target;
    }

    private static void Postfix(Map map, IntVec3 cell)
    {
        ULS_IsoRimWallColumn.RegenerateForCut(map, cell);
    }
}

[ULS_PresentationPatch]
[HarmonyPatch]
internal static class Patch_IsoRimCutQueueWallColumn
{
    private static MethodBase target;

    private static bool Prepare()
    {
        target = AccessTools.Method(typeof(MapSections), "QueueWallCutaway", new[] { typeof(Map) });
        if (target == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_CutRedrawTargetMissing", ULS_IsoRimLocate.Member("MapSections.QueueWallCutaway"));
            return false;
        }

        return true;
    }

    private static MethodBase TargetMethod()
    {
        return target;
    }

    private static void Postfix(Map map)
    {
        ULS_IsoRimWallColumn.DirtyAllForCut(map);
    }
}
