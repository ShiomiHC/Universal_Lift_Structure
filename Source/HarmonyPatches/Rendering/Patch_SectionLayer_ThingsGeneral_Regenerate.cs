namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(SectionLayer_Things), nameof(SectionLayer_Things.Regenerate))]
internal static class Patch_SectionLayer_ThingsGeneral_Regenerate
{
    private static readonly AccessTools.FieldRef<SectionLayer, Section> SectionRef =
        ULS_VisualBinding.FieldRef<SectionLayer, Section>("section",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_SoftShadow_ThingsRegenSectionMissing",
                ULS_LogLocate.VanillaMember("SectionLayer.section")));

    private static void Postfix(SectionLayer_Things __instance)
    {
        if (__instance is not SectionLayer_ThingsGeneral || SectionRef == null || SectionRef(__instance) is not { map: { } map } section ||
            !ReferenceEquals(section.GetLayer(typeof(SectionLayer_ThingsGeneral)), __instance))
        {
            return;
        }

        map.GetComponent<ULS_ControllerGroupMapComponent>()?.RenderView.NoteThingsLayerRegenerated(section);
    }
}
