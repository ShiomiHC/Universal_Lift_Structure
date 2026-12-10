namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(GenConstruct), nameof(GenConstruct.CanPlaceBlueprintAt_NewTemp))]
public static class Patch_BlueprintOnRuin
{
    public static void Postfix(BuildableDef entDef, IntVec3 center, Rot4 rot, Map map, ref AcceptanceReport __result)
    {
        if (!__result.Accepted)
        {
            return;
        }

        foreach (IntVec3 cell in GenAdj.OccupiedRect(center, rot, entDef.Size))
        {
            if (ULS_RuinPrint.HasRuin(map, cell))
            {
                __result = new AcceptanceReport("SpaceAlreadyOccupied".Translate());
                return;
            }
        }
    }
}
