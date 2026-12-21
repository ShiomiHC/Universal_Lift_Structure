namespace Universal_Lift_Structure;

internal static class ULS_LowerRoofPreview
{
    private static readonly ULS_RefreshGate Gate = new();
    private static int lastHoverFrame = -1;
    private static int lastMapId = -1;
    private static readonly List<int> LastGroups = new();
    private static readonly List<IntVec3> CollapseCells = new();

    [ULS_ScratchBuffer]
    private static readonly List<int> TmpGroups = new();

    internal static void DrawHovered(List<Building_LiftController> representatives)
    {
        Map map = representatives.Count == 0 ? null : representatives[0].Map;
        if (map == null)
        {
            return;
        }

        using var projection = ULS_MapDrawing.Enter?.Invoke(map, false);
        TmpGroups.Clear();
        for (int i = 0; i < representatives.Count; i++)
        {
            TmpGroups.Add(representatives[i].ControllerGroupId);
        }

        TmpGroups.Sort();
        bool restarted = lastHoverFrame != RealTime.frameCount - 1 || lastMapId != map.uniqueID;
        bool groupsChanged = !SameGroups();
        lastHoverFrame = RealTime.frameCount;
        if (restarted || groupsChanged || Gate.Due(fast: false))
        {
            Recompute(map, representatives);
        }

        TmpGroups.Clear();
        if (CollapseCells.Count > 0)
        {
            Color color = ULS_Palette.LandingConflict;
            color.a = ULS_OverlayDraw.SelectedOutlineAlpha;
            ULS_OverlayDraw.DrawOutline(CollapseCells, color, ULS_OverlayDraw.AltProblemCell,
                shader: ShaderDatabase.MetaOverlay);
        }
    }

    private static bool SameGroups()
    {
        if (LastGroups.Count != TmpGroups.Count)
        {
            return false;
        }

        for (int i = 0; i < TmpGroups.Count; i++)
        {
            if (LastGroups[i] != TmpGroups[i])
            {
                return false;
            }
        }

        return true;
    }

    private static void Recompute(Map map, List<Building_LiftController> representatives)
    {
        lastMapId = map.uniqueID;
        LastGroups.Clear();
        LastGroups.AddRange(TmpGroups);
        CollapseCells.Clear();
        CollapseCells.AddRange(ULS_RoofCollapsePrediction.WouldCollapse(map, FootprintOf(map, representatives)));
    }

    internal static HashSet<IntVec3> FootprintOf(Map map, List<Building_LiftController> representatives)
    {
        HashSet<IntVec3> footprint = new HashSet<IntVec3>();
        for (int i = 0; i < representatives.Count; i++)
        {
            footprint.UnionWith(representatives[i].CollectLowerTargetFootprint(map));
        }

        return footprint;
    }

    internal static void ClearStaticCaches()
    {
        LastGroups.Clear();
        CollapseCells.Clear();
        lastHoverFrame = -1;
        lastMapId = -1;
        Gate.Expire();
    }

    internal static bool IsEmpty => LastGroups.Count == 0 && CollapseCells.Count == 0;
}
