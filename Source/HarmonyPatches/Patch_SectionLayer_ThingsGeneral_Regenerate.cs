namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(SectionLayer_Things), nameof(SectionLayer_Things.Regenerate))]
internal static class Patch_SectionLayer_ThingsGeneral_Regenerate
{
    private static readonly AccessTools.FieldRef<SectionLayer, Section> SectionRef =
        AccessTools.FieldRefAccess<SectionLayer, Section>("section");

    private static void Postfix(SectionLayer_Things __instance)
    {
        if (__instance is not SectionLayer_ThingsGeneral || SectionRef(__instance) is not { map: { } map } section ||
            !ReferenceEquals(section.GetLayer(typeof(SectionLayer_ThingsGeneral)), __instance))
        {
            return;
        }

        map.GetComponent<ULS_ControllerGroupMapComponent>()?.NoteThingsLayerRegenerated(section);
    }
}
