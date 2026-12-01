using Verse.Sound;

namespace Universal_Lift_Structure;

internal enum ULS_LiftDirection
{
    Raising,
    Lowering
}

internal sealed class ULS_GroupLiftRun
{
    private const float PillarSegmentRatio = 0.1f;
    private const int PillarSegmentMinTicks = 20;

    private const float CoverSegmentRatio = 0.25f;
    internal const int CoverLiftTicks = 12;
    private const int CoverTicksPerCell = 15;
    private const int CoverSlideCapTicks = 120;

    private const float MaxSegmentShare = 0.99f;

    internal static int PillarTicksFor(int wallTicks)
    {
        return Math.Max((int)MathF.Round(wallTicks * PillarSegmentRatio), PillarSegmentMinTicks);
    }

    internal static int CoverTicksFor(int wallTicks, int span)
    {
        return Math.Max((int)MathF.Round(wallTicks * CoverSegmentRatio),
            CoverLiftTicks + Math.Min(CoverTicksPerCell * Math.Max(1, span), CoverSlideCapTicks));
    }

    internal static void ClampSegments(ref float pillarFraction01, ref float coverFraction01,
        ref float coverLiftShare01, int groupId)
    {
        pillarFraction01 = Math.Clamp(pillarFraction01, 0f, MaxSegmentShare);
        float cover = Math.Clamp(coverFraction01, 0f, MaxSegmentShare - pillarFraction01);
        if (cover != coverFraction01)
        {
            ULS_LogText.Report("ULS_Log_Warning_Save_LiftRun_CoverFractionClamped", groupId, coverFraction01, pillarFraction01,
                cover);
        }

        coverFraction01 = cover;
        coverLiftShare01 = Math.Clamp(coverLiftShare01, 0f, 1f);
    }

    internal ULS_LiftRunProgress CaptureProgress(int now)
    {
        return new ULS_LiftRunProgress
        {
            direction = direction,
            raised01 = Raised01(now),
            baseStructureTicks = baseStructureTicks,
            floorStructureTicks = floorStructureTicks,
            pillarFraction01 = pillarFraction01,
            coverFraction01 = coverFraction01,
            coverLiftShare01 = coverLiftShare01,
            frozen = frozen,
            held = held,
            contentInContainer = contentInContainer,
            sinkCurve = sinkCurve,
        };
    }

    internal int groupId;

    internal ULS_LiftDirection direction;

    internal bool contentInContainer;

    internal float raised01AtAnchor;

    internal int anchorTick;

    internal int ticksTotal;

    internal int baseStructureTicks;

    internal int floorStructureTicks;

    internal float pillarFraction01;

    internal float coverFraction01;

    internal float coverLiftShare01;

    private float StructureFloor01 => pillarFraction01 + coverFraction01;

    internal float speedFactor = 1f;

    internal bool frozen;

    internal bool held;

    internal int endTick;

    internal bool settled;

    internal readonly List<Building_LiftController> holders = new List<Building_LiftController>();

    internal readonly List<Building_LiftController> members = new List<Building_LiftController>();

    internal readonly Dictionary<Building_LiftController, Building> structureByHolder =
        new Dictionary<Building_LiftController, Building>();

    internal readonly Dictionary<Building, ULS_LiftStructureRecord> structureRecords =
        new Dictionary<Building, ULS_LiftStructureRecord>();

    internal readonly HashSet<Thing> coverThings = new HashSet<Thing>();

    internal Sustainer ambience;

    internal Building_LiftController soundAnchor;

    internal ULS_LiftSoundTier soundTier;

    internal ULS_GroupSinkCurve sinkCurve = ULS_GroupSinkCurve.Undetermined;

    internal float sinkDepthRate = -1f;
    internal readonly Dictionary<Building, float> structureSinkCache = new Dictionary<Building, float>();

    internal bool SinkEvaluated => sinkDepthRate >= 0f;

    internal sbyte coverSealSide;

    internal readonly ULS_GroupDrawContext drawContext = new ULS_GroupDrawContext();

    internal readonly ULS_LiftDrawPlan drawPlan = new ULS_LiftDrawPlan();

    internal readonly ULS_LiftClipRenderer.NeighborSourceMemo neighborSourceMemo =
        new ULS_LiftClipRenderer.NeighborSourceMemo();

    internal bool ownsGround;

    internal void CollectHeldStructures(List<Building> structures)
    {
        structures.Clear();
        foreach (Building_LiftController holder in holders)
        {
            Building structure = StructureHeldBy(holder);
            if (structure != null && !structures.Contains(structure))
            {
                structures.Add(structure);
            }
        }
    }

    internal bool WantsContainer(int now)
    {
        return Raised01(now) < 1f && Openness01(now) >= ULS_AutoGroupPathing.PassThroughThreshold01;
    }

    internal bool DoorOpenFor(Building structure)
    {
        return structure != null && structureRecords.TryGetValue(structure, out ULS_LiftStructureRecord record) &&
               record.doorOpen;
    }

    internal float DoorOpenPctFor(Building structure)
    {
        return structure != null && structureRecords.TryGetValue(structure, out ULS_LiftStructureRecord record)
            ? record.doorOpenPct
            : 0f;
    }

    internal void CollectMemberCells(HashSet<IntVec3> cells)
    {
        cells.Clear();
        for (int i = 0; i < members.Count; i++)
        {
            Building_LiftController member = members[i];
            if (member is not { Spawned: true })
            {
                continue;
            }

            foreach (IntVec3 cell in member.OccupiedRect())
            {
                cells.Add(cell);
            }
        }
    }

    internal int sunShadowVersion;

    internal CellRect? sunShadowFanoutRect;

    internal readonly Dictionary<int, ulong> deferredSectionDirty = new Dictionary<int, ulong>();

    internal bool TryGetShadowReachRect(out CellRect rect)
    {
        rect = CellRect.Empty;
        bool any = false;
        for (int i = 0; i < members.Count; i++)
        {
            if (members[i] is { Spawned: true } member)
            {
                rect = any ? rect.Encapsulate(member.OccupiedRect()) : member.OccupiedRect();
                any = true;
            }
        }

        foreach (Building structure in structureRecords.Keys)
        {
            if (TryGetStructureDrawPose(structure, out IntVec3 cell, out Rot4 rot))
            {
                CellRect footprint = GenAdj.OccupiedRect(cell, rot, structure.def.Size);
                rect = any ? rect.Encapsulate(footprint) : footprint;
                any = true;
            }
        }

        return any;
    }

    private readonly HashSet<IntVec3> memberCells = new HashSet<IntVec3>();
    private readonly HashSet<Building> structureSet = new HashSet<Building>();

    internal HashSet<IntVec3> MemberCells
    {
        get
        {
            EnsureContentSets();
            return memberCells;
        }
    }

    internal HashSet<Building> StructureSet
    {
        get
        {
            EnsureContentSets();
            return structureSet;
        }
    }

    internal void ForgetContentSets()
    {
        memberCells.Clear();
        holderIndex.built = false;
    }

    private readonly Dictionary<Building, List<Building_LiftController>> holdersByStructure =
        new Dictionary<Building, List<Building_LiftController>>();
    private readonly List<List<Building_LiftController>> holderListPool = new List<List<Building_LiftController>>();

    private sealed class HolderIndexStamp
    {
        public bool built;
        public int holders;
        public int mapped;
        public bool container;
    }

    private readonly HolderIndexStamp holderIndex = new HolderIndexStamp();

    private List<Building_LiftController> HolderCandidates(Building structure)
    {
        if (!holderIndex.built || holderIndex.holders != holders.Count || holderIndex.mapped != structureByHolder.Count ||
            holderIndex.container != contentInContainer)
        {
            RebuildHolderIndex();
        }

        return structure != null && holdersByStructure.TryGetValue(structure, out List<Building_LiftController> list)
            ? list
            : null;
    }

    private void RebuildHolderIndex()
    {
        RecycleHolderBuckets();
        for (int i = 0; i < holders.Count; i++)
        {
            Building held = StructureHeldBy(holders[i]);
            if (held != null)
            {
                AddHolderCandidate(held, holders[i]);
            }
        }

        holderIndex.built = true;
        holderIndex.holders = holders.Count;
        holderIndex.mapped = structureByHolder.Count;
        holderIndex.container = contentInContainer;
    }

    private void RecycleHolderBuckets()
    {
        foreach (List<Building_LiftController> list in holdersByStructure.Values)
        {
            list.Clear();
            holderListPool.Add(list);
        }

        holdersByStructure.Clear();
    }

    private void AddHolderCandidate(Building held, Building_LiftController holder)
    {
        if (!holdersByStructure.TryGetValue(held, out List<Building_LiftController> list))
        {
            if (holderListPool.Count > 0)
            {
                list = holderListPool[holderListPool.Count - 1];
                holderListPool.RemoveAt(holderListPool.Count - 1);
            }
            else
            {
                list = new List<Building_LiftController>(1);
            }

            holdersByStructure[held] = list;
        }

        list.Add(holder);
    }

    private Building_LiftController FirstHolderOf(Building structure)
    {
        List<Building_LiftController> candidates = HolderCandidates(structure);
        if (candidates == null)
        {
            return null;
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            if (ReferenceEquals(StructureHeldBy(candidates[i]), structure))
            {
                return candidates[i];
            }
        }

        return null;
    }

    private void EnsureContentSets()
    {
        if (memberCells.Count > 0)
        {
            return;
        }

        CollectMemberCells(memberCells);
        structureSet.Clear();
        foreach (Building structure in structureRecords.Keys)
        {
            if (structure != null)
            {
                structureSet.Add(structure);
            }
        }
    }

    internal void CollectDrawMembers(List<Building_LiftController> outMembers)
    {
        outMembers.Clear();
        for (int i = 0; i < members.Count; i++)
        {
            Building_LiftController member = members[i];
            if (member is { Spawned: true })
            {
                outMembers.Add(member);
            }
        }
    }

    internal void CollectDrawStructures(List<Building> outStructures)
    {
        outStructures.Clear();
        foreach (Building structure in structureRecords.Keys)
        {
            if (structure?.def != null)
            {
                outStructures.Add(structure);
            }
        }
    }

    internal Building_LiftController DrawHolderFor(Building structure)
    {
        return AnchorHolderFor(structure) ?? FirstHolderOf(structure);
    }

    internal Building_LiftController AnchorHolderFor(Building structure)
    {
        List<Building_LiftController> candidates = HolderCandidates(structure);
        if (candidates == null)
        {
            return null;
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            Building_LiftController holder = candidates[i];
            if (!ReferenceEquals(StructureHeldBy(holder), structure))
            {
                continue;
            }

            if (structure.Spawned ? holder.Position == structure.Position : ULS_LoweredContents.IsMultiCell(structure.def))
            {
                return holder;
            }
        }

        return null;
    }

    internal bool TryGetStructureDrawPose(Building structure, out IntVec3 cell, out Rot4 rot)
    {
        cell = IntVec3.Invalid;
        rot = Rot4.North;
        if (structure?.def == null)
        {
            return false;
        }

        if (!contentInContainer)
        {
            cell = structure.Position;
            rot = structure.Rotation;
            return cell.IsValid;
        }

        Building_LiftController holder = AnchorHolderFor(structure) ?? FirstHolderOf(structure);
        if (holder == null)
        {
            return false;
        }

        cell = holder.LoweredAnchor;
        rot = holder.LoweredRotation;
        return cell.IsValid;
    }

    private Building StructureHeldBy(Building_LiftController holder)
    {
        return structureByHolder.TryGetValue(holder, out Building mapped) ? mapped : holder.LoweredEdifice;
    }

    internal float DistanceAtAnchor =>
        direction == ULS_LiftDirection.Raising ? 1f - raised01AtAnchor : raised01AtAnchor;

    internal float Raised01(int now)
    {
        if (frozen || held || ticksTotal <= 0)
        {
            return raised01AtAnchor;
        }

        float sign = direction == ULS_LiftDirection.Raising ? 1f : -1f;
        float raised01 = raised01AtAnchor + sign * (now - anchorTick) / (float)ticksTotal;
        return Math.Clamp(raised01, 0f, 1f);
    }

    internal int RemainingTicks(int now)
    {
        if (frozen || held || ticksTotal <= 0)
        {
            return Math.Max(0, (int)Math.Ceiling(DistanceAtAnchor * (double)ticksTotal - 1e-4));
        }

        return Math.Max(0, endTick - now);
    }

    internal bool InPillarSegment(int now)
    {
        return pillarFraction01 > 0f && Raised01(now) < pillarFraction01;
    }

    internal bool InCoverSegment(int now)
    {
        float raised01 = Raised01(now);
        return coverFraction01 > 0f && raised01 >= pillarFraction01 && raised01 < StructureFloor01;
    }

    private float CoverTravel01(int now)
    {
        float raised01 = Raised01(now);
        if (raised01 >= StructureFloor01)
        {
            return 0f;
        }

        return coverFraction01 > 0f ? Math.Clamp(1f - (raised01 - pillarFraction01) / coverFraction01, 0f, 1f) : 1f;
    }

    internal float CoverSlide01(int now)
    {
        float slideShare = 1f - coverLiftShare01;
        float travel = CoverTravel01(now);
        return slideShare > 0f ? Math.Clamp(travel / slideShare, 0f, 1f) : travel > 0f ? 1f : 0f;
    }

    internal float CoverLift01(int now)
    {
        float liftShare = coverLiftShare01;
        float travel = CoverTravel01(now);
        return liftShare > 0f ? Math.Clamp((travel - (1f - liftShare)) / liftShare, 0f, 1f) : travel >= 1f ? 1f : 0f;
    }

    internal float StructureOpenness01(int now)
    {
        float raised01 = Raised01(now);
        float floor = StructureFloor01;
        if (raised01 < floor)
        {
            return 1f;
        }

        return Math.Clamp((1f - raised01) / (1f - floor), 0f, 1f);
    }

    internal float StructureHeight01(int now)
    {
        return 1f - StructureOpenness01(now);
    }

    internal bool TryGetStructureVisible01(out float visible01)
    {
        int now = Find.TickManager.TicksGame;
        if (InPillarSegment(now))
        {
            visible01 = 0f;
            return false;
        }

        visible01 = StructureVisible01(now);
        return true;
    }

    internal float StructureVisible01(int tick)
    {
        return float.Lerp(ULS_LiftClipRenderer.LoweredLevel, 1f, Math.Clamp(1f - StructureOpenness01(tick), 0f, 1f));
    }

    internal bool TryGetDrawVisible01(ULS_LiftPresenter presenter, out float visible01)
    {
        if (!TryGetStructureVisible01(out float raw))
        {
            visible01 = 0f;
            return false;
        }

        visible01 = presenter.DrawVisible01(this, raw);
        return true;
    }

    internal float PillarSink01(int now)
    {
        float pillarFraction = pillarFraction01;
        float raised01 = Raised01(now);
        if (pillarFraction <= 0f || raised01 >= pillarFraction)
        {
            return 0f;
        }

        return Math.Clamp(1f - raised01 / pillarFraction, 0f, 1f);
    }

    internal float ThresholdRaised01
    {
        get
        {
            return 1f - ULS_AutoGroupPathing.PassThroughThreshold01 * (1f - StructureFloor01);
        }
    }

    internal float Openness01(int now)
    {
        float raised01 = Raised01(now);
        float pillarFraction = pillarFraction01;
        float threshold01 = ULS_AutoGroupPathing.PassThroughThreshold01;
        float floor = StructureFloor01;
        float openness01 = pillarFraction > 0f && raised01 < pillarFraction
            ? threshold01 + (1f - threshold01) * raised01 / pillarFraction
            : raised01 < floor
                ? 1f
                : Math.Clamp((1f - raised01) / (1f - floor), 0f, 1f);
        return raised01 <= ThresholdRaised01 ? Math.Max(openness01, threshold01) : openness01;
    }
}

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

public partial class ULS_ControllerGroupMapComponent
{
    private readonly Dictionary<int, ULS_GroupLiftRun> liftRunsByGroupId =
        new Dictionary<int, ULS_GroupLiftRun>();

    private readonly Dictionary<int, ULS_PendingLiftRun> pendingRunsByGroupId =
        new Dictionary<int, ULS_PendingLiftRun>();

    private List<ULS_LiftRunSaveRecord> liftRunSaveRecords;

    private bool liftRunsLoadBound;

    internal ULS_GroupLiftRun TryGetLiftRun(int groupId)
    {
        if (groupId < 1 || !liftRunsByGroupId.TryGetValue(groupId, out ULS_GroupLiftRun run))
        {
            return null;
        }

        return run.settled ? null : run;
    }

    internal Building StructureFor(Building_LiftController holder)
    {
        if (holder == null)
        {
            return null;
        }

        ULS_GroupLiftRun run = holder.AttachedLiftRun;
        if (run != null && !run.contentInContainer &&
            run.structureByHolder.TryGetValue(holder, out Building structure))
        {
            return structure;
        }

        return holder.LoweredEdifice;
    }

    internal static void MarkGroupSinkEvaluated(ULS_GroupLiftRun run, float depthRate)
    {
        run.sinkDepthRate = depthRate;
    }

    internal static void InvalidateGroupSink(ULS_GroupLiftRun run)
    {
        run.sinkDepthRate = -1f;
        run.structureSinkCache.Clear();
    }

    internal static void RaiseGroupSink(ULS_GroupLiftRun run, float sinkPerHiddenUnit, float visible01)
    {
        run.sinkCurve = run.sinkCurve.Raised(sinkPerHiddenUnit, visible01);
    }

    internal IEnumerable<ULS_GroupLiftRun> InFlightLiftRuns => liftRunsByGroupId.Values;

    internal bool HasAnyLiftRun => liftRunsByGroupId.Count > 0;

    public bool HasActiveLiftInGroup(int groupId)
    {
        return TryGetLiftRun(groupId) != null;
    }

    internal bool IsGroupLiftFrozen(int groupId)
    {
        return TryGetLiftRun(groupId) is { frozen: true };
    }

    internal bool IsGroupRaiseHeld(int groupId)
    {
        return TryGetLiftRun(groupId) is { held: true };
    }

    public bool HasActiveLiftInGroup(int groupId, ULS_LiftActionRequest towards)
    {
        if (towards == ULS_LiftActionRequest.None)
        {
            return false;
        }

        ULS_GroupLiftRun run = TryGetLiftRun(groupId);
        if (run == null)
        {
            return false;
        }

        return (towards == ULS_LiftActionRequest.Raise) == (run.direction == ULS_LiftDirection.Raising);
    }

    private static void Reanchor(ULS_GroupLiftRun run, int now)
    {
        run.raised01AtAnchor = run.Raised01(now);
        run.anchorTick = now;
        RecomputeEndTick(run);
    }

    private static void RecomputeEndTick(ULS_GroupLiftRun run)
    {
        run.endTick = run.anchorTick +
            (int)Math.Ceiling(run.DistanceAtAnchor * (double)run.ticksTotal - 1e-4);
    }

    private static float GroupSpeedFor(List<Building_LiftController> members)
    {
        float speedSum = 0f;
        int count = 0;
        foreach (Building_LiftController member in members)
        {
            if (member is { Spawned: true })
            {
                speedSum += member.PowerBlockSpeedFactor;
                count++;
            }
        }

        return count > 0 ? speedSum / count : 1f;
    }

    private static void SetRunSegments(ULS_GroupLiftRun run, float pillarFraction, float coverFraction,
        float coverLiftShare)
    {
        if (run.pillarFraction01 == pillarFraction && run.coverFraction01 == coverFraction &&
            run.coverLiftShare01 == coverLiftShare)
        {
            return;
        }

        float raised01 = run.raised01AtAnchor;
        if (raised01 > 0f && raised01 < 1f)
        {
            Span<float> from = stackalloc float[5];
            Span<float> to = stackalloc float[5];
            FillSegmentBreaks(from, run.pillarFraction01, run.coverFraction01, run.coverLiftShare01);
            FillSegmentBreaks(to, pillarFraction, coverFraction, coverLiftShare);
            int segment = 3;
            while (segment > 0 && raised01 < from[segment])
            {
                segment--;
            }

            float width = from[segment + 1] - from[segment];
            float within = width > 0f ? (raised01 - from[segment]) / width : 0f;
            run.raised01AtAnchor = Math.Clamp(to[segment] + within * (to[segment + 1] - to[segment]), 0f, 1f);
        }

        run.pillarFraction01 = pillarFraction;
        run.coverFraction01 = coverFraction;
        run.coverLiftShare01 = coverLiftShare;
    }

    private static void FillSegmentBreaks(Span<float> breaks, float pillarFraction, float coverFraction,
        float coverLiftShare)
    {
        breaks[0] = 0f;
        breaks[1] = pillarFraction;
        breaks[2] = pillarFraction + coverFraction * coverLiftShare;
        breaks[3] = pillarFraction + coverFraction;
        breaks[4] = 1f;
    }

    internal void ApplyRunRate(ULS_GroupLiftRun run)
    {
        int wall = ULS_LiftDuration.TicksAtSpeed(run.baseStructureTicks, run.floorStructureTicks, GroupSpeedFor(run.members));
        bool water = run.pillarFraction01 > 0f;
        foreach (Building_LiftController member in run.members)
        {
            if (member is { Spawned: true })
            {
                water = Comp_ULS_ControllerDeck.IsWaterVariant(member);
                break;
            }
        }

        int pillar = water ? ULS_GroupLiftRun.PillarTicksFor(wall) : 0;
        int cover = ULS_GroupLiftRun.CoverTicksFor(wall, ULS_CoverCloseLayout.Span(run.members));
        int total = wall + pillar + cover;

        if (!run.frozen && !run.held)
        {
            Reanchor(run, Find.TickManager.TicksGame);
        }

        SetRunSegments(run, pillar / (float)total, cover / (float)total, ULS_GroupLiftRun.CoverLiftTicks / (float)cover);
        run.ticksTotal = total;
        float newFactor = run.baseStructureTicks / (float)wall;
        if (newFactor != run.speedFactor)
        {
            for (int i = 0; i < run.members.Count; i++)
            {
                if (run.members[i] is { Spawned: true } member)
                {
                    member.NotifyPowerDemandChanged();
                }
            }
        }

        run.speedFactor = newFactor;
        RecomputeEndTick(run);
    }

    internal void NotifyLiftSpeedChanged(List<Building_LiftController> controllers)
    {
        if (controllers == null)
        {
            return;
        }

        using var _ = new PooledHashSet<int>(out var rewrittenGroupIds);
        foreach (Building_LiftController controller in controllers)
        {
            ULS_GroupLiftRun run = TryGetLiftRun(controller.ControllerGroupId);
            if (run != null && rewrittenGroupIds.Add(run.groupId))
            {
                ApplyRunRate(run);
            }
        }
    }

    internal ULS_GroupLiftRun BeginRun(int groupId, ULS_LiftDirection direction, int baseStructureTicks,
        int floorStructureTicks, List<Building_LiftController> holders, List<Building_LiftController> members,
        List<(Building_LiftController holder, Building structure)> mapStructures = null)
    {
        if (groupId < 1 || members is not { Count: > 0 } || TryGetLiftRun(groupId) != null)
        {
            return null;
        }

        int baseWall = Math.Max(1, baseStructureTicks);
        int floorWall = Math.Max(1, floorStructureTicks);

        ULS_GroupLiftRun run = new ULS_GroupLiftRun
        {
            groupId = groupId,
            direction = direction,
            contentInContainer = direction == ULS_LiftDirection.Raising,
            raised01AtAnchor = direction == ULS_LiftDirection.Lowering ? 1f : 0f,
            anchorTick = Find.TickManager.TicksGame,
            baseStructureTicks = baseWall,
            floorStructureTicks = floorWall,
        };

        if (holders != null)
        {
            run.holders.AddRange(holders);
        }

        run.members.AddRange(members);

        FillRunStructures(run, mapStructures);
        if (run.contentInContainer)
        {
            CacheRaisingLinkMasks(run);
        }

        ApplyRunRate(run);

        liftRunsByGroupId[groupId] = run;
        NotifyLiftRunChanged(run);

        if (direction == ULS_LiftDirection.Raising)
        {
            foreach (Building_LiftController member in members)
            {
                if (member.RestPosition == ULS_RestPosition.Lowered)
                {
                    ULS_PlatformCover.SealWithoutCarry(member);
                }
            }
        }

        SyncCoverSeal(run, run.anchorTick);

        DirtyRunPresentation(run, narrow: true);
        AttachMemberViews(run);
        StartRunSound(run, playStart: true);
        if (run.soundTier == ULS_LiftSoundTier.Full)
        {
            EmitLiftDust(run, ULS_LiftDustKind.Start, direction == ULS_LiftDirection.Lowering ? 0f : 1f);
        }

        NotifyLiftPhysicalChanged(groupId);
        return run;
    }

    private void FillRunStructures(ULS_GroupLiftRun run,
        List<(Building_LiftController holder, Building structure)> mapStructures)
    {
        if (mapStructures != null)
        {
            for (int i = 0; i < mapStructures.Count; i++)
            {
                (Building_LiftController holder, Building structure) = mapStructures[i];
                if (holder == null || structure == null)
                {
                    continue;
                }

                run.structureByHolder[holder] = structure;
                AddStructureRecord(run, structure, structure.Position);
            }
        }

        for (int i = 0; i < run.holders.Count; i++)
        {
            Building_LiftController holder = run.holders[i];
            if (run.structureByHolder.ContainsKey(holder) || holder.LoweredEdifice is not { } structure)
            {
                continue;
            }

            if (!run.contentInContainer)
            {
                run.structureByHolder[holder] = structure;
            }

            AddStructureRecord(run, structure, holder.LoweredAnchor);
        }

        NotifyLiftRunChanged(run);
    }

    private void CacheRaisingLinkMasks(ULS_GroupLiftRun run)
    {
        var placedLinks = new Dictionary<IntVec3, LinkFlags>();
        for (int i = 0; i < run.holders.Count; i++)
        {
            if (run.holders[i].LoweredEdifice is not { } structure ||
                !run.structureRecords.TryGetValue(structure, out ULS_LiftStructureRecord record))
            {
                continue;
            }

            LinkFlags flags = structure.def.graphicData?.linkFlags ?? LinkFlags.None;
            if (flags == LinkFlags.None)
            {
                continue;
            }

            foreach (IntVec3 cell in GenAdj.OccupiedRect(record.expectedPosition, LoweredRotationOf(run, structure),
                         structure.def.Size))
            {
                placedLinks[cell] = placedLinks.GetValueOrDefault(cell) | flags;
            }
        }

        for (int i = 0; i < run.holders.Count; i++)
        {
            Building_LiftController holder = run.holders[i];
            if (holder.LoweredEdifice is { } structure &&
                run.structureRecords.TryGetValue(structure, out ULS_LiftStructureRecord record))
            {
                holder.CacheLoweredLinkMaskForBuilding(structure, map, record.expectedPosition,
                    LoweredRotationOf(run, structure), placedLinks);
            }
        }
    }

    private static Rot4 LoweredRotationOf(ULS_GroupLiftRun run, Building structure)
    {
        if (!run.TryGetStructureDrawPose(structure, out _, out Rot4 rotation))
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_LiftRun_RaiseLinkNoHolder",
                run.groupId, structure));
        }

        return rotation;
    }

    private static void AddStructureRecord(ULS_GroupLiftRun run, Building structure, IntVec3 expectedPosition)
    {
        if (run.structureRecords.ContainsKey(structure))
        {
            return;
        }

        run.structureRecords.Add(structure, new ULS_LiftStructureRecord
        {
            expectedPosition = expectedPosition,
            doorOpen = structure is Building_Door { Open: true },
            doorOpenPct = structure is Building_Door door ? DoorOpenPctOf(door) : 0f,
        });
        run.ForgetContentSets();
    }

    private static float DoorOpenPctOf(Building_Door door)
    {
        int openTicks = door.TicksToOpenNow;
        if (openTicks <= 0)
        {
            return door.Open ? 1f : 0f;
        }

        int sinceOpen = openTicks - door.TicksTillFullyOpened;
        return Math.Clamp(sinceOpen / (float)openTicks, 0f, 1f);
    }

    private bool wasCurrentMap;

    public override void MapComponentUpdate()
    {
        base.MapComponentUpdate();
        bool isCurrentMap = Find.CurrentMap == map;
        if (isCurrentMap && !wasCurrentMap)
        {
            foreach (ULS_GroupLiftRun run in InFlightLiftRuns)
            {
                for (int i = 0; i < run.members.Count; i++)
                {
                    if (run.members[i] is { Spawned: true } member)
                    {
                        member.CatchUpLiftShadow();
                    }
                }
            }
        }

        wasCurrentMap = isCurrentMap;

        DrawIntentIcons();
    }

    internal void AttachMemberViews(ULS_GroupLiftRun run, bool loading = false)
    {
        for (int i = 0; i < run.members.Count; i++)
        {
            run.members[i]?.AttachLiftView(run, loading: loading);
        }
    }

    private void TickRun(ULS_GroupLiftRun run)
    {
        if (run.settled)
        {
            return;
        }

        if (run.members.Count == 0)
        {
            CompleteRun(run);
            return;
        }

        int now = Find.TickManager.TicksGame;
        int remaining = run.RemainingTicks(now);

        if (!run.frozen && remaining > 0)
        {
            bool powerCut = AnyMemberLiftPowerCut(run);
            if (powerCut || IsGroupDisabled(run.groupId))
            {
                FreezeRun(run, now - 1, powerCut);
                return;
            }
        }

        if (run.frozen)
        {
            TickStructureIntegrity(run);
            if (run.settled || !ResumeRun(run))
            {
                return;
            }

            now = Find.TickManager.TicksGame;
            remaining = run.RemainingTicks(now);
        }

        if (run.direction == ULS_LiftDirection.Raising)
        {
            UpdateRaiseHold(run, now);
            remaining = run.RemainingTicks(now);
        }

        SyncCoverSeal(run, now);

        TickStructureIntegrity(run);
        bool pathingCurrent = ThresholdSwitchLiftSide(run, now);
        remaining = run.RemainingTicks(now);

        float openness01 = run.Openness01(now);
        for (int i = 0; i < run.members.Count; i++)
        {
            Building_LiftController member = run.members[i];
            if (member is { Spawned: true })
            {
                member.TickLiftView(openness01, pathingCurrent);
            }
        }

        if (!run.held)
        {
            MaintainRunSound(run);
            if (run.soundTier != ULS_LiftSoundTier.StopOnly && now % ULS_LiftDust.ProcessIntervalTicks == 0 &&
                !run.InCoverSegment(now))
            {
                EmitLiftDust(run, ULS_LiftDustKind.Process, sinkFraction: null);
            }
        }

        if (remaining <= 0)
        {
            CompleteRun(run);
        }
    }

    private void UpdateRaiseHold(ULS_GroupLiftRun run, int now)
    {
        if (!run.contentInContainer)
        {
            return;
        }

        float lastStepRaised01 = 1f - 1f / Math.Max(1, run.ticksTotal);
        float holdRaised01 = Math.Min(run.ThresholdRaised01, lastStepRaised01);

        if (run.held)
        {
            if (RaiseFootprintOccupied(run))
            {
                return;
            }

            run.anchorTick = now;
            SetRunHeld(run, false);
            RecomputeEndTick(run);
            return;
        }

        if (run.Raised01(now) <= holdRaised01 || !RaiseFootprintOccupied(run))
        {
            return;
        }

        run.raised01AtAnchor = Math.Clamp(run.Raised01(now - 1), holdRaised01, lastStepRaised01);
        run.anchorTick = now;
        SetRunHeld(run, true);
        RecomputeEndTick(run);
    }

    private void TickStructureIntegrity(ULS_GroupLiftRun run)
    {
        if (run.contentInContainer || run.structureByHolder.Count == 0)
        {
            return;
        }

        using var _1 = new PooledList<Building>(out var lost);
        using var _2 = new PooledHashSet<Building>(out var seen);
        foreach (KeyValuePair<Building_LiftController, Building> pair in run.structureByHolder)
        {
            if (!IsStructureStillInPlace(run, pair.Value) && seen.Add(pair.Value))
            {
                lost.Add(pair.Value);
            }
        }

        for (int i = 0; i < lost.Count; i++)
        {
            Building structure = lost[i];
            using var _3 = new PooledList<Building_LiftController>(out var holders);
            foreach (KeyValuePair<Building_LiftController, Building> pair in run.structureByHolder)
            {
                if (ReferenceEquals(pair.Value, structure))
                {
                    holders.Add(pair.Key);
                }
            }

            for (int j = 0; j < holders.Count; j++)
            {
                DetachHolderFromRun(holders[j]);
            }

            if (structure != null && !run.structureByHolder.ContainsValue(structure))
            {
                run.structureRecords.Remove(structure);
                run.ForgetContentSets();
            }
        }
    }

    private bool IsStructureStillInPlace(ULS_GroupLiftRun run, Building structure)
    {
        if (structure == null || structure.Destroyed || !structure.Spawned || structure.Map != map)
        {
            return false;
        }

        return !run.structureRecords.TryGetValue(structure, out ULS_LiftStructureRecord record) ||
               !record.expectedPosition.IsValid || structure.Position == record.expectedPosition;
    }

    private bool ThresholdSwitchLiftSide(ULS_GroupLiftRun run, int now)
    {
        bool wantsContainer = run.WantsContainer(now);
        if (wantsContainer == run.contentInContainer)
        {
            return false;
        }

        using ULS_AutoGroupPathing.DeferredDirtyScope deferred = ULS_AutoGroupPathing.DeferDirty(map);
        using ULS_ControllerContainerMapComponent.ContentBatchScope contentBatch =
            ULS_ControllerContainerMapComponent.For(map)?.BeginContentBatch() ?? default;
        if (wantsContainer)
        {
            if (!TryLowerInRunContent(run, out string failPoint))
            {
                contentBatch.Dispose();
                deferred.Dispose();
                ULS_LogText.Report("ULS_Log_Error_Gameplay_LiftRun_LowerInContentFailed", run.groupId, failPoint);
                int groupId = run.groupId;
                CancelRun(run);
                RevokeLowerAuthorization(groupId);
                return false;
            }
        }
        else if (!TryPlaceRunContent(run, now))
        {
            return false;
        }

        contentBatch.Dispose();
        if (!wantsContainer && run.held)
        {
            run.anchorTick = now;
            SetRunHeld(run, false);
            RecomputeEndTick(run);
        }

        run.contentInContainer = wantsContainer;
        NotifyLiftRunChanged(run);

        DirtyRunPresentation(run, handOver: true);

        for (int i = 0; i < run.members.Count; i++)
        {
            if (run.members[i] is { Spawned: true } member)
            {
                member.RefreshPassageFacts();
            }
        }

        ULS_AutoGroupPathing.NotifyPassageChanged(map, run.groupId);
        deferred.Dispose();

        InvalidateGroupSink(run);
        NotifyLiftPhysicalChanged(run.groupId);
        ReselectRunSoundAnchor(run);
        return true;
    }

    private bool TryLowerInRunContent(ULS_GroupLiftRun run, out string failPoint)
    {
        failPoint = null;
        using var _1 = new PooledList<Building>(out var structures);
        using var _2 = new PooledHashSet<Building>(out var seen);
        foreach (KeyValuePair<Building_LiftController, Building> pair in run.structureByHolder)
        {
            Building structure = pair.Value;
            if (structure == null || structure.def == null || structure.Destroyed || !structure.Spawned)
            {
                continue;
            }

            if (seen.Add(structure))
            {
                structures.Add(structure);
            }
        }

        for (int i = 0; i < structures.Count; i++)
        {
            Building structure = structures[i];
            Building_LiftController atAnchor = !ULS_LoweredContents.IsMultiCell(structure.def)
                ? HolderForStructure(run, structure)
                : ULS_Utility.TryGetControllerAt(map, structure.Position, out Building_LiftController anchorHolder)
                    ? anchorHolder
                    : null;
            if (atAnchor != null && !atAnchor.TryGetLoweredLinkMask(structure.Position, out _))
            {
                atAnchor.CacheLoweredLinkMaskForBuilding(structure, map);
            }
        }

        using var _3 = new PooledHashSet<Building>(out var runEdifices);
        for (int i = 0; i < structures.Count; i++)
        {
            Building structure = structures[i];
            if (ULS_LoweredContents.IsMultiCell(structure.def))
            {
                Building_LiftController anchorHolder = HolderForStructure(run, structure);
                if (anchorHolder == null || anchorHolder.Position != structure.Position)
                {
                    failPoint = ULS_LogText.Format("ULS_Log_Frag_LiftRun_MultiCellNoAnchorHolder", structure.LabelCap,
                        structure.Position);
                    return false;
                }
            }

            runEdifices.Add(structure);
        }

        using var _4 = new PooledList<Thing>(out var contents);
        ULS_LoweredContents.CollectRunContents(map, run.members, runEdifices, contents);
        run.coverThings.Clear();

        using var _6 = new PooledList<ULS_ContentDrawPose>(out var poses);
        for (int i = 0; i < contents.Count; i++)
        {
            poses.Add(ULS_LoweredContents.IsContentKind(contents[i])
                ? ULS_PlatformContentDraw.CapturePose(contents[i])
                : default);
        }

        using var _5 = new PooledList<(Building_LiftController holder, ULS_LoweredRecord record)>(out var lowered);
        using var _7 = new PooledList<ULS_LoweredRecord>(out var nested);
        using var _8 = new PooledList<Pawn>(out var pendingCommits);
        Thing_ULS_ControllerContainer batch = Thing_ULS_ControllerContainer.Create();
        using Thing_ULS_ControllerContainer.HoldOpenScope _9 = batch.HoldOpen();
        using ThresholdMeshDirtyScope _10 = BeginThresholdMeshDirtyScope(run);
        for (int i = 0; i < contents.Count; i++)
        {
            Thing content = contents[i];
            if (content.Destroyed || !content.Spawned)
            {
                continue;
            }

            Building_LiftController holder = content is Building edifice && runEdifices.Contains(edifice)
                ? HolderForStructure(run, edifice)
                : ULS_Utility.TryGetControllerAt(map, content.Position, out Building_LiftController atCell) ? atCell : null;
            nested.Clear();
            if (holder == null || !holder.LowerInThing(content, batch, IntVec3.Invalid, out ULS_LoweredRecord loweredRecord, nested, pendingCommits))
            {
                int leftovers = 0;
                for (int j = lowered.Count - 1; j >= 0; j--)
                {
                    if (!lowered[j].holder.RaiseOutRecord(lowered[j].record, map))
                    {
                        leftovers++;
                    }
                }

                failPoint = ULS_LogText.Format("ULS_Log_Frag_LiftRun_ContentLowerInRejected", content.LabelCap,
                                content.Position) +
                            (leftovers > 0
                                ? ULS_LogText.Format("ULS_Log_Frag_LiftRun_LowerInRollbackLeftover", leftovers)
                                : "");
                return false;
            }

            for (int k = 0; k < nested.Count; k++)
            {
                lowered.Add((holder, nested[k]));
            }

            lowered.Add((holder, loweredRecord));
            if (poses[i].captured)
            {
                poses[i].WriteTo(loweredRecord);
            }
        }

        for (int i = 0; i < pendingCommits.Count; i++)
        {
            Building_LiftController.CommitLoweredPawn(pendingCommits[i]);
        }

        ULS_LoweredContents.DestroyLooseFires(map, run.members);
        return true;
    }

    private static Building_LiftController HolderForStructure(ULS_GroupLiftRun run, Building structure)
    {
        foreach (KeyValuePair<Building_LiftController, Building> pair in run.structureByHolder)
        {
            if (ReferenceEquals(pair.Value, structure))
            {
                return pair.Key;
            }
        }

        return null;
    }

    private bool TryPlaceRunContent(ULS_GroupLiftRun run, int now)
    {
        if (RaiseFootprintOccupied(run))
        {
            if (run.direction == ULS_LiftDirection.Raising)
            {
                HoldRunAtThreshold(run, now);
            }

            return false;
        }

        using var _ = new PooledList<(Building_LiftController holder, Building structure)>(out var targets);
        for (int i = 0; i < run.holders.Count; i++)
        {
            Building_LiftController holder = run.holders[i];
            Building structure = StructureFor(holder);
            if (structure != null)
            {
                targets.Add((holder, structure));
            }
        }

        run.coverThings.Clear();
        for (int i = 0; i < run.members.Count; i++)
        {
            if (run.members[i] is not { Spawned: true } coverMember)
            {
                continue;
            }

            foreach (IntVec3 cell in coverMember.OccupiedRect())
            {
                run.coverThings.UnionWith(map.thingGrid.ThingsListAtFast(cell));
            }
        }

        using var _r = new PooledList<(Building_LiftController holder, ULS_LoweredRecord record)>(out var raiseOuts);
        for (int i = 0; i < run.members.Count; i++)
        {
            if (run.members[i] is { Spawned: true } member)
            {
                member.CollectRaiseOutRecords(raiseOuts);
            }
        }

        using var _l = new PooledList<(Building_LiftController holder, ULS_LoweredRecord record)>(out var loose);
        using ThresholdMeshDirtyScope _s = BeginThresholdMeshDirtyScope(run);
        for (int i = 0; i < raiseOuts.Count; i++)
        {
            (Building_LiftController holder, ULS_LoweredRecord record) = raiseOuts[i];
            if (record.thing is not { } content)
            {
                continue;
            }

            if (ULS_LoweredContents.IsStructure(content))
            {
                holder.RaiseOutRecord(record, map);
            }
            else
            {
                loose.Add(raiseOuts[i]);
            }
        }

        loose.Sort((a, b) => ULS_LoweredContents.CompareLowerInOrder(a.record.thing, b.record.thing));
        for (int i = 0; i < loose.Count; i++)
        {
            loose[i].holder.RaiseOutRecord(loose[i].record, map);
        }

        for (int i = 0; i < run.members.Count; i++)
        {
            if (run.members[i] is { Spawned: true } member)
            {
                member.InvalidateGizmoCache();
            }
        }

        for (int i = 0; i < targets.Count; i++)
        {
            (Building_LiftController holder, Building structure) = targets[i];
            run.structureByHolder[holder] = structure;
            MarkStructurePlaced(run, structure);
        }

        NotifyLiftRunChanged(run);
        return true;
    }

    private void HoldRunAtThreshold(ULS_GroupLiftRun run, int now)
    {
        if (run.held)
        {
            return;
        }

        float lastStepRaised01 = 1f - 1f / Math.Max(1, run.ticksTotal);
        float holdRaised01 = Math.Min(run.ThresholdRaised01, lastStepRaised01);
        run.raised01AtAnchor = Math.Clamp(run.Raised01(now - 1), holdRaised01, lastStepRaised01);
        run.anchorTick = now;
        RecomputeEndTick(run);
        SetRunHeld(run, true);
    }

    private static void MarkStructurePlaced(ULS_GroupLiftRun run, Building structure)
    {
        if (structure == null || !structure.Spawned)
        {
            return;
        }

        if (run.structureRecords.TryGetValue(structure, out ULS_LiftStructureRecord record))
        {
            record.expectedPosition = structure.Position;
            return;
        }

        AddStructureRecord(run, structure, structure.Position);
    }

    private void ReselectRunSoundAnchor(ULS_GroupLiftRun run)
    {
        if (run.soundAnchor is { Spawned: true } anchor && run.members.Contains(anchor))
        {
            return;
        }

        StopRunSound(run, playStop: false);
        if (!run.held)
        {
            StartRunSound(run, playStart: false);
        }
    }

    private bool RaiseFootprintOccupied(ULS_GroupLiftRun run)
    {
        for (int i = 0; i < run.members.Count; i++)
        {
            Building_LiftController member = run.members[i];
            if (member is not { Spawned: true })
            {
                continue;
            }

            Building structure = StructureFor(member);
            if (ULS_LandingConflict.AnyFootprintHit(map, member,
                ULS_LandingConflict.PawnsBlock(member, structure)))
            {
                return true;
            }
        }

        return false;
    }

    internal Thing FindFirstRaiseBlocker(Building_LiftController preferredMember)
    {
        if (TryFindMemberRaiseBlocker(preferredMember, out Thing preferredBlocker))
        {
            return preferredBlocker;
        }

        ULS_GroupLiftRun run = preferredMember?.AttachedLiftRun;
        if (run == null)
        {
            return null;
        }

        for (int i = 0; i < run.members.Count; i++)
        {
            Building_LiftController member = run.members[i];
            if (member != preferredMember && TryFindMemberRaiseBlocker(member, out Thing memberBlocker))
            {
                return memberBlocker;
            }
        }

        return null;
    }

    private bool TryFindMemberRaiseBlocker(Building_LiftController member, out Thing blocker)
    {
        blocker = null;
        if (member is not { Spawned: true })
        {
            return false;
        }

        Building structure = StructureFor(member);
        return ULS_LandingConflict.TryGetFirstFootprintHit(map, member,
            ULS_LandingConflict.PawnsBlock(member, structure), out blocker);
    }

    private void SetRunHeld(ULS_GroupLiftRun run, bool held)
    {
        if (run.held == held)
        {
            return;
        }

        run.held = held;
        if (held)
        {
            StopRunSound(run, playStop: true);
        }

        for (int i = 0; i < run.members.Count; i++)
        {
            Building_LiftController member = run.members[i];
            if (member is { Spawned: true })
            {
                member.InvalidateGizmoCache();
                ULS_AutoGroupPathing.DirtyPathingForController(map, member);
            }
        }

        NotifyLiftPhysicalChanged(run.groupId);
    }

    private static void SyncCoverSeal(ULS_GroupLiftRun run, int now)
    {
        float slide01 = run.CoverSlide01(now);
        sbyte side = slide01 <= 0f ? (sbyte)1 : slide01 >= 1f ? (sbyte)2 : (sbyte)0;
        if (side == 0 || side == run.coverSealSide)
        {
            return;
        }

        run.coverSealSide = side;
        for (int i = 0; i < run.members.Count; i++)
        {
            Building_LiftController member = run.members[i];
            if (member is not { Spawned: true })
            {
                continue;
            }

            if (side == 1)
            {
                ULS_PlatformCover.Open(member);
            }
            else
            {
                ULS_PlatformCover.Close(member);
            }
        }
    }

    private static float SettledPlatformDepth(ULS_GroupLiftRun run, ULS_RestPosition restPosition)
    {
        return restPosition == ULS_RestPosition.Lowered ? ULS_LiftPresenter.For(run).SettledPlatformDepth(run) : -1f;
    }

    private static void SettleRest(Building_LiftController member, ULS_RestPosition restPosition, float platformDepth)
    {
        if (member == null)
        {
            return;
        }

        member.restPlatformDepth = platformDepth;
        member.SetRestPosition(restPosition);
        if (!member.Spawned)
        {
            return;
        }

        if (restPosition == ULS_RestPosition.Lowered)
        {
            ULS_PlatformCover.Close(member);
        }
        else
        {
            ULS_PlatformCover.Open(member);
        }
    }

    internal void CompleteRun(ULS_GroupLiftRun run)
    {
        if (run.settled)
        {
            return;
        }

        ULS_RestPosition restPosition = RestForSide(run);
        float platformDepth = SettledPlatformDepth(run, restPosition);
        run.settled = true;
        NotifyControllerSurfaceChanged();
        ULS_LiftPresenter.NotifyShaftFixturesChanged(run);

        EmitLiftDust(run, ULS_LiftDustKind.End, run.direction == ULS_LiftDirection.Lowering ? 1f : 0f);

        FlushDeferredMeshDirty(run);
        List<Building_LiftController> members = new List<Building_LiftController>(run.members);
        List<Building_LiftController> holders = new List<Building_LiftController>(run.holders);
        ULS_LiftDirection direction = run.direction;
        int groupId = run.groupId;

        run.members.Clear();
        run.holders.Clear();
        RemoveRun(run);
        StopRunSound(run, playStop: true);

        foreach (Building_LiftController member in members)
        {
            SettleRest(member, restPosition, platformDepth);
        }

        foreach (Building_LiftController member in members)
        {
            member?.DetachLiftView();
        }

        run.structureByHolder.Clear();
        run.structureRecords.Clear();

        if (direction == ULS_LiftDirection.Lowering)
        {
            foreach (Building_LiftController member in members)
            {
                member?.TryGetComp<Comp_ULS_ControllerDeck>()?.OnLowerCompleted();
            }

            AutoComp?.NotifyDoorGroupOpened(groupId);
        }

        if (restPosition == ULS_RestPosition.Raised)
        {
            foreach (Building_LiftController holder in holders)
            {
                holder?.ClearLoweredLinkMaskCache();
            }
        }

        NotifyLiftPhysicalChanged(groupId);
    }

    internal static ULS_RestPosition RestForSide(ULS_GroupLiftRun run)
    {
        return run.contentInContainer ? ULS_RestPosition.Lowered : ULS_RestPosition.Raised;
    }

    internal void CancelRun(ULS_GroupLiftRun run)
    {
        if (run == null || run.settled)
        {
            return;
        }

        ULS_RestPosition restPosition = RestForSide(run);
        float platformDepth = SettledPlatformDepth(run, restPosition);
        run.settled = true;
        NotifyControllerSurfaceChanged();
        ULS_LiftPresenter.NotifyShaftFixturesChanged(run);

        FlushDeferredMeshDirty(run);
        List<Building_LiftController> members = new List<Building_LiftController>(run.members);
        int groupId = run.groupId;
        run.members.Clear();
        run.holders.Clear();
        RemoveRun(run);
        StopRunSound(run, playStop: true);

        foreach (Building_LiftController member in members)
        {
            SettleRest(member, restPosition, platformDepth);
        }

        foreach (Building_LiftController member in members)
        {
            if (member is { Spawned: true })
            {
                member.TryGetComp<Comp_ULS_ControllerDeck>()?.SyncToLoweredState();
            }
        }

        foreach (Building_LiftController member in members)
        {
            member?.DetachLiftView();
        }

        run.structureByHolder.Clear();
        run.structureRecords.Clear();

        NotifyLiftPhysicalChanged(groupId);
    }

    internal bool ReverseRun(ULS_GroupLiftRun run)
    {
        if (run == null || run.settled || run.frozen && !ResumeRun(run))
        {
            return false;
        }

        int now = Find.TickManager.TicksGame;
        if (run.direction == ULS_LiftDirection.Raising && run.Raised01(now) <= 0f)
        {
            CancelRun(run);
            return true;
        }

        bool toRaising = run.direction == ULS_LiftDirection.Lowering;

        Reanchor(run, now);
        run.direction = toRaising ? ULS_LiftDirection.Raising : ULS_LiftDirection.Lowering;
        SetRunHeld(run, false);
        RecomputeEndTick(run);

        foreach (Building_LiftController member in run.members)
        {
            if (member is { Spawned: true })
            {
                member.OnLiftRunReversed();
                if (toRaising)
                {
                    member.TryGetComp<Comp_ULS_ControllerDeck>()?.OnRaiseStarted();
                }
            }
        }

        if (SoundTierFor(run.RemainingTicks(now)) == ULS_LiftSoundTier.Full)
        {
            EmitLiftDust(run, ULS_LiftDustKind.Start, sinkFraction: null);
        }

        NotifyLiftPhysicalChanged(run.groupId);
        return true;
    }

    internal void FreezeRun(ULS_GroupLiftRun run, int freezeTick, bool powerCut)
    {
        if (run == null || run.settled || run.frozen)
        {
            return;
        }

        Reanchor(run, freezeTick);
        run.frozen = true;

        Building_LiftController messageTarget = null;
        foreach (Building_LiftController member in run.members)
        {
            if (member is { Spawned: true })
            {
                messageTarget ??= member;
                member.OnLiftRunFrozen();
            }
        }

        StopRunSound(run, playStop: true);

        if (powerCut && messageTarget != null)
        {
            Building_LiftController.MessageReject("ULS_Message_Lift_Paused", messageTarget);
        }

        NotifyLiftPhysicalChanged(run.groupId);
    }

    internal bool ResumeRun(ULS_GroupLiftRun run)
    {
        if (run == null || run.settled || !run.frozen || IsGroupDisabled(run.groupId))
        {
            return false;
        }

        foreach (Building_LiftController member in run.members)
        {
            if (member is { Spawned: true } && !member.LiftPowerAvailable)
            {
                return false;
            }
        }

        run.anchorTick = Find.TickManager.TicksGame;
        run.frozen = false;
        ApplyRunRate(run);

        foreach (Building_LiftController member in run.members)
        {
            if (member is { Spawned: true })
            {
                member.OnLiftRunResumed();
            }
        }

        StartRunSound(run, playStart: true);

        NotifyLiftPhysicalChanged(run.groupId);
        AutoComp?.NotifyGroupLiftUnfrozen(run.groupId);
        return true;
    }

    internal bool DetachMemberFromRun(Building_LiftController member)
    {
        ULS_GroupLiftRun run = member?.AttachedLiftRun;
        if (run == null || run.settled)
        {
            return false;
        }

        ULS_LiftPresenter.NotifyShaftFixturesChanged(run);
        ULS_RestPosition restPosition = RestForSide(run);
        float platformDepth = SettledPlatformDepth(run, restPosition);
        run.members.Remove(member);
        run.holders.Remove(member);
        RemoveStructureHolderEntries(run, member);
        NotifyLiftRunChanged(run);
        if (ReferenceEquals(run.soundAnchor, member))
        {
            StopRunSound(run, playStop: false);
        }

        SettleRest(member, restPosition, platformDepth);
        member.DetachLiftView();

        if (run.members.Count == 0)
        {
            CompleteRun(run);
        }

        return true;
    }

    internal void DetachHolderFromRun(Building_LiftController holder)
    {
        ULS_GroupLiftRun run = holder?.AttachedLiftRun;
        if (run == null || run.settled || !run.holders.Remove(holder))
        {
            return;
        }

        RemoveStructureHolderEntries(run, holder);
        NotifyLiftRunChanged(run);
        RefreshRunMembersPassage(run);

        if (run.members.Count == 0)
        {
            CompleteRun(run);
        }
    }

    private void RefreshRunMembersPassage(ULS_GroupLiftRun run)
    {
        for (int i = 0; i < run.members.Count; i++)
        {
            Building_LiftController member = run.members[i];
            if (member is { Spawned: true } && member.RefreshPassageFacts())
            {
                ULS_AutoGroupPathing.NotifyPassageChangedForController(map, member);
            }
        }
    }

    private void RemoveStructureHolderEntries(ULS_GroupLiftRun run, Building_LiftController holder)
    {
        Building structure = run.structureByHolder.Remove(holder, out Building mapped)
            ? mapped
            : holder.LoweredEdifice;
        if (structure != null && !run.structureByHolder.ContainsValue(structure))
        {
            run.structureRecords.Remove(structure);
        }

        NotifyLiftRunChanged(run);
    }

    internal bool DetachStructureForDestroy(Building_LiftController holder, out Building structure)
    {
        structure = null;
        ULS_GroupLiftRun run = holder?.AttachedLiftRun;
        if (run == null || run.settled || run.contentInContainer ||
            !run.structureByHolder.TryGetValue(holder, out structure) ||
            structure == null || structure.Destroyed)
        {
            return false;
        }

        using var _ = new PooledList<Building_LiftController>(out var holders);
        foreach (KeyValuePair<Building_LiftController, Building> pair in run.structureByHolder)
        {
            if (ReferenceEquals(pair.Value, structure))
            {
                holders.Add(pair.Key);
            }
        }

        for (int i = 0; i < holders.Count; i++)
        {
            run.holders.Remove(holders[i]);
            run.structureByHolder.Remove(holders[i]);
            if (ReferenceEquals(run.soundAnchor, holders[i]))
            {
                StopRunSound(run, playStop: false);
            }
        }

        run.structureRecords.Remove(structure);
        NotifyLiftRunChanged(run);
        RefreshRunMembersPassage(run);
        return true;
    }

    private void RemoveRun(ULS_GroupLiftRun run)
    {
        if (liftRunsByGroupId.TryGetValue(run.groupId, out ULS_GroupLiftRun current) &&
            ReferenceEquals(current, run))
        {
            liftRunsByGroupId.Remove(run.groupId);
            NotifyLiftRunChanged(run);
        }

        if (run.frozen)
        {
            AutoComp?.NotifyGroupLiftUnfrozen(run.groupId);
        }
    }

    private static bool AnyMemberLiftPowerCut(ULS_GroupLiftRun run)
    {
        foreach (Building_LiftController member in run.members)
        {
            if (member is { Spawned: true } && !member.LiftPowerAvailable)
            {
                return true;
            }
        }

        return false;
    }

    private void TickLiftRuns()
    {
        if (!liftRunsLoadBound)
        {
            liftRunsLoadBound = true;
            BindLoadedLiftRuns();
        }

        SettleLanding();
        if (pendingRunsByGroupId.Count > 0)
        {
            BindPendingRuns();
        }

        if (liftRunsByGroupId.Count == 0)
        {
            return;
        }

        using var _ = new PooledList<ULS_GroupLiftRun>(out var toTick);
        foreach (ULS_GroupLiftRun run in liftRunsByGroupId.Values)
        {
            if (!run.settled)
            {
                toTick.Add(run);
            }
        }

        foreach (ULS_GroupLiftRun run in toTick)
        {
            TickRun(run);
        }
    }

    internal void ExposeDataLiftRuns()
    {
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            liftRunSaveRecords = SnapshotRuns();
        }

        List<ULS_LiftRunSaveRecord> records = liftRunSaveRecords;
        Scribe_Collections.Look(ref records, "groupLiftRuns", LookMode.Deep);
        liftRunSaveRecords = records;
    }

    private List<ULS_LiftRunSaveRecord> SnapshotRuns()
    {
        if (liftRunsByGroupId.Count == 0)
        {
            return null;
        }

        List<ULS_LiftRunSaveRecord> list = new List<ULS_LiftRunSaveRecord>(liftRunsByGroupId.Count);
        int now = Find.TickManager.TicksGame;
        foreach (ULS_GroupLiftRun run in liftRunsByGroupId.Values)
        {
            if (run.settled)
            {
                continue;
            }

            List<IntVec3> memberCells = new List<IntVec3>();
            foreach (Building_LiftController member in run.members)
            {
                if (member is { Spawned: true })
                {
                    memberCells.Add(member.Position);
                }
            }

            List<ULS_LiftHolderEntry> holderEntries = new List<ULS_LiftHolderEntry>(run.holders.Count);
            foreach (Building_LiftController holder in run.holders)
            {
                Building structure = !run.contentInContainer &&
                                     run.structureByHolder.TryGetValue(holder, out Building mapped)
                    ? mapped
                    : holder.LoweredEdifice;
                if (structure == null)
                {
                    continue;
                }

                run.structureRecords.TryGetValue(structure, out ULS_LiftStructureRecord record);
                holderEntries.Add(new ULS_LiftHolderEntry { holder = holder, structure = structure, record = record });
            }

            list.Add(new ULS_LiftRunSaveRecord
            {
                groupId = run.groupId,
                progress = run.CaptureProgress(now),
                anchorTick = now,
                ticksTotal = run.ticksTotal,
                memberCells = memberCells,
                holderEntries = holderEntries,
            });
        }

        return list.Count > 0 ? list : null;
    }

    internal void RestoreLoadedLiftRuns()
    {
        if (liftRunSaveRecords != null)
        {
            foreach (ULS_LiftRunSaveRecord record in liftRunSaveRecords)
            {
                RestoreRunFromRecord(record);
            }

            liftRunSaveRecords = null;
        }

        MigrateLegacyLiftMirrors();
    }

    private void BindLoadedLiftRuns()
    {
        EnsureLoweredSupportAfterLoad();
    }

    internal void RestoreRunFromRecordForTest(ULS_LiftRunSaveRecord record)
    {
        RestoreRunFromRecord(record);
    }

    private void RestoreRunFromRecord(ULS_LiftRunSaveRecord record)
    {
        if (record.groupId < 1 ||
            record.memberCells is not { Count: > 0 } || TryGetLiftRun(record.groupId) != null)
        {
            return;
        }

        using var _ = new PooledHashSet<Building_LiftController>(out var members);

        foreach (IntVec3 memberCell in record.memberCells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, memberCell, out Building_LiftController member))
            {
                ULS_LogText.Report("ULS_Log_Warning_Gameplay_LiftRun_LoadedMemberCellNoController", memberCell, record.groupId);
                continue;
            }

            members.Add(member);
            member.CollectLiftMembers(members);
        }

        if (members.Count == 0)
        {
            return;
        }

        ULS_GroupLiftRun run = new ULS_GroupLiftRun
        {
            groupId = record.groupId,
            anchorTick = record.anchorTick,
            ticksTotal = Math.Max(1, record.ticksTotal),
        };
        ApplyRunProgress(run, record.progress);

        float wall = run.ticksTotal * (1f - run.pillarFraction01 - run.coverFraction01);
        run.speedFactor = wall > 0f ? run.baseStructureTicks / wall : 1f;
        RecomputeEndTick(run);

        if (run.contentInContainer && record.holderEntries != null)
        {
            foreach (ULS_LiftHolderEntry entry in record.holderEntries)
            {
                Building_LiftController holder = entry?.holder;
                if (holder == null || holder.Destroyed || !holder.Spawned || holder.Map != map ||
                    holder.LoweredEdifice == null)
                {
                    ULS_LogText.Report("ULS_Log_Warning_Internal_LiftRun_LoadedHolderResolveFailed", record.groupId,
                        (object)(holder?.ToStringSafe()) ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_None"));
                    continue;
                }

                if (run.holders.Contains(holder))
                {
                    continue;
                }

                run.holders.Add(holder);
                members.Add(holder);
            }
        }

        run.members.AddRange(members);
        RestoreRunStructures(run, record.holderEntries, reanchorMultiCell: false, warnDropped: true);
        liftRunsByGroupId[record.groupId] = run;
        NotifyLiftRunChanged(run);
        AttachMemberViews(run, loading: true);
    }

    private static void ApplyRunProgress(ULS_GroupLiftRun run, ULS_LiftRunProgress progress)
    {
        float pillar = progress.pillarFraction01;
        float cover = progress.coverFraction01;
        float coverLiftShare = progress.coverLiftShare01;
        ULS_GroupLiftRun.ClampSegments(ref pillar, ref cover, ref coverLiftShare, run.groupId);
        run.direction = progress.direction;
        run.contentInContainer = progress.contentInContainer;
        run.raised01AtAnchor = Math.Clamp(progress.raised01, 0f, 1f);
        run.baseStructureTicks = Math.Max(1, progress.baseStructureTicks);
        run.floorStructureTicks = Math.Max(1, progress.floorStructureTicks);
        run.pillarFraction01 = pillar;
        run.coverFraction01 = cover;
        run.coverLiftShare01 = coverLiftShare;
        run.frozen = progress.frozen;
        run.held = progress.held && progress.direction == ULS_LiftDirection.Raising;
        run.sinkCurve = progress.sinkCurve;
    }

    internal void ClaimTransferRun(int groupId, ULS_TransferCrateRunRow row, Building_LiftController holder, IntVec3 cell)
    {
        if (groupId < 1 || row == null)
        {
            return;
        }

        if (!pendingRunsByGroupId.TryGetValue(groupId, out ULS_PendingLiftRun pending))
        {
            pending = new ULS_PendingLiftRun { progress = row.progress };
            pendingRunsByGroupId[groupId] = pending;
        }

        if (cell.IsValid && !pending.memberCells.Contains(cell))
        {
            pending.memberCells.Add(cell);
        }

        if (holder == null || row.structure is not { } structure)
        {
            return;
        }

        if (!pending.progress.contentInContainer &&
            structure is { Destroyed: false, Spawned: true } && row.structureRecord != null)
        {
            row.structureRecord.expectedPosition = structure.Position;
        }

        pending.holderEntries.Add(new ULS_LiftHolderEntry
        {
            holder = holder,
            structure = structure,
            record = row.structureRecord,
        });
    }

    internal void CompleteLanding()
    {
        SettleLanding();
        if (pendingRunsByGroupId.Count > 0)
        {
            BindPendingRuns();
        }
    }

    private void BindPendingRuns()
    {
        using var _ = new PooledList<int>(out var groupIds);
        foreach (int groupId in pendingRunsByGroupId.Keys)
        {
            groupIds.Add(groupId);
        }

        foreach (int groupId in groupIds)
        {
            ULS_PendingLiftRun pending = pendingRunsByGroupId[groupId];
            pendingRunsByGroupId.Remove(groupId);

            if (TryGetLiftRun(groupId) != null ||
                !TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
            {
                continue;
            }

            List<Building_LiftController> holders = new List<Building_LiftController>();
            using var _2 = new PooledHashSet<Building_LiftController>(out var memberSet);
            foreach (IntVec3 cell in cells)
            {
                if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController root) ||
                    !root.HasLoweredEdifice)
                {
                    continue;
                }

                if (!pending.progress.contentInContainer)
                {
                    continue;
                }

                holders.Add(root);
                memberSet.Add(root);
                foreach (IntVec3 footprintCell in root.GetLoweredFootprintRect())
                {
                    if (footprintCell.InBounds(map) &&
                        ULS_Utility.TryGetControllerAt(map, footprintCell, out Building_LiftController member))
                    {
                        memberSet.Add(member);
                    }
                }
            }

            foreach (IntVec3 memberCell in pending.memberCells)
            {
                if (memberCell.InBounds(map) &&
                    ULS_Utility.TryGetControllerAt(map, memberCell,
                        out Building_LiftController member))
                {
                    memberSet.Add(member);
                }
            }

            List<Building_LiftController> members = new List<Building_LiftController>(memberSet);
            if (members.Count == 0)
            {
                ULS_LogText.Report("ULS_Log_Warning_Gameplay_LiftRun_LandingRowNoHolder", groupId);
                continue;
            }

            ULS_GroupLiftRun run = new ULS_GroupLiftRun
            {
                groupId = groupId,
                anchorTick = Find.TickManager.TicksGame,
            };
            ApplyRunProgress(run, pending.progress);
            run.holders.AddRange(holders);
            run.members.AddRange(members);

            RestoreRunStructures(run, pending.holderEntries, reanchorMultiCell: true, warnDropped: false);

            ApplyRunRate(run);
            liftRunsByGroupId[groupId] = run;
            NotifyLiftRunChanged(run);
            AttachMemberViews(run);
            DirtyRunPresentation(run);
        }
    }

    private void RestoreRunStructures(ULS_GroupLiftRun run, List<ULS_LiftHolderEntry> entries,
        bool reanchorMultiCell, bool warnDropped)
    {
        if (!run.contentInContainer && entries != null)
        {
            using var _ = new PooledHashSet<Building>(out var recordTaken);
            foreach (ULS_LiftHolderEntry entry in entries)
            {
                Building_LiftController holder = entry?.holder;
                Building structure = entry?.structure;
                if (holder == null || holder.Destroyed || !holder.Spawned || holder.Map != map ||
                    structure == null || structure.Destroyed || !structure.Spawned || structure.Map != map)
                {
                    if (warnDropped)
                    {
                        ULS_LogText.Report("ULS_Log_Warning_Gameplay_LiftRun_RestoreHolderResolveFailed", run.groupId,
                            (object)(holder?.ToStringSafe()) ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_None"),
                            (object)(structure?.ToStringSafe()) ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_None"));
                    }

                    continue;
                }

                if (reanchorMultiCell && ULS_LoweredContents.IsMultiCell(structure.def) &&
                    ULS_Utility.TryGetControllerAt(map, structure.Position, out Building_LiftController landedAnchor))
                {
                    holder = landedAnchor;
                }

                if (!run.members.Contains(holder))
                {
                    run.members.Add(holder);
                }

                if (!run.holders.Contains(holder))
                {
                    run.holders.Add(holder);
                }

                run.structureByHolder[holder] = structure;
                if (entry.record != null)
                {
                    if (recordTaken.Add(structure))
                    {
                        run.structureRecords[structure] = entry.record;
                    }
                }
                else
                {
                    AddStructureRecord(run, structure, structure.Position);
                }
            }
        }

        if (run.contentInContainer)
        {
            FillRunStructures(run, null);
        }

        if (run.contentInContainer && entries != null)
        {
            using var _ = new PooledHashSet<Building>(out var overlaid);
            foreach (ULS_LiftHolderEntry entry in entries)
            {
                if (entry?.structure is { } structure && entry.record != null &&
                    run.structureRecords.ContainsKey(structure) && overlaid.Add(structure))
                {
                    run.structureRecords[structure] = entry.record;
                }
            }
        }

        NotifyLiftRunChanged(run);
    }
}
