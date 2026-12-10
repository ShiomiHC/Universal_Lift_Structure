namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(TransportShip), nameof(TransportShip.Tick))]
internal static class Patch_TransportShip_FreezeWhileLowered
{
    [HarmonyPrefix]
    private static bool Prefix(TransportShip __instance)
    {
        return __instance.shipThing?.ParentHolder is not (ULS_LegacyControllerHolder or Thing_ULS_ControllerContainer);
    }
}
