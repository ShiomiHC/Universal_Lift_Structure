namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Hive), nameof(Hive.Destroy))]
internal static class Patch_LoweredHiveDestroy
{
    [HarmonyPrefix]
    private static bool Prefix(Hive __instance, DestroyMode mode)
    {
        return !ULS_LoweredDisposal.TryDestroyUnspawnedQuestHive(__instance, mode);
    }
}
