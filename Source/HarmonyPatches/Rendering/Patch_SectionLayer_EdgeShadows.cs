namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(SectionLayer_EdgeShadows), nameof(SectionLayer_EdgeShadows.Regenerate))]
internal static class Patch_SectionLayer_EdgeShadows_HoleHeldCells
{
    private static readonly AccessTools.FieldRef<SectionLayer, Section> SectionRef =
        ULS_VisualBinding.FieldRef<SectionLayer, Section>("section",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_HeldLayer_EdgeShadowSectionMissing",
                ULS_LogLocate.VanillaMember("SectionLayer.section")));

    private static readonly bool[] MaskScratch = new bool[Section.Size * Section.Size];

    private static void Postfix(SectionLayer_EdgeShadows __instance)
    {
        if (SectionRef == null || SectionRef(__instance) is not { map: { } map } section ||
            !ULS_LiftPresentation.AnimationActive(map) || !ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _) ||
            !groupComp.HeldReprint.FillHeldEdgeShadowMask(section, MaskScratch))
        {
            return;
        }

        LayerSubMesh sm = __instance.GetSubMesh(MatBases.EdgeShadow);
        sm.Clear(MeshParts.All);
        float y = AltitudeLayer.Shadows.AltitudeFor();
        CellRect rect = section.CellRect;
        for (int i = rect.minX; i <= rect.maxX; i++)
        {
            for (int j = rect.minZ; j <= rect.maxZ; j++)
            {
                if (!MaskScratch[i - section.botLeft.x + (j - section.botLeft.z) * Section.Size])
                {
                    ULS_EdgeShadowCells.PrintCell(sm, map, null, i, j, y);
                }
            }
        }

        if (sm.verts.Count > 0)
        {
            sm.FinalizeMesh(MeshParts.Verts | MeshParts.Tris | MeshParts.Colors);
        }
    }
}
