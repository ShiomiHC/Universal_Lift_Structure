using System;
using HarmonyLib;
using VehicleMapFramework;
using Verse;

namespace Universal_Lift_Structure.Compat.WithVehicleMapFramework;

[ULS_PresentationPatch]
[HarmonyPatch(typeof(DynamicDrawManagerOnVehicle), "DrawDynamicThings", typeof(Map))]
internal static class Patch_VmfDynamic
{
    private static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(DynamicDrawManagerOnVehicle), "DrawDynamicThings", [typeof(Map)]) != null) return true;
        ULS_LogText.Report("ULS_Log_Warning_Visual_Vmf_LiftMissing", ULS_VmfMaps.Member("DynamicDrawManagerOnVehicle.DrawDynamicThings"));
        return false;
    }

    private static void Postfix(Map __0)
    {
        using var projection = ULS_VmfMaps.Enter(__0);
        if (projection != null) ULS_GroupLiftDraw.DrawMapFrame(__0, CellRect.WholeMap(__0));
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(VehiclePawnWithMap), "DrawGUIOverlay", new Type[0])]
internal static class Patch_VmfLabels
{
    private static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(VehiclePawnWithMap), "DrawGUIOverlay", Type.EmptyTypes) != null) return true;
        ULS_LogText.Report("ULS_Log_Warning_Visual_Vmf_GroupLabelsMissing", ULS_VmfMaps.Member("VehiclePawnWithMap.DrawGUIOverlay"));
        return false;
    }

    private static void Postfix(VehiclePawnWithMap __instance)
    {
        Map map = __instance.CurrentLevel;
        if (map == null || map == Find.CurrentMap || !ULS_MapDrawing.Drawn(map)) return;
        using var projection = ULS_VmfMaps.Enter(map);
        if (projection != null) map.GetComponent<ULS_ControllerGroupMapComponent>().MapComponentOnGUI();
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(DesignationManager), "DrawDesignations", new Type[0])]
internal static class Patch_VmfIntents
{
    private static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(DesignationManager), "DrawDesignations", Type.EmptyTypes) != null) return true;
        ULS_LogText.Report("ULS_Log_Warning_Visual_Vmf_IntentIconsMissing", ULS_LogLocate.VanillaMember("DesignationManager.DrawDesignations"));
        return false;
    }

    private static void Postfix(DesignationManager __instance)
    {
        Map map = __instance.map;
        if (ULS_VmfMaps.Projected(map) != null) map.GetComponent<ULS_ControllerGroupMapComponent>().DrawIntentIcons();
    }
}
