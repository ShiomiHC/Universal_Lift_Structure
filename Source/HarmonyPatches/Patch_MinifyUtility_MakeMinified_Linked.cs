namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(MinifyUtility), nameof(MinifyUtility.MakeMinified))]
internal static class Patch_MinifyUtility_MakeMinified_Linked
{
    [HarmonyPrefix]
    private static void Prefix(Thing thing, out Thing __state)
    {
        __state = ULS_LinkedRange.Minifying;
        if (thing is Building_LiftController)
        {
            ULS_LinkedRange.Minifying = thing;
        }
    }

    [HarmonyFinalizer]
    private static void Finalizer(Thing __state)
    {
        ULS_LinkedRange.Minifying = __state;
    }
}
