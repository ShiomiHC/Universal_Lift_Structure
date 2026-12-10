namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(CompBiosculpterPod), "PostDeSpawn")]
internal static class Patch_StructureTransit_Biosculpter
{
    private static readonly AccessTools.FieldRef<CompBiosculpterPod, Effecter> ProgressBarEffecterField =
        ULS_VisualBinding.FieldRef<CompBiosculpterPod, Effecter>("progressBarEffecter",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_StructureTransit_BiosculpterEffecterMissing",
                ULS_LogLocate.VanillaMember("CompBiosculpterPod.progressBarEffecter")));

    private static readonly AccessTools.FieldRef<CompBiosculpterPod, Effecter> OperatingEffecterField =
        ULS_VisualBinding.FieldRef<CompBiosculpterPod, Effecter>("operatingEffecter",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_StructureTransit_BiosculpterEffecterMissing",
                ULS_LogLocate.VanillaMember("CompBiosculpterPod.operatingEffecter")));

    private static readonly AccessTools.FieldRef<CompBiosculpterPod, Effecter> ReadyEffecterField =
        ULS_VisualBinding.FieldRef<CompBiosculpterPod, Effecter>("readyEffecter",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_StructureTransit_BiosculpterEffecterMissing",
                ULS_LogLocate.VanillaMember("CompBiosculpterPod.readyEffecter")));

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
        if (field == null)
        {
            return;
        }

        field(pod)?.Cleanup();
        field(pod) = null;
    }
}
