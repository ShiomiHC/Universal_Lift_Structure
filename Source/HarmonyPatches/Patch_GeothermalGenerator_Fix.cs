namespace Universal_Lift_Structure;

// CompPowerPlantSteam.CompTick 在未生成时会摸空 Map；CompHeatPusher 仅在被墙控制器持有时拦截排热。
[HarmonyPatch]
public static class Patch_GeothermalGenerator_Fix
{
    [HarmonyPatch(typeof(CompPowerPlantSteam), nameof(CompPowerPlantSteam.CompTick))]
    [HarmonyPrefix]
    public static bool CompPowerPlantSteam_CompTick_Prefix(CompPowerPlantSteam __instance)
    {
        if (__instance.parent == null || !__instance.parent.Spawned || __instance.parent.Map == null)
        {
            return false;
        }

        return true;
    }


    [HarmonyPatch(typeof(CompHeatPusher), "get_ShouldPushHeatNow")]
    [HarmonyPrefix]
    public static bool CompHeatPusher_ShouldPushHeatNow_Prefix(CompHeatPusher __instance, ref bool __result)
    {
        if (__instance.parent != null && ULS_Utility.IsHeldByWallController(__instance.parent))
        {
            __result = false;
            return false;
        }

        return true;
    }
}
