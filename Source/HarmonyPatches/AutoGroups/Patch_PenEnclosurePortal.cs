namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(AnimalPenEnclosureCalculator), "EnterRegion")]
public static class Patch_PenEnclosurePortal
{
    public static void Postfix(Region __0, Region __1, ref bool __result)
    {
        if (__result || (__0.IsDoorway && !AnimalPenEnclosureCalculator.RoamerCanPass(__0.door)))
        {
            return;
        }

        if (ULS_PassageRules.TryGetPortalPassage(__1, out ULS_CellPassage passage) && passage.FreePassage)
        {
            __result = true;
        }
    }
}


[HarmonyPatch(typeof(AnimalPenEnclosureCalculator), "ProcessRegion")]
public static class Patch_PenConnectedPortal
{
    public static void Postfix(AnimalPenEnclosureCalculator __instance, Region __0)
    {
        if (__instance is AnimalPenEnclosureStateCalculator state &&
            ULS_PassageRules.TryGetPortalPassage(__0, out ULS_CellPassage passage) && passage.FreePassage)
        {
            state.ConnectedRegions.Add(__0);
        }
    }
}
