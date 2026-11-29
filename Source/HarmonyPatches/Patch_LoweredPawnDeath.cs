namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
internal static class Patch_LoweredPawnDeath
{
    [HarmonyPrefix]
    private static void Prefix(Pawn __instance, out Thing_ULS_ControllerContainer __state)
    {
        __state = __instance.ParentHolder as Thing_ULS_ControllerContainer;
        __state?.BeginDeath(__instance);
        if (__state != null)
        {
            ULS_LoweredDeathScope.Push(__instance, __state);
        }
    }

    [HarmonyFinalizer]
    private static void Finalizer(Pawn __instance, Thing_ULS_ControllerContainer __state)
    {
        if (__state != null)
        {
            ULS_LoweredDeathScope.Pop(__instance);
        }

        __state?.EndDeath(__instance);
    }
}
