namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Map), nameof(Map.MapPreTick))]
public static class Patch_Map_MapPreTick_FlushRegions
{
    public static void Prefix(Map __instance)
    {
        ULS_AutoGroupPathing.FlushDirtyRegions(__instance);
    }
}
