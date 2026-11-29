using System.Reflection;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(UnnaturalCorpseTracker), "BreakoutOfContainer")]
internal static class Patch_LoweredUnnaturalCorpseBreakout
{
    private static readonly AccessTools.FieldRef<UnnaturalCorpseTracker, UnnaturalCorpse> CorpseField =
        AccessTools.FieldRefAccess<UnnaturalCorpseTracker, UnnaturalCorpse>("corpse");

    private static bool Prefix(UnnaturalCorpseTracker __instance)
    {
        UnnaturalCorpse corpse = CorpseField(__instance);
        return corpse == null || !ULS_LoweredPresence.InComponentContainer(corpse);
    }
}

[HarmonyPatch(typeof(UnnaturalCorpse), "DoDisappear")]
internal static class Patch_LoweredUnnaturalCorpseDisappear
{
    private static readonly AccessTools.FieldRef<UnnaturalCorpse, bool> DisappearField =
        AccessTools.FieldRefAccess<UnnaturalCorpse, bool>("disappear");

    private static readonly Action<UnnaturalCorpse> SendDisappearedLetter =
        AccessTools.MethodDelegate<Action<UnnaturalCorpse>>(AccessTools.Method(typeof(UnnaturalCorpse), "SendDisappearedLetter"));

    private static bool Prefix(UnnaturalCorpse __instance)
    {
        if (__instance.ParentHolder is not Thing_ULS_ControllerContainer)
        {
            return true;
        }

        DisappearField(__instance) = true;
        SendDisappearedLetter(__instance);
        __instance.Destroy();
        return false;
    }
}
