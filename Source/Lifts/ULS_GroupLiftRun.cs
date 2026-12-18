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

    internal ULS_ControllerGroupMapComponent owner;

    internal readonly List<Building_LiftController> holders = new List<Building_LiftController>();

    internal readonly List<Building_LiftController> members = new List<Building_LiftController>();

    internal readonly Dictionary<Building_LiftController, Building> structureByHolder =
        new Dictionary<Building_LiftController, Building>();

    internal readonly Dictionary<Building, ULS_LiftStructureRecord> structureRecords =
        new Dictionary<Building, ULS_LiftStructureRecord>();

    internal readonly Dictionary<Thing, ULS_PlatformContentDraw.CapturedPrint> capturedPrints =
        new Dictionary<Thing, ULS_PlatformContentDraw.CapturedPrint>();

    internal Sustainer ambience;

    internal Building_LiftController soundAnchor;

    internal ULS_LiftSoundTier soundTier;

    internal ULS_GroupSinkCurve sinkCurve = ULS_GroupSinkCurve.Undetermined;

    internal float sinkDepthRate = -1f;
    internal readonly Dictionary<Building, float> structureSinkCache = new Dictionary<Building, float>();

    internal readonly ULS_TrayShots.MeasureCacheSlot shotMeasure = new ULS_TrayShots.MeasureCacheSlot();

    internal bool SinkEvaluated => sinkDepthRate >= 0f;

    internal int sinkEvaluatedTick = -1;

    internal readonly HashSet<Thing> contentSinkMerged = new HashSet<Thing>();

    internal sbyte coverSealSide;

    internal readonly ULS_GroupDrawContext drawContext = new ULS_GroupDrawContext();

    internal readonly ULS_LiftSunShadowState sunShadowState = new ULS_LiftSunShadowState();

    internal readonly ULS_LiftDrawPlan drawPlan = new ULS_LiftDrawPlan();

    internal readonly ULS_LiftCracks cracks = new();

    internal readonly ULS_LiftClipRenderer.NeighborSourceMemo neighborSourceMemo =
        new ULS_LiftClipRenderer.NeighborSourceMemo();

    internal bool ownsGround;

    private readonly Dictionary<Building, Rect?> overhangModelFootprints = new Dictionary<Building, Rect?>();

    internal Rect? OverhangModelFootprint(Building structure)
    {
        if (!overhangModelFootprints.TryGetValue(structure, out Rect? footprint))
        {
            footprint = direction == ULS_LiftDirection.Lowering && structure.Spawned
                ? ULS_LiftOverhang.ModelFootprintOf(structure)
                : null;
            overhangModelFootprints[structure] = footprint;
        }

        return footprint;
    }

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

    internal readonly List<ULS_GroupLiftRun> sunShadowNeighbors = new List<ULS_GroupLiftRun>();
    internal int sunShadowNeighborsVersion = int.MinValue;

    internal int viewVersion;

    internal CellRect drawCullRect;
    internal float drawCullHeight;
    internal bool drawCullAny;
    internal bool drawCullAlways;
    internal int drawCullVersion = int.MinValue;

    internal readonly Dictionary<int, ulong> deferredSectionDirty = new Dictionary<int, ulong>();

    internal ULS_SettleFacts settleFacts;

    internal bool TryGetDrawCullExtent(Map map, out CellRect rect, out float sunShadowHeight, out bool always)
    {
        rect = CellRect.Empty;
        sunShadowHeight = 1f;
        always = false;
        bool any = false;
        for (int i = 0; i < members.Count; i++)
        {
            if (members[i] is { Spawned: true } member)
            {
                rect = any ? rect.Encapsulate(member.OccupiedRect()) : member.OccupiedRect();
                any = true;
            }
        }

        float sinkMax = ULS_LiftClipRenderer.GroupSinkCurve(this).S;
        foreach (Building structure in structureRecords.Keys)
        {
            if (structure?.def == null || !TryGetStructureDrawPose(structure, out IntVec3 cell, out Rot4 rot))
            {
                continue;
            }

            always |= structure.def.drawOffscreen;
            sunShadowHeight = Math.Max(sunShadowHeight, structure.def.staticSunShadowHeight);
            CellRect footprint = GenAdj.OccupiedRect(cell, rot, structure.def.Size);
            int spread = structure is Frame ? 0 : ULS_LiftClipRenderer.ShadowSpreadCells(map, structure, rot, includeCast: false);
            int north = ULS_LiftClipRenderer.NorthExtensionCells(structure, rot, sinkMax);
            CellRect bounds = new CellRect(footprint.minX - spread, footprint.minZ - spread,
                footprint.Width + 2 * spread, footprint.Height + 2 * spread + north);
            rect = any ? rect.Encapsulate(bounds) : bounds;
            any = true;
        }

        return any;
    }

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

    private sealed class CoverExposureCache
    {
        public readonly Dictionary<IntVec3, float> offsets = new Dictionary<IntVec3, float>();
        public float plateTravel;
        public int offsetTick = int.MinValue;
        public float offsetQ;
    }

    private readonly CoverExposureCache coverExposure = new CoverExposureCache();

    private readonly HashSet<IntVec3> exposedCells = new();
    internal bool retryExposed;
    internal bool reconcileLanding;

    private const float ExposeEpsilon = 1e-4f;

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
        coverExposure.offsetTick = int.MinValue;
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
    }

    private readonly HolderIndexStamp holderIndex = new HolderIndexStamp();

    private List<Building_LiftController> HolderCandidates(Building structure)
    {
        if (!holderIndex.built || holderIndex.holders != holders.Count || holderIndex.mapped != structureByHolder.Count)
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
        coverExposure.offsets.Clear();
        coverExposure.plateTravel = ULS_CoverCloseLayout.PlateTravel(memberCells);
        foreach (IntVec3 cell in memberCells)
        {
            coverExposure.offsets[cell] = cell.z - ULS_CoverCloseLayout.ColumnSouth(memberCells, cell) + 1;
        }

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

    internal bool InContainer(Thing thing) =>
        thing?.ParentHolder is Thing_ULS_ControllerContainer container && container.Component?.map == owner.map;

    internal bool OnMap(Thing thing) => thing is { Spawned: true } && thing.Map == owner.map && !InContainer(thing);

    internal bool TryGetStructureDrawPose(Building structure, out IntVec3 cell, out Rot4 rot)
    {
        cell = IntVec3.Invalid;
        rot = Rot4.North;
        if (structure?.def == null)
        {
            return false;
        }

        if (OnMap(structure))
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

    internal Building StructureHeldBy(Building_LiftController holder)
    {
        return structureByHolder.TryGetValue(holder, out Building mapped) && OnMap(mapped) ? mapped : holder.LoweredEdifice;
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

    internal float CoverOffsetQ(int now)
    {
        EnsureContentSets();
        if (coverExposure.offsetTick != now)
        {
            coverExposure.offsetTick = now;
            coverExposure.offsetQ = QuantizedOffset(now);
        }

        return coverExposure.offsetQ;
    }

    private float QuantizedOffset(int tick) => ULS_ControllerFrame.CoverCloseQuantize(
        ULS_CoverCloseLayout.PlateOffsetAt(coverExposure.plateTravel, CoverSlide01(tick)));

    internal bool Closing => direction == ULS_LiftDirection.Lowering && !frozen && !settled;

    internal bool WasExposed(IntVec3 cell) => exposedCells.Contains(cell);

    internal IntVec3 FirstToClose(IntVec3 cell, CellRect footprint)
    {
        foreach (IntVec3 part in footprint)
        {
            if (WasExposed(part) && coverExposure.offsets[part] > coverExposure.offsets[cell])
            {
                cell = part;
            }
        }

        return cell;
    }

    internal bool CoveredBy(IntVec3 cell, int tick)
    {
        if (!Closing)
        {
            return false;
        }

        EnsureContentSets();
        return tick >= endTick || QuantizedOffset(tick) < coverExposure.offsets[cell] - ExposeEpsilon;
    }

    internal bool CellExposed(IntVec3 cell, int now)
    {
        return MemberCells.Contains(cell) && coverExposure.offsets.TryGetValue(cell, out float need) &&
               CoverOffsetQ(now) >= need - ExposeEpsilon;
    }

    internal bool FootprintExposed(Thing thing, int now)
    {
        ULS_LoweredRecord record = (thing.ParentHolder as Thing_ULS_ControllerContainer)?.RecordOf(thing);
        return FootprintExposed(record == null ? thing.OccupiedRect() : ULS_LoweredPlacement.Footprint(record), now);
    }

    internal bool FootprintExposed(CellRect footprint, int now)
    {
        foreach (IntVec3 cell in footprint)
        {
            if (!CellExposed(cell, now))
            {
                return false;
            }
        }

        return true;
    }

    internal void SyncExposure(int now, List<IntVec3> opened, List<IntVec3> closed)
    {
        float offset = CoverOffsetQ(now);
        foreach (KeyValuePair<IntVec3, float> pair in coverExposure.offsets)
        {
            if (offset >= pair.Value - ExposeEpsilon)
            {
                if (exposedCells.Add(pair.Key) || retryExposed && direction == ULS_LiftDirection.Raising)
                {
                    opened?.Add(pair.Key);
                }
            }
            else if (exposedCells.Remove(pair.Key))
            {
                closed?.Add(pair.Key);
            }
        }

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
