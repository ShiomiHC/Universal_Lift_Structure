namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(WealthWatcher), "CalculateWealthItems")]
internal static class Patch_LoweredPresence_WealthItems
{
    private static readonly AccessTools.FieldRef<WealthWatcher, Map> MapField =
        AccessTools.FieldRefAccess<WealthWatcher, Map>("map");

    private static readonly ThingRequest Haulable = ThingRequest.ForGroup(ThingRequestGroup.HaulableEver);

    private static void Postfix(WealthWatcher __instance, ref float __result)
    {
        Map map = MapField(__instance);
        if (ULS_ControllerContainerMapComponent.For(map) is not { } component)
        {
            return;
        }

        List<Thing> things = new List<Thing>();
        ThingOwnerUtility.GetAllThingsRecursively(component, things, allowUnreal: false,
            holder => holder == component || WealthWatcher.WealthItemsFilter(holder));
        for (int i = 0; i < things.Count; i++)
        {
            Thing thing = things[i];
            if (Haulable.Accepts(thing) && !thing.PositionHeld.Fogged(map))
            {
                __result += thing.MarketValue * thing.stackCount;
            }
        }
    }
}
