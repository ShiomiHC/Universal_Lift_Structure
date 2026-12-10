namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Designator_Build), nameof(Designator_Build.DesignateSingleCell))]
public static class Patch_Designator_Build_PlaceCarryNotice
{
    public static void Postfix(Designator_Build __instance, IntVec3 c)
    {
        ULS_PlacementCarryPreview.NotifyPlaced(__instance, c);
    }
}

[HarmonyPatch(typeof(Designator_Install), nameof(Designator_Install.DesignateSingleCell))]
public static class Patch_Designator_Install_PlaceCarryNotice
{
    public static void Postfix(Designator_Install __instance, IntVec3 c)
    {
        ULS_PlacementCarryPreview.NotifyPlaced(__instance, c);
    }
}
