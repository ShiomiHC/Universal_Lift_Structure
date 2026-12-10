using RimWorld.Planet;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(GravshipUtility), nameof(GravshipUtility.GenerateGravship))]
public static class Patch_ControllerContainer_GravshipTakeoff
{
    public static void Prefix(Building_GravEngine engine, out Map __state)
    {
        __state = engine?.Map;
    }

    public static void Postfix(Building_GravEngine engine, Map __state, Gravship __result)
    {
        if (!ModsConfig.OdysseyActive || __state == null || engine == null || __result == null)
        {
            return;
        }

        ULS_ShipContainerTransit.Board(__state, __result, engine.ValidSubstructure);
    }
}

[HarmonyPatch(typeof(GravshipPlacementUtility), nameof(GravshipPlacementUtility.PlaceGravshipInMap))]
public static class Patch_ControllerContainer_GravshipLanding
{
    public static void Postfix(Gravship gravship, IntVec3 root, Map map)
    {
        if (!ModsConfig.OdysseyActive)
        {
            return;
        }

        ULS_ShipContainerTransit.Land(gravship, root, map);
    }
}
