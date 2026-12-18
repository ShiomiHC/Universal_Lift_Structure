namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(GenConstruct), nameof(GenConstruct.CanBuildOnTerrain))]
public static class Patch_ControllerOnVacuum
{
    public static void Postfix(BuildableDef entDef, IntVec3 c, Map map, ref bool __result)
    {
        if (__result ||
            entDef is not ThingDef thingDef ||
            !Building_LiftController.IsControllerDef(thingDef) ||
            thingDef.GetCompProperties<CompProperties_ULS_ControllerDeck>() == null ||
            Comp_ULS_ControllerDeck.IsWaterVariantDef(thingDef) ||
            !c.InBounds(map) ||
            !OverVacuum(map, c))
        {
            return;
        }

        __result = true;
    }

    private static bool OverVacuum(Map map, IntVec3 c)
    {
        return !Comp_ULS_ControllerDeck.IsBridgeCell(map, c, out _) &&
               map.terrainGrid.TerrainAt(c).exposesToVacuum;
    }
}
