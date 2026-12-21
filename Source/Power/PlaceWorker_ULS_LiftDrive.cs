namespace Universal_Lift_Structure;

public class PlaceWorker_ULS_LiftDrive : PlaceWorker
{
    [ULS_ScratchBuffer]
    private static readonly List<IntVec3> TmpPreviewCells = new();

    public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
    {
        bool selectedCall = thing is { Spawned: true } && thing.Position == center;

        if (selectedCall && thing.TryGetComp<Comp_ULS_LiftDrive>() != null)
        {
            return;
        }

        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        ULS_OverlayWhen when = selectedCall ? ULS_OverlayWhen.Selected : ULS_OverlayWhen.Placing;
        bool drawRange = (settings.overlayPowerRange & when) != 0;
        bool drawLinks = !selectedCall && settings.overlayPowerLink;
        if (!drawRange && !drawLinks)
        {
            return;
        }

        Map map = Find.CurrentMap;
        using var projection = ULS_MapDrawing.Enter?.Invoke(map, false);
        if (!center.InBounds(map))
        {
            return;
        }

        ThingDef driveDef = def.entityDefToBuild as ThingDef ?? def;
        CompProperties_ULS_LiftDrive props = driveDef.GetCompProperties<CompProperties_ULS_LiftDrive>();
        if (props == null)
        {
            ULS_LogText.ReportOnce("ULS_Log_Warning_Visual_PowerRange_PlaceWorkerNoDrive", driveDef.shortHash ^ 0x554C5352, driveDef.defName);
            return;
        }

        if (drawLinks)
        {
            ULS_PowerLinkPreview.DrawForDrive(map, driveDef, props.radius, center, rot, thing);
        }

        if (!drawRange)
        {
            return;
        }

        TmpPreviewCells.Clear();
        ULS_PowerRange.CollectRadiusCells(GenAdj.OccupiedRect(center, rot, driveDef.size), props.radius, map,
            TmpPreviewCells);
        Color color = ULS_Palette.PowerRange;
        color.a = ULS_OverlayDraw.SelectedOutlineAlpha;
        ULS_OverlayDraw.DrawOutline(TmpPreviewCells, color, ULS_OverlayDraw.AltPowerRange,
            shader: ShaderDatabase.MetaOverlay);
        TmpPreviewCells.Clear();
    }
}
