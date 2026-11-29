namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(ThingOwnerUtility), nameof(ThingOwnerUtility.TryGetFixedTemperature))]
internal static class Patch_LoweredPresence_Temperature
{
    private static void Postfix(IThingHolder holder, Thing forThing, ref float temperature, ref bool __result)
    {
        if (__result || holder is not Thing_ULS_ControllerContainer { Component: not null } container)
        {
            return;
        }

        temperature = GenTemperature.GetTemperatureForCell(forThing.PositionHeld, container.MapHeld);
        __result = true;
    }
}
