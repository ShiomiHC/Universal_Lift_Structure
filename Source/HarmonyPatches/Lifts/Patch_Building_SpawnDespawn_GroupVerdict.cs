namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Building), nameof(Building.SpawnSetup))]
internal static class Patch_Building_SpawnSetup_GroupVerdict
{
    public static void Postfix(Building __instance, Map map, bool respawningAfterLoad)
    {
        if (!respawningAfterLoad && Concerns(__instance))
        {
            Patch_EdificeGrid_Register.InvalidateGroupsUnder(map, __instance);
        }
    }

    internal static bool Concerns(Building building)
    {
        return building.def.building is { isEdifice: false } && building is not Building_LiftController;
    }
}

[HarmonyPatch(typeof(Building), nameof(Building.DeSpawn))]
internal static class Patch_Building_DeSpawn_GroupVerdict
{
    public static void Prefix(Building __instance)
    {
        if (Patch_Building_SpawnSetup_GroupVerdict.Concerns(__instance))
        {
            Patch_EdificeGrid_Register.InvalidateGroupsUnder(__instance.Map, __instance);
        }
    }
}
