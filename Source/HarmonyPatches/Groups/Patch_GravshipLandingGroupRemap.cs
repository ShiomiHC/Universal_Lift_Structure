using RimWorld.Planet;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(GravshipPlacementUtility), nameof(GravshipPlacementUtility.PlaceGravshipInMap))]
public static class Patch_GravshipLandingGroupRemap
{
    public static void Prefix(Gravship gravship, Map map)
    {
        if (!ModsConfig.OdysseyActive)
        {
            return;
        }

        List<Building_LiftController> incoming = new();
        foreach (Thing thing in gravship.ThingPlacements.Keys)
        {
            if (thing is Building_LiftController controller)
            {
                incoming.Add(controller);
            }
        }

        if (incoming.Count > 0)
        {
            map.GetComponent<ULS_ControllerGroupMapComponent>().Landing.RemapIncomingGroupIds(incoming);
        }
    }
}
