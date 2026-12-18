namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Verb), nameof(Verb.TryFindShootLineFromTo))]
internal static class Patch_TrayShots
{
    internal static void Postfix(Verb __instance, IntVec3 root, LocalTargetInfo targ, ref bool __result)
    {
        if (__result && ULS_TrayShots.Blocks(__instance.Caster, root, targ, __instance))
        {
            __result = false;
        }
    }
}
