using HarmonyLib;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[HarmonyPatch(typeof(Building), nameof(Building.SpawnSetup))]
internal static class Patch_IsoRimWallColumnDirty_Spawn
{
    private static void Postfix(Building __instance, Map map, bool respawningAfterLoad)
    {
        if (!respawningAfterLoad)
        {
            ULS_IsoRimWallColumn.DirtyFor(__instance, map);
        }
    }
}

[HarmonyPatch(typeof(Building), nameof(Building.DeSpawn))]
internal static class Patch_IsoRimWallColumnDirty_DeSpawn
{
    private static void Prefix(Building __instance, out Map __state)
    {
        __state = __instance.Map;
    }

    private static void Postfix(Building __instance, Map __state)
    {
        ULS_IsoRimWallColumn.DirtyFor(__instance, __state);
    }
}
