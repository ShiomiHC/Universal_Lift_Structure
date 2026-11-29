using IsoRim;
using RimWorld;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

public class SectionLayer_ULS_IsoRimShaftWalls : SectionLayer
{
    private int printedReach;

    public SectionLayer_ULS_IsoRimShaftWalls(Section section)
        : base(section)
    {
        relevantChangeTypes = (ulong)ULS_IsoRimMapMeshFlagDefOf.ULS_LiftShaftFixtures |
                              (ulong)MapMeshFlagDefOf.Terrain |
                              (ulong)MapMeshFlagDefOf.FogOfWar;
    }

    public override bool Visible => View3D.Ready;

    public override CellRect GetBoundaryRect()
    {
        return printedReach > 0 ? section.CellRect.ExpandedBy(printedReach) : section.CellRect;
    }

    public override void Regenerate()
    {
        ClearSubMeshes(MeshParts.All);
        printedReach = 0;
        if (View3D.Active)
        {
            printedReach = ULS_IsoRimLiftPresenter.Instance.ShaftFixtures.PrintShaftWalls(this, Map, section.CellRect);
        }

        CutTags.Finish(this);
        FinalizeMesh(MeshParts.All);
    }
}
