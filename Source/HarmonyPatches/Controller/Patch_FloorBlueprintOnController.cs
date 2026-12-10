namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(GenConstruct), nameof(GenConstruct.CanPlaceBlueprintAt_NewTemp))]
public static class Patch_FloorBlueprintOnController
{
    public static void Postfix(BuildableDef entDef, IntVec3 center, Map map, ref AcceptanceReport __result)
    {
        if (!__result.Accepted || entDef is not TerrainDef || !center.InBounds(map))
        {
            return;
        }

        List<Thing> things = center.GetThingList(map);
        for (int i = 0; i < things.Count; i++)
        {
            if (Building_LiftController.IsControllerOrBuild(things[i]))
            {
                __result = new AcceptanceReport("ULS_Place_Rejected_FloorOnController".Translate());
                return;
            }
        }
    }
}
