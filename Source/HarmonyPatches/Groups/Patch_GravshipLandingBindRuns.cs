using RimWorld.Planet;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(GravshipPlacementUtility), "PostSwapMap")]
public static class Patch_GravshipLandingBindRuns
{
    public static void Postfix(Gravship gravship)
    {
        Map map = gravship.Engine.Map;
        if (map == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_GravshipLanding_EngineNotOnMap");
            return;
        }

        map.GetComponent<ULS_ControllerGroupMapComponent>().Landing.CompleteLanding();
    }
}
