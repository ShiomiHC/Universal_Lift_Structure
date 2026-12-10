namespace Universal_Lift_Structure;

internal sealed class ULS_LiftStructureRecord : IExposable
{
    internal IntVec3 expectedPosition;

    internal bool doorOpen;

    internal float doorOpenPct;

    public void ExposeData()
    {
        Scribe_Values.Look(ref expectedPosition, "expectedPosition", IntVec3.Invalid);
        Scribe_Values.Look(ref doorOpen, "doorOpen", false);
        Scribe_Values.Look(ref doorOpenPct, "doorOpenPct", 0f);
    }
}

internal sealed class ULS_LiftHolderEntry : IExposable
{
    internal Building_LiftController holder;

    internal Building structure;

    internal ULS_LiftStructureRecord record;

    public void ExposeData()
    {
        Scribe_References.Look(ref holder, "holder");
        Scribe_References.Look(ref structure, "structure");
        Scribe_Deep.Look(ref record, "record");
    }
}

internal sealed class ULS_LiftRunProgress
{
    public ULS_LiftDirection direction;

    public float raised01;

    public int baseStructureTicks;

    public int floorStructureTicks;

    public float pillarFraction01;

    public float coverFraction01;

    public float coverLiftShare01;

    public bool frozen;

    public bool held;

    public bool contentInContainer = true;

    public ULS_GroupSinkCurve sinkCurve = ULS_GroupSinkCurve.Undetermined;

    internal ULS_LiftRunProgress Clone()
    {
        return (ULS_LiftRunProgress)MemberwiseClone();
    }

    internal void ExposeFields()
    {
        Scribe_Values.Look(ref direction, "direction", ULS_LiftDirection.Raising);
        Scribe_Values.Look(ref raised01, "raised01", 0f);
        Scribe_Values.Look(ref baseStructureTicks, "baseStructureTicks");
        Scribe_Values.Look(ref floorStructureTicks, "floorStructureTicks");
        Scribe_Values.Look(ref pillarFraction01, "pillarFraction01", 0f);
        Scribe_Values.Look(ref coverFraction01, "coverFraction01", 0f);
        Scribe_Values.Look(ref coverLiftShare01, "coverLiftShare01", 0f);
        Scribe_Values.Look(ref frozen, "frozen", false);
        Scribe_Values.Look(ref held, "held", false);
        Scribe_Values.Look(ref contentInContainer, "contentInContainer", true);
        float sinkPerHiddenUnit = sinkCurve.S;
        float sinkAnchorVisible01 = sinkCurve.AnchorVisible01;
        float sinkAnchorDrop = sinkCurve.AnchorDrop;
        Scribe_Values.Look(ref sinkPerHiddenUnit, "sinkPerHiddenUnit", -1f);
        Scribe_Values.Look(ref sinkAnchorVisible01, "sinkAnchorVisible01", 1f);
        Scribe_Values.Look(ref sinkAnchorDrop, "sinkAnchorDrop", 0f);
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            sinkCurve = ULS_GroupSinkCurve.FromLowered(sinkPerHiddenUnit, sinkAnchorVisible01, sinkAnchorDrop);
        }
    }
}

internal sealed class ULS_LiftRunSaveRecord : IExposable
{
    public int groupId;

    public ULS_LiftRunProgress progress = new ULS_LiftRunProgress();

    public int anchorTick;

    public int ticksTotal;

    public List<IntVec3> memberCells;

    public List<ULS_LiftHolderEntry> holderEntries;

    public void ExposeData()
    {
        Scribe_Values.Look(ref groupId, "groupId");
        progress.ExposeFields();
        Scribe_Values.Look(ref anchorTick, "anchorTick");
        Scribe_Values.Look(ref ticksTotal, "ticksTotal");
        Scribe_Collections.Look(ref memberCells, "memberCells", LookMode.Value);
        Scribe_Collections.Look(ref holderEntries, "holderEntries", LookMode.Deep);
    }
}

internal sealed class ULS_PendingLiftRun
{
    internal ULS_LiftRunProgress progress;

    internal readonly List<IntVec3> memberCells = new List<IntVec3>();

    internal readonly List<ULS_LiftHolderEntry> holderEntries = new List<ULS_LiftHolderEntry>();
}
