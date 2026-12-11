namespace Universal_Lift_Structure;

public class SectionLayer_ULS_OverviewCellMarks : SectionLayer
{
    public SectionLayer_ULS_OverviewCellMarks(Section section)
        : base(section)
    {
        relevantChangeTypes = (ulong)ULS_MapMeshFlagDefOf.ULS_ControllerLook |
                              (ulong)ULS_MapMeshFlagDefOf.ULS_ControllerGlow |
                              (ulong)ULS_MapMeshFlagDefOf.ULS_LoweredGhosts | (ulong)MapMeshFlagDefOf.Buildings;
        Dirty = true;
    }

    public override bool Visible =>
        !Find.ScreenshotModeHandler.Active &&
        (UniversalLiftStructureMod.Settings.overlayCellMark & ULS_OverlayLayers.ActiveAllGroups()) != 0;

    [ULS_ScratchBuffer]
    private static readonly Dictionary<int, Color> TmpGroupColors = new();

    public override void Regenerate()
    {
        Dirty = false;
        ClearSubMeshes(MeshParts.All);
        Map map = Map;
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        TmpGroupColors.Clear();
        foreach (IntVec3 cell in section.CellRect)
        {
            if (!groupComp.TryGetGroupIdAt(cell, out int groupId) ||
                !ULS_OverlayLayers.NeedsOverviewCellMark(map, cell, allGhosts: false))
            {
                continue;
            }

            bool ghostCell = !ULS_OverlayLayers.NeedsOverviewCellMark(map, cell, allGhosts: true);
            if (!TmpGroupColors.TryGetValue(groupId, out Color color))
            {
                color = ULS_OverlayLayers.GroupColor(autoComp, groupId, ULS_OverlayDraw.CellMarkAlpha);
                TmpGroupColors[groupId] = color;
            }

            ULS_OverlayDraw.PrintInsetFrame(this, cell,
                ULS_OverlayDraw.InsetFrameMaterial(color, ghostCell),
                ULS_OverlayDraw.InsetFrameMaterial(ULS_Palette.CellMarkShadow, ghostCell));
        }

        TmpGroupColors.Clear();
        FinalizeMesh(MeshParts.All);
    }

    public override void DrawLayer()
    {
        if (!Visible)
        {
            return;
        }

        if (Dirty)
        {
            section.RegenerateSingleLayer(this);
        }

        bool allGhosts = ULS_OverlayLayers.AllGroupGhosts(ULS_OverlayLayers.ActiveAllGroups());
        foreach (LayerSubMesh subMesh in subMeshes)
        {
            subMesh.disabled = allGhosts && subMesh.material.renderQueue == ULS_OverlayDraw.InsetFrameGhostCellQueue;
        }

        base.DrawLayer();
    }
}
