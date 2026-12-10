using System.Collections.Generic;
using IsoRim;
using RimWorld;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

public class SectionLayer_ULS_IsoRimShaftWalls : SectionLayer
{
    private int printedReach;

    private readonly List<(Building_LiftController controller, int signature)> printed = new();

    [ULS_ScratchBuffer]
    private static readonly List<Building_LiftController> upperScratch = new();

    private ULS_RefreshGate pollGate;

    public SectionLayer_ULS_IsoRimShaftWalls(Section section)
        : base(section)
    {
        relevantChangeTypes = (ulong)ULS_IsoRimMapMeshFlagDefOf.ULS_LiftShaftWalls |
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
        printed.Clear();
        if (View3D.Active)
        {
            upperScratch.Clear();
            printedReach = ULS_IsoRimLiftPresenter.Instance.ShaftFixtures.PrintShaftWalls(this, Map, section.CellRect, upperScratch);
            foreach (Building_LiftController upper in upperScratch)
            {
                printed.Add((upper, upper.LoweredGhostSignature()));
            }

            upperScratch.Clear();
        }

        CutTags.Finish(this);
        FinalizeMesh(MeshParts.All);
    }

    public override void DrawLayer()
    {
        if (!Visible)
        {
            return;
        }

        if (printed.Count > 0)
        {
            CellRect rect = section.CellRect;
            pollGate ??= new ULS_RefreshGate(rect.minX / Section.Size * 7 + rect.minZ / Section.Size * 131, GenDate.TicksPerHour);
            if (pollGate.Due(fast: false) && SignaturesChanged())
            {
                Map.mapDrawer.MapMeshDirty(new IntVec3(rect.minX, 0, rect.minZ), ULS_IsoRimMapMeshFlagDefOf.ULS_LiftShaftWalls,
                    regenAdjacentCells: false, regenAdjacentSections: false);
            }
        }

        base.DrawLayer();
    }

    private bool SignaturesChanged()
    {
        foreach ((Building_LiftController controller, int signature) in printed)
        {
            if (!controller.Spawned || controller.LoweredGhostSignature() != signature)
            {
                return true;
            }
        }

        return false;
    }
}
