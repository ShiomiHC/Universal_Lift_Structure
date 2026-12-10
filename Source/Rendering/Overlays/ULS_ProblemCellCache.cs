namespace Universal_Lift_Structure;

internal sealed class ULS_ProblemCellCache
{
    internal static readonly Color[] KindColors =
    {
        ULS_Palette.PowerOff, ULS_Palette.WaterUnsupported, ULS_Palette.LandingConflict,
        ULS_OverlayDraw.OverhangColor, ULS_Palette.ExternalCellCheck
    };

    internal static int KindIndex(ULS_LiftBlockKind kind) => kind switch
    {
        ULS_LiftBlockKind.PowerOff => 0,
        ULS_LiftBlockKind.WaterUnsupported => 1,
        ULS_LiftBlockKind.NonDestroyable => 2,
        ULS_LiftBlockKind.OverhangUncovered => 3,
        ULS_LiftBlockKind.ExternalCellCheck => 4
    };

    internal ULS_GroupLiftVerdict raise;
    internal ULS_GroupLiftVerdict lower;
    internal bool verdictBuilt;
    internal readonly List<IntVec3>[] kindCells = NewCellLists(KindColors.Length);
    internal readonly ULS_OverlayDraw.OutlineCache[] kindOutlines = NewOutlineCaches(KindColors.Length);
    internal readonly List<ULS_OverhangBand> bands = new();

    internal CellRect anomalyExtent = CellRect.Empty;

    internal readonly ULS_RefreshGate landingGate;
    internal int landingRevision = -1;
    internal readonly List<IntVec3> landingCells = new();
    internal readonly ULS_OverlayDraw.OutlineCache landingOutline = new();

    internal ULS_ProblemCellCache(int groupId)
    {
        landingGate = new ULS_RefreshGate(groupId * 397);
    }

    private static List<IntVec3>[] NewCellLists(int count)
    {
        var lists = new List<IntVec3>[count];
        for (int i = 0; i < count; i++)
        {
            lists[i] = new List<IntVec3>();
        }

        return lists;
    }

    private static ULS_OverlayDraw.OutlineCache[] NewOutlineCaches(int count)
    {
        var caches = new ULS_OverlayDraw.OutlineCache[count];
        for (int i = 0; i < count; i++)
        {
            caches[i] = new ULS_OverlayDraw.OutlineCache();
        }

        return caches;
    }
}
