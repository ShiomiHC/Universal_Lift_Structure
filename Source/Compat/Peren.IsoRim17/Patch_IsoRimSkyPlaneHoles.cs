using System.Reflection;
using HarmonyLib;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[ULS_PresentationPatch]
[HarmonyPatch]
internal static class Patch_IsoRimSkyPlaneHoles
{
    private static MethodBase target;

    private static bool Prepare()
    {
        target = AccessTools.Method(typeof(Sky), "PlaneFor", new[] { typeof(Map) });
        if (target == null || ((MethodInfo)target).ReturnType != typeof(Mesh))
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_SkyPlaneMissing", ULS_IsoRimLocate.Member("Sky.PlaneFor"));
            return false;
        }

        return true;
    }

    private static MethodBase TargetMethod()
    {
        return target;
    }

    private static void Postfix(Map map, ref Mesh __result)
    {
        ULS_IsoRimLiftPresenter.Instance.SkyPlane.Resolve(map, ref __result);
    }
}
