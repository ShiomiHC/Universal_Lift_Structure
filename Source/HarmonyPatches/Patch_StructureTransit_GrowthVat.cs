namespace Universal_Lift_Structure;

[HarmonyPatch]
internal static class Patch_StructureTransit_GrowthVat
{
    [HarmonyPatch(typeof(Building_GrowthVat), "DestroyEmbryo")]
    [HarmonyPrefix]
    private static bool DestroyEmbryo_Prefix(Building_GrowthVat __instance)
    {
        return !ReferenceEquals(__instance, ULS_StructureTransit.LoweringIn);
    }

    [HarmonyPatch(typeof(Building_GrowthVat), "Notify_PawnRemoved")]
    [HarmonyPrefix]
    private static bool NotifyPawnRemoved_Prefix(Building_GrowthVat __instance)
    {
        return !ReferenceEquals(__instance, ULS_StructureTransit.LoweringIn);
    }
}
