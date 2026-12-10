namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(PathGridDoorsBlockedJob), nameof(PathGridDoorsBlockedJob.Execute))]
public static class Patch_PathRequestPricing
{
    [ThreadStatic] private static ULS_DigPricing current;

    internal static ULS_DigPricing Current => current;

    [HarmonyPrefix]
    public static void Prefix(PathGridDoorsBlockedJob __instance)
    {
        current = new ULS_DigPricing(__instance.traverseParams.mode, __instance.tuning);
    }

    [HarmonyFinalizer]
    public static void Finalizer()
    {
        current = default;
    }
}
