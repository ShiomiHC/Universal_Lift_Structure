namespace Universal_Lift_Structure;

public sealed class SectionLayer_ULS_HeldEdgeShadows : SectionLayer_EdgeShadows
{
    private static readonly bool[] MaskScratch = new bool[Section.Size * Section.Size];

    public SectionLayer_ULS_HeldEdgeShadows(Section section)
        : base(section)
    {
        relevantChangeTypes |= ULS_MapMeshFlagDefOf.ULS_HeldEdgeShadows;
    }

    public override void Regenerate()
    {
        LayerSubMesh sm = GetSubMesh(MatBases.EdgeShadow);
        sm.Clear(MeshParts.All);
        if (ULS_LiftPresentation.AnimationActive(Map) &&
            ULS_MapComps.TryGet(Map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            if (!groupComp.HeldReprint.FillHeldEdgeShadowMask(section, MaskScratch))
            {
                return;
            }

            float y = AltitudeLayer.Shadows.AltitudeFor();
            CellRect rect = section.CellRect;
            for (int i = rect.minX; i <= rect.maxX; i++)
            {
                for (int j = rect.minZ; j <= rect.maxZ; j++)
                {
                    IntVec3 cell = new IntVec3(i, 0, j);
                    if (MaskScratch[i - section.botLeft.x + (j - section.botLeft.z) * Section.Size] &&
                        !groupComp.RenderView.IsEdgeShadowHole(cell))
                    {
                        ULS_EdgeShadowCells.PrintCell(sm, Map, groupComp, i, j, y);
                    }
                }
            }
        }

        if (sm.verts.Count > 0)
        {
            sm.FinalizeMesh(MeshParts.Verts | MeshParts.Tris | MeshParts.Colors);
        }
    }
}
