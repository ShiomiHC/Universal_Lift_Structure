using F = Universal_Lift_Structure.ULS_MapMeshFlagDefOf;

namespace Universal_Lift_Structure;

internal enum ULS_LookEvent { Availability, Color, Mode, Membership, Panel, Sensing, Warning }

internal sealed partial class ULS_RenderDirty
{
    private static ulong PanelFlags => (ulong)F.ULS_ControllerCover | F.ULS_ControllerGlow;
    private static ulong FrameFlags => PanelFlags | F.ULS_WaterDeckUnderside;
    private static ulong LookFlags => FrameFlags | F.ULS_OverviewCellMarks;

    private readonly record struct LookRule(ulong flags, bool adjacent = false, bool drive = true, bool signal = false);

    private static LookRule Rule(ULS_LookEvent change) => change switch
    {
        ULS_LookEvent.Availability => new(PanelFlags),
        ULS_LookEvent.Color => new((ulong)F.ULS_ControllerGlow | F.ULS_OverviewCellMarks, drive: false),
        ULS_LookEvent.Mode => new(PanelFlags | F.ULS_OverviewCellMarks),
        ULS_LookEvent.Membership => new(LookFlags),
        ULS_LookEvent.Panel => new(PanelFlags, adjacent: true),
        ULS_LookEvent.Sensing or ULS_LookEvent.Warning => new(F.ULS_ControllerGlow, drive: false, signal: true),
        _ => throw new ArgumentOutOfRangeException(nameof(change))
    };

    private void Mark(IntVec3 cell, ulong flags, bool adjacent = false)
    {
        if (flags != 0 && cell.InBounds(Map))
        {
            Map.mapDrawer.MapMeshDirty(cell, flags, adjacent, regenAdjacentSections: false);
        }
    }

    internal void Look(IntVec3 cell, ULS_LookEvent change, int groupId = 0)
    {
        LookRule rule = Rule(change);
        ULS_Utility.TryGetControllerAt(Map, cell, out Building_LiftController controller);
        bool model = rule.signal && controller != null && ULS_LiftPresenter.ControllerModelTopsFor(controller, out _);
        bool drive = rule.drive || model && owner.HasPrintedPanelAt(groupId, cell);
        CellRect rect = controller?.OccupiedRect() ?? CellRect.SingleCell(cell);
        Mark(cell, rule.flags, rule.adjacent);
        if (rule.signal)
        {
            owner.RenderView.CellIndex.Report(CellRect.SingleCell(cell), ULS_CellChangeKind.ControllerGlow);
        }

        if (drive && controller != null && ULS_LiftPresentation.AnimationActive(Map) && ULS_HeldSet.IsHeld(controller))
        {
            owner.HeldReprint.QueueHeldReprint(controller);
        }
        else if (drive)
        {
            foreach (IntVec3 covered in rect)
            {
                Notify(Change.Look, covered, MapMeshFlagDefOf.Things);
            }
            return;
        }

        if (!rule.signal || model && change == ULS_LookEvent.Warning)
        {
            owner.RenderView.CellIndex.Report(rect, ULS_CellChangeKind.Things);
        }
    }
}
