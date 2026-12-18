namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(GenGrid), nameof(GenGrid.Standable))]
internal static class Patch_PassThroughStandable
{
    internal static void Postfix(IntVec3 c, Map map, ref bool __result)
    {
        if (__result && ULS_PassageRules.NoStandingAt(map, c))
        {
            __result = false;
        }
    }
}
