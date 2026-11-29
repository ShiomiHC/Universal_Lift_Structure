namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(CompBiosculpterPod), "PostDeSpawn")]
internal static class Patch_StructureTransit_Biosculpter
{
    private static readonly AccessTools.FieldRef<CompBiosculpterPod, Effecter> ProgressBarEffecterField =
        AccessTools.FieldRefAccess<CompBiosculpterPod, Effecter>("progressBarEffecter");

    private static readonly AccessTools.FieldRef<CompBiosculpterPod, Effecter> OperatingEffecterField =
        AccessTools.FieldRefAccess<CompBiosculpterPod, Effecter>("operatingEffecter");

    private static readonly AccessTools.FieldRef<CompBiosculpterPod, Effecter> ReadyEffecterField =
        AccessTools.FieldRefAccess<CompBiosculpterPod, Effecter>("readyEffecter");

    [HarmonyPrefix]
    private static bool Prefix(CompBiosculpterPod __instance)
    {
        if (!ReferenceEquals(__instance.parent, ULS_StructureTransit.LoweringIn))
        {
            return true;
        }

        ReleaseEffecter(ProgressBarEffecterField, __instance);
        ReleaseEffecter(OperatingEffecterField, __instance);
        ReleaseEffecter(ReadyEffecterField, __instance);
        return false;
    }

    private static void ReleaseEffecter(AccessTools.FieldRef<CompBiosculpterPod, Effecter> field,
        CompBiosculpterPod pod)
    {
        field(pod)?.Cleanup();
        field(pod) = null;
    }
}
