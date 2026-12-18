namespace Universal_Lift_Structure;

public class SectionLayer_ULS_WaterDeckUnderside : SectionLayer
{
    public SectionLayer_ULS_WaterDeckUnderside(Section section)
        : base(section)
    {
        relevantChangeTypes = (ulong)ULS_MapMeshFlagDefOf.ULS_WaterDeckUnderside | (ulong)MapMeshFlagDefOf.Terrain |
                              (ulong)MapMeshFlagDefOf.Buildings | (ulong)MapMeshFlagDefOf.FogOfWar;
    }

    public override bool Visible => DebugViewSettings.drawThingsPrinted;

    public override CellRect GetBoundaryRect()
    {
        return section.CellRect.ExpandedBy(2);
    }

    public override void Regenerate()
    {
        ClearSubMeshes(MeshParts.All);
        Map map = Map;
        foreach (IntVec3 cell in section.CellRect)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) ||
                !ULS_ControllerFrame.HasDeckUnderside(map, controller, cell) ||
                !(controller.def.seeThroughFog || !map.fogGrid.IsFogged(cell)))
            {
                continue;
            }

            ULS_ControllerPaint paint = ULS_ControllerPaint.Of(controller);
            if (paint.StaticPrinted)
            {
                ULS_LiftPresenter lift = ULS_LiftPresenter.BeginThingPrint(this, controller);
                try
                {
                    ULS_ControllerFrame.PrintDeckUnderside(this, controller, cell);
                }
                finally
                {
                    lift?.EndThingPrint();
                }
            }
            else if (!paint.InFlight)
            {
                ULS_ControllerFrame.PrintHiddenDeckUnderside(this, controller, cell);
            }
        }

        FinalizeMesh(MeshParts.All);
    }
}
