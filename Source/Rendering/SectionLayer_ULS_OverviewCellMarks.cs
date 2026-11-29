namespace Universal_Lift_Structure;

public class SectionLayer_ULS_OverviewCellMarks : SectionLayer
{
    public SectionLayer_ULS_OverviewCellMarks(Section section)
        : base(section)
    {
        relevantChangeTypes = (ulong)ULS_MapMeshFlagDefOf.ULS_ControllerGlow | (ulong)MapMeshFlagDefOf.Things |
                              (ulong)MapMeshFlagDefOf.Buildings;
    }

    public override bool Visible =>
        !Find.ScreenshotModeHandler.Active &&
        (UniversalLiftStructureMod.Settings.overlayCellMark & ULS_OverlayLayers.ActiveAllGroups()) != 0;

    [ULS_ScratchBuffer]
    private static readonly List<int> TmpGroupIds = new();

    public override void Regenerate()
    {
        ClearSubMeshes(MeshParts.All);
        Map map = Map;
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        CellRect rect = section.CellRect;
        TmpGroupIds.Clear();
        groupComp.GetAllGroupIds(TmpGroupIds);
        foreach (int groupId in TmpGroupIds)
        {
            if (!groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
            {
                continue;
            }

            Color? color = null;
            foreach (IntVec3 cell in cells)
            {
                if (!rect.Contains(cell) || !ULS_OverlayLayers.NeedsOverviewCellMark(map, cell, allGhosts: false))
                {
                    continue;
                }

                bool ghostCell = !ULS_OverlayLayers.NeedsOverviewCellMark(map, cell, allGhosts: true);
                color ??= ULS_OverlayLayers.GroupColor(autoComp, groupId, ULS_OverlayDraw.CellMarkAlpha);
                ULS_OverlayDraw.PrintInsetFrame(this, cell,
                    ULS_OverlayDraw.InsetFrameMaterial(color.Value, ghostCell),
                    ULS_OverlayDraw.InsetFrameMaterial(ULS_Palette.CellMarkShadow, ghostCell));
            }
        }

        TmpGroupIds.Clear();
        FinalizeMesh(MeshParts.All);
    }

    public override void DrawLayer()
    {
        if (!Visible)
        {
            return;
        }

        bool allGhosts = ULS_OverlayLayers.AllGroupGhosts(ULS_OverlayLayers.ActiveAllGroups());
        foreach (LayerSubMesh subMesh in subMeshes)
        {
            subMesh.disabled = allGhosts && subMesh.material.renderQueue == ULS_OverlayDraw.InsetFrameGhostCellQueue;
        }

        base.DrawLayer();
    }
}
