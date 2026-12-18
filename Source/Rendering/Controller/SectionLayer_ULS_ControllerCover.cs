namespace Universal_Lift_Structure;

public class SectionLayer_ULS_ControllerCover : SectionLayer
{
    public SectionLayer_ULS_ControllerCover(Section section)
        : base(section)
    {
        relevantChangeTypes = (ulong)ULS_MapMeshFlagDefOf.ULS_ControllerCover | (ulong)MapMeshFlagDefOf.Snow |
                              (ulong)MapMeshFlagDefOf.Sand | (ulong)MapMeshFlagDefOf.Pollution |
                              (ulong)MapMeshFlagDefOf.Buildings | (ulong)MapMeshFlagDefOf.FogOfWar |
                              (ulong)MapMeshFlagDefOf.Terrain;
    }

    public override bool Visible => ULS_ControllerCover.AnyVisible;

    public override void Regenerate()
    {
        ClearSubMeshes(MeshParts.All);
        Map map = Map;
        foreach (IntVec3 cell in section.CellRect)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) &&
                (controller.def.seeThroughFog || !map.fogGrid.IsFogged(cell)) &&
                ULS_ControllerPaint.Of(controller).StaticPrinted)
            {
                ULS_LiftPresenter lift = ULS_LiftPresenter.BeginThingPrint(this, controller);
                try
                {
                    ULS_ControllerCover.PrintCell(this, map, controller, cell);
                }
                finally
                {
                    lift?.EndThingPrint();
                }
            }
        }

        FinalizeMesh(MeshParts.All);
    }
}
