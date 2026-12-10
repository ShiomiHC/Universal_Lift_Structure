using Verse.AI;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(MentalState_EntityKiller), "SlaughterTargetAvailable", MethodType.Getter)]
internal static class Patch_LoweredEntityKiller
{
    [HarmonyPrefix]
    private static bool Prefix(MentalState_EntityKiller __instance, ref bool __result)
    {
        if (!ULS_LoweredSubtree.TryGetHost(__instance.pawn, out _))
        {
            return true;
        }

        __result = false;
        return false;
    }
}
