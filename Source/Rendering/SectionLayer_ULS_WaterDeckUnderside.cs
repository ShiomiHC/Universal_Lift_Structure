namespace Universal_Lift_Structure;

public class SectionLayer_ULS_WaterDeckUnderside : SectionLayer
{
    public SectionLayer_ULS_WaterDeckUnderside(Section section)
        : base(section)
    {
        relevantChangeTypes = (ulong)MapMeshFlagDefOf.Terrain | (ulong)MapMeshFlagDefOf.Things |
                              (ulong)MapMeshFlagDefOf.Buildings;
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
                ULS_ControllerFrame.PrintDeckUnderside(this, controller, cell);
            }
            else if (!paint.InFlight)
            {
                ULS_ControllerFrame.PrintHiddenDeckUnderside(this, controller, cell);
            }
        }

        FinalizeMesh(MeshParts.All);
    }
}
