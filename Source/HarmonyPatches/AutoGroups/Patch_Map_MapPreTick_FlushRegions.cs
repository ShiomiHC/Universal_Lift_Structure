namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Map), nameof(Map.MapPreTick))]
public static class Patch_Map_MapPreTick_FlushRegions
{
    public static void Prefix(Map __instance)
    {
        if (ULS_MapComps.TryGet(__instance, out ULS_ControllerGroupMapComponent _, out ULS_AutoGroupMapComponent autoComp))
        {
            autoComp?.DoorVerdicts.RefreshDoorLowerVerdicts();
        }

        ULS_AutoGroupPathing.FlushDirtyRegions(__instance);
    }
}
