namespace Universal_Lift_Structure;

internal sealed class ULS_AutoGroupRecord
{
    public ULS_PassageGroupKind kind = ULS_PassageGroupKind.Door;

    public CompProperties_ULS_AutoGroupMarker props;

    public string filterUid;
    public ULS_PawnFilterRule filterRule;
    public Color filterColor;
    public int filterColorSlot;
    public bool filterFollowsDefault;

    public Building_LiftController representative;

    public bool allMembersPowered = true;

    public bool disabled;

    public bool lowerAccepted = true;

    public int membershipRevision;

    public List<IntVec3> scanCells;

    public HashSet<IntVec3> scanCellsSet;

    public CellRect scanBounds = CellRect.Empty;

    public readonly ULS_OverlayDraw.ScanBandCache scanBand = new();

    public int lastOpenReasonTick = int.MinValue;

    public int lastThreatTick = int.MinValue;

    public int nextToggleAllowedTick;

    public bool lastLowerFailed;

    public int nextCheckTick;

    public int doorDueTick = int.MaxValue;

    public bool doorBaselineDecided;

    public readonly List<Pawn> doorSuspects = new();

    public bool lastSensing;
}
