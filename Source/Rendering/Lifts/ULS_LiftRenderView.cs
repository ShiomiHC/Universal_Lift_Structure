namespace Universal_Lift_Structure;

internal sealed class ULS_LiftFootprintEntry
{
    internal Building_LiftController member;
    internal Building structure;
    internal CellRect footprint;

    internal ULS_ShaftBounds shaft;

    internal ULS_GroupLiftRun run;

    internal float sunShadowHeight;

    internal float drop;
}

internal sealed class ULS_LiftShaftEntry
{
    internal ULS_ShaftBounds shaft;

    internal ULS_GroupLiftRun run;

    internal float drop;

    internal float maxDrop;
}

internal sealed class ULS_LiftRenderView
{
    private readonly ULS_ControllerGroupMapComponent groupComp;

    internal ULS_LiftRenderView(ULS_ControllerGroupMapComponent groupComp)
    {
        this.groupComp = groupComp;
    }

    private int liftRunsVersion;

    private int liftTopologyVersion;

    internal int LiftRunsVersion => liftRunsVersion;

    private int renderViewTick = int.MinValue;
    private int renderViewTopologyVersion = int.MinValue;
    private int renderViewSinkRevision = int.MinValue;

    private readonly List<ULS_LiftFootprintEntry> footprintView = new List<ULS_LiftFootprintEntry>();

    private readonly HashSet<Building> footprintStructures = new HashSet<Building>();

    private readonly Dictionary<ULS_GroupLiftRun, List<ULS_LiftFootprintEntry>> footprintViewByRun =
        new Dictionary<ULS_GroupLiftRun, List<ULS_LiftFootprintEntry>>();
    private readonly List<List<ULS_LiftFootprintEntry>> footprintListPool = new List<List<ULS_LiftFootprintEntry>>();

    private readonly List<ULS_LiftFootprintEntry> footprintEntryPool = new List<ULS_LiftFootprintEntry>();
    private int footprintEntriesUsed;
    private readonly List<ULS_LiftShaftEntry> shaftEntryPool = new List<ULS_LiftShaftEntry>();
    private int shaftEntriesUsed;
    private readonly Dictionary<ULS_GroupLiftRun, ULS_LiftShaftEntry> shaftViewByRun =
        new Dictionary<ULS_GroupLiftRun, ULS_LiftShaftEntry>();

    private void ClearFootprintViewByRun()
    {
        foreach (List<ULS_LiftFootprintEntry> list in footprintViewByRun.Values)
        {
            list.Clear();
            footprintListPool.Add(list);
        }

        footprintViewByRun.Clear();
        shaftViewByRun.Clear();
    }

    private readonly List<ULS_LiftShaftEntry> shaftView = new List<ULS_LiftShaftEntry>();

    private readonly List<HashSet<IntVec3>> viewMemberCellsPool = new List<HashSet<IntVec3>>();
    private int viewMemberCellsUsed;
    private readonly Dictionary<ULS_GroupLiftRun, HashSet<IntVec3>> viewMemberCellsByRun =
        new Dictionary<ULS_GroupLiftRun, HashSet<IntVec3>>();

    private readonly HashSet<IntVec3> edgeShadowHoles = new HashSet<IntVec3>();
    private readonly Dictionary<IntVec3, ULS_LiftFootprintEntry> sunShadowEntryByCell =
        new Dictionary<IntVec3, ULS_LiftFootprintEntry>();

    private HashSet<Building> inFlightStructures = new HashSet<Building>();
    private HashSet<Building> inFlightStructuresNext = new HashSet<Building>();
    private int inFlightStructuresVersion = int.MinValue;

    private ULS_CellInvalidationIndex cellIndex;

    internal ULS_CellInvalidationIndex CellIndex => cellIndex ??= new ULS_CellInvalidationIndex(groupComp.map);

    internal readonly Dictionary<int, ULS_CoverCloseCache> coverCloseByGroupId = new();

    internal ULS_CoverCloseCache CoverCloseFor(ULS_GroupDrawContext context)
    {
        if (!coverCloseByGroupId.TryGetValue(context.groupId, out ULS_CoverCloseCache cache))
        {
            cache = new ULS_CoverCloseCache();
            coverCloseByGroupId.Add(context.groupId, cache);
        }

        ulong print = CoverCloseMembersPrint(context);
        if (cache.valid && cache.membersPrint == print)
        {
            return cache;
        }

        cache.Rebuild(context);
        cache.valid = true;
        cache.membersPrint = print;
        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
        foreach (Building_LiftController member in context.members)
        {
            IntVec3 cell = member.Position;
            minX = Math.Min(minX, cell.x);
            minZ = Math.Min(minZ, cell.z);
            maxX = Math.Max(maxX, cell.x);
            maxZ = Math.Max(maxZ, cell.z);
        }

        CellIndex.Register(cache, CellRect.FromLimits(minX, minZ, maxX, maxZ).ExpandedBy(1),
            ULS_CoverCloseCache.ReadKinds);
        return cache;
    }

    private ulong CoverCloseMembersPrint(ULS_GroupDrawContext context)
    {
        ulong hash = 14695981039346656037UL;
        hash = (hash ^ (uint)context.groupId) * 1099511628211UL;
        hash = (hash ^ (uint)groupComp.membershipClock) * 1099511628211UL;
        hash = (hash ^ (uint)context.members.Count) * 1099511628211UL;
        foreach (Building_LiftController member in context.members)
        {
            hash = (hash ^ (uint)member.thingIDNumber) * 1099511628211UL;
            hash = (hash ^ (uint)member.Position.x) * 1099511628211UL;
            hash = (hash ^ (uint)member.Position.z) * 1099511628211UL;
        }

        return hash;
    }

    internal void NotifyLiftRunChanged(ULS_GroupLiftRun run)
    {
        run.ForgetContentSets();
        run.viewVersion++;
        liftRunsVersion++;
        liftTopologyVersion++;
        NotifyLiftSunShadowChanged(run);
        RepublishInFlightStructures();
    }

    private void NotifyLiftRunsChanged()
    {
        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.liftRunsByGroupId.Values)
        {
            run.viewVersion++;
        }

        liftRunsVersion++;
        liftTopologyVersion++;
        NotifyLiftSunShadowChanged();
        RepublishInFlightStructures();
    }

    internal void NotifyLiftRunSegmentChanged(ULS_GroupLiftRun run)
    {
        liftTopologyVersion++;
        NotifyLiftSunShadowChanged(run);
    }

    internal int LiftSunShadowEpoch { get; private set; }

    internal void NotifyLiftSunShadowChanged()
    {
        LiftSunShadowEpoch++;
    }

    internal void NotifyLiftSunShadowChanged(ULS_GroupLiftRun run)
    {
        if (run == null)
        {
            NotifyLiftSunShadowChanged();
            return;
        }

        run.sunShadowVersion++;
        pendingSunShadowFanout.Add(run);
    }

    internal void NotifyLiftSunShadowNeighborCandidatesStale(ULS_GroupLiftRun run)
    {
        run.sunShadowVersion++;
    }

    internal List<ULS_GroupLiftRun> SunShadowNeighborsOf(ULS_GroupLiftRun run)
    {
        List<ULS_GroupLiftRun> neighbors = run.sunShadowNeighbors;
        if (run.sunShadowNeighborsVersion == liftRunsVersion)
        {
            return neighbors;
        }

        run.sunShadowNeighborsVersion = liftRunsVersion;
        neighbors.Clear();
        List<(ULS_GroupLiftRun run, CellRect reach)> reaches = SunShadowReaches();
        CellRect? own = null;
        for (int i = 0; i < reaches.Count; i++)
        {
            if (reaches[i].run == run)
            {
                own = reaches[i].reach;
                break;
            }
        }

        if (own is not { } ownReach)
        {
            return neighbors;
        }

        for (int i = 0; i < reaches.Count; i++)
        {
            if (reaches[i].run != run && reaches[i].reach.Overlaps(ownReach))
            {
                neighbors.Add(reaches[i].run);
            }
        }

        return neighbors;
    }

    internal bool TryGetDrawCullRect(ULS_GroupLiftRun run, out CellRect rect, out float sunShadowHeight,
        out bool always)
    {
        if (run.drawCullVersion != run.viewVersion)
        {
            run.drawCullAny = run.TryGetDrawCullExtent(groupComp.map, out run.drawCullRect, out run.drawCullHeight,
                out run.drawCullAlways);
            run.drawCullVersion = run.viewVersion;
        }

        rect = run.drawCullRect;
        sunShadowHeight = run.drawCullHeight;
        always = run.drawCullAlways;
        return run.drawCullAny;
    }

    private readonly Dictionary<(IntVec3 botLeft, bool held), int> sunShadowLayerRevisions =
        new Dictionary<(IntVec3 botLeft, bool held), int>();

    internal void NoteSunShadowLayerRegenerated(Section section, SectionLayer layer, bool held)
    {
        if (!TryDiffSunShadowLayer(section, layer, held, out CellRect changed))
        {
            changed = section.CellRect;
        }

        if (changed.IsEmpty)
        {
            return;
        }

        var key = (section.botLeft, held);
        sunShadowLayerRevisions.TryGetValue(key, out int revision);
        sunShadowLayerRevisions[key] = revision + 1;

        SunShadowReaches();
        CellIndex.Report(changed, ULS_CellChangeKind.SunShadowLayer);
    }

    private readonly Dictionary<(IntVec3 botLeft, bool held), ulong[]> sunShadowCellDigests =
        new Dictionary<(IntVec3 botLeft, bool held), ulong[]>();
    private ulong[] sunShadowDigestScratch = new ulong[Section.Size * Section.Size];

    private bool TryDiffSunShadowLayer(Section section, SectionLayer layer, bool held, out CellRect changed)
    {
        changed = CellRect.Empty;
        var key = (section.botLeft, held);
        ulong[] digest = sunShadowDigestScratch;
        bool local = ULS_SunShadowCellDigest.Compute(section, layer, digest);
        bool hadPrevious = sunShadowCellDigests.TryGetValue(key, out ulong[] previous);
        if (!local)
        {
            sunShadowCellDigests.Remove(key);
            return false;
        }

        sunShadowDigestScratch = previous ?? new ulong[digest.Length];
        sunShadowCellDigests[key] = digest;
        if (!hadPrevious)
        {
            return false;
        }

        changed = ULS_SunShadowCellDigest.Changed(section, previous, digest);
        return true;
    }

    private readonly Dictionary<ULS_GroupLiftRun, ULS_LiftSunShadowDraw.NeighborCastCandidates> neighborCastCandidates =
        new Dictionary<ULS_GroupLiftRun, ULS_LiftSunShadowDraw.NeighborCastCandidates>();
    private int neighborCastCandidatesVersion = int.MinValue;
    [ULS_ScratchBuffer]
    private static readonly List<ULS_GroupLiftRun> TmpSettledCandidateRuns = new List<ULS_GroupLiftRun>();

    internal ULS_LiftSunShadowDraw.NeighborCastCandidates NeighborCastCandidatesFor(ULS_GroupLiftRun run)
    {
        if (neighborCastCandidatesVersion != liftRunsVersion)
        {
            neighborCastCandidatesVersion = liftRunsVersion;
            foreach (ULS_GroupLiftRun cached in neighborCastCandidates.Keys)
            {
                if (cached.settled)
                {
                    TmpSettledCandidateRuns.Add(cached);
                }
            }

            foreach (ULS_GroupLiftRun settled in TmpSettledCandidateRuns)
            {
                CellIndex.Unregister(neighborCastCandidates[settled]);
                neighborCastCandidates.Remove(settled);
            }

            TmpSettledCandidateRuns.Clear();
            if (neighborCastCandidates.Count == 0)
            {
                sectionCastTriangles.Clear();
            }
        }

        if (!neighborCastCandidates.TryGetValue(run, out ULS_LiftSunShadowDraw.NeighborCastCandidates candidates))
        {
            candidates = new ULS_LiftSunShadowDraw.NeighborCastCandidates(groupComp, run);
            neighborCastCandidates[run] = candidates;
        }

        return candidates;
    }

    internal void ForgetNeighborCastCandidates(ULS_GroupLiftRun run)
    {
        if (neighborCastCandidates.Remove(run, out ULS_LiftSunShadowDraw.NeighborCastCandidates candidates))
        {
            CellIndex.Unregister(candidates);
        }
    }

    private readonly Dictionary<(IntVec3 botLeft, bool held), ULS_SectionShadowTriangles> sectionCastTriangles =
        new Dictionary<(IntVec3 botLeft, bool held), ULS_SectionShadowTriangles>();

    internal readonly Dictionary<(IntVec3 botLeft, bool held), ULS_SectionShadowTriangles> softShadowSources =
        new Dictionary<(IntVec3 botLeft, bool held), ULS_SectionShadowTriangles>();

    internal int softShadowSourceStamp;

    internal SectionLayer_ThingsGeneral captureLayer;

    internal ULS_SectionShadowTriangles SectionCastTrianglesFor(Section section, SectionLayer layer,
        Vector2 cast, bool held)
    {
        var key = (section.botLeft, held);
        if (!sectionCastTriangles.TryGetValue(key, out ULS_SectionShadowTriangles cached))
        {
            cached = new ULS_SectionShadowTriangles(ULS_SectionShadowTriangles.Kind.SunShadow);
            sectionCastTriangles[key] = cached;
        }

        int revision = SunShadowLayerRevision(section, held);
        if (!cached.Matches(revision, cast))
        {
            cached.Fill(layer, cast, revision);
        }

        return cached;
    }

    private int SunShadowLayerRevision(Section section, bool held)
    {
        sunShadowLayerRevisions.TryGetValue((section.botLeft, held), out int revision);
        return revision;
    }

    private readonly Dictionary<IntVec3, int> thingsLayerRevisions = new Dictionary<IntVec3, int>();

    internal void NoteThingsLayerRegenerated(Section section)
    {
        thingsLayerRevisions.TryGetValue(section.botLeft, out int revision);
        thingsLayerRevisions[section.botLeft] = revision + 1;
        CellIndex.Report(section.CellRect, ULS_CellChangeKind.ThingsLayer);
    }

    internal int ThingsLayerRevision(Section section)
    {
        thingsLayerRevisions.TryGetValue(section.botLeft, out int revision);
        return revision;
    }

    private readonly HashSet<ULS_GroupLiftRun> pendingSunShadowFanout = new HashSet<ULS_GroupLiftRun>();

    internal void SettleSunShadowFanout()
    {
        if (pendingSunShadowFanout.Count == 0)
        {
            return;
        }

        SunShadowReaches();
        foreach (ULS_GroupLiftRun run in pendingSunShadowFanout)
        {
            CellRect? area = run.sunShadowFanoutRect;
            if (run.TryGetShadowReachRect(out CellRect current))
            {
                area = area is { } previous ? previous.Encapsulate(current) : current;
            }

            run.sunShadowFanoutRect = run.settled ? null : area;
            if (area is { } touched)
            {
                CellIndex.Report(touched.ExpandedBy(1), ULS_CellChangeKind.RunFootprint);
            }
        }

        pendingSunShadowFanout.Clear();
    }

    private sealed class ShadowReachReader : IULS_CellReader
    {
        private readonly ULS_LiftRenderView owner;
        private readonly ULS_GroupLiftRun run;

        internal ShadowReachReader(ULS_LiftRenderView owner, ULS_GroupLiftRun run)
        {
            this.owner = owner;
            this.run = run;
        }

        public void Invalidate(CellRect changed, ULS_CellChangeKind kind)
        {
            if ((kind & ULS_CellChangeKind.SunShadowLayer) != 0 || !owner.pendingSunShadowFanout.Contains(run))
            {
                run.sunShadowVersion++;
            }
        }
    }

    private readonly Dictionary<ULS_GroupLiftRun, ShadowReachReader> shadowReachReaders =
        new Dictionary<ULS_GroupLiftRun, ShadowReachReader>(ReferenceEqualityComparer.Instance);

    private ShadowReachReader ShadowReachReaderFor(ULS_GroupLiftRun run)
    {
        if (!shadowReachReaders.TryGetValue(run, out ShadowReachReader reader))
        {
            reader = new ShadowReachReader(this, run);
            shadowReachReaders.Add(run, reader);
        }

        return reader;
    }

    internal void ForgetShadowReachReader(ULS_GroupLiftRun run)
    {
        if (shadowReachReaders.Remove(run, out ShadowReachReader reader))
        {
            CellIndex.Unregister(reader);
        }
    }

    private readonly List<(ULS_GroupLiftRun run, CellRect reach)> sunShadowReaches =
        new List<(ULS_GroupLiftRun run, CellRect reach)>();
    private int sunShadowReachesVersion = int.MinValue;

    private List<(ULS_GroupLiftRun run, CellRect reach)> SunShadowReaches()
    {
        if (sunShadowReachesVersion == liftRunsVersion)
        {
            return sunShadowReaches;
        }

        sunShadowReachesVersion = liftRunsVersion;
        sunShadowReaches.Clear();
        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
        {
            if (!run.settled && run.TryGetShadowReachRect(out CellRect rect))
            {
                CellRect reach = rect.ExpandedBy(1);
                sunShadowReaches.Add((run, reach));
                CellIndex.Register(ShadowReachReaderFor(run), reach,
                    ULS_CellChangeKind.RunFootprint | ULS_CellChangeKind.SunShadowLayer);
            }
            else
            {
                ForgetShadowReachReader(run);
            }
        }

        return sunShadowReaches;
    }

    private void ResetRenderView()
    {
        footprintView.Clear();
        footprintStructures.Clear();
        ClearFootprintViewByRun();
        shaftView.Clear();
        edgeShadowHoles.Clear();
        sunShadowEntryByCell.Clear();
        viewMemberCellsByRun.Clear();
        viewMemberCellsUsed = 0;
        inFlightStructures.Clear();
        inFlightStructuresVersion = int.MinValue;
        renderViewTick = int.MinValue;
        renderViewTopologyVersion = int.MinValue;
        renderViewSinkRevision = int.MinValue;
        footprintEntriesUsed = 0;
        shaftEntriesUsed = 0;
        softShadowSources.Clear();
        softShadowSourceStamp++;
        captureLayer = null;
    }

    internal bool IsInFlightStructure(Building building)
    {
        if (building == null || !ULS_LiftPresentation.AnimationActive)
        {
            return false;
        }

        if (inFlightStructuresVersion != liftRunsVersion)
        {
            RebuildInFlightStructures();
        }

        return inFlightStructures.Contains(building);
    }

    private void RebuildInFlightStructures()
    {
        inFlightStructuresVersion = liftRunsVersion;
        CollectInFlightStructures(inFlightStructures);
    }

    private void RepublishInFlightStructures()
    {
        CollectInFlightStructures(inFlightStructuresNext);
        if (ULS_LiftPresentation.AnimationActive && Current.ProgramState == ProgramState.Playing)
        {
            foreach (Building structure in inFlightStructures)
            {
                if (!inFlightStructuresNext.Contains(structure))
                {
                    DirtyInFlightMembershipFlip(structure);
                }
            }

            foreach (Building structure in inFlightStructuresNext)
            {
                if (!inFlightStructures.Contains(structure))
                {
                    DirtyInFlightMembershipFlip(structure);
                }
            }
        }

        (inFlightStructures, inFlightStructuresNext) = (inFlightStructuresNext, inFlightStructures);
        inFlightStructuresVersion = liftRunsVersion;
    }

    private void CollectInFlightStructures(HashSet<Building> into)
    {
        into.Clear();
        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
        {
            if (run.settled)
            {
                continue;
            }

            foreach (Building structure in run.structureRecords.Keys)
            {
                if (structure != null)
                {
                    into.Add(structure);
                }
            }
        }
    }

    private void DirtyInFlightMembershipFlip(Building structure)
    {
        if (!structure.Spawned || structure.Map != groupComp.map)
        {
            return;
        }

        CellRect footprint = structure.OccupiedRect();
        bool held = ULS_HeldSet.IsHeld(structure);
        if (held)
        {
            groupComp.HeldReprint.QueueHeldReprint(structure);
            CellIndex.Report(footprint, ULS_CellChangeKind.Things);
        }

        DirtyStructureAppearance(footprint, thingsAdjacent: false,
            buildingsAdjacent: CastsNeighborEdgeShadow(structure), powerGrid: PrintsPowerGrid(structure),
            things: !held);
    }

    internal bool IsPlatformContentInFlight(Thing thing)
    {
        return TryGetPlatformContentRun(thing, out _);
    }

    internal bool TryGetPlatformContentRun(Thing thing, out ULS_GroupLiftRun run)
    {
        run = null;
        if (thing is not { Spawned: true } || !ULS_LiftPresentation.AnimationActive)
        {
            return false;
        }

        bool looseFire = thing is Fire { parent: null };
        if (!looseFire && !ULS_LoweredContents.IsContentKind(thing))
        {
            return false;
        }

        ULS_GroupLiftRun found = MemberRunAt(thing.Position);
        if (found == null)
        {
            return false;
        }

        int now = Find.TickManager.TicksGame;
        if (looseFire ? !ULS_LiftCoverDrop.OnTray(thing, found, now) : !groupComp.CoverDrop.IsTrayBound(thing, found, now))
        {
            return false;
        }

        run = found;
        return true;
    }

    internal bool TryGetPlatformStructureRun(Building building, out ULS_GroupLiftRun run)
    {
        run = null;
        if (building is not { Spawned: true } || !ULS_LiftPresentation.AnimationActive)
        {
            return false;
        }

        ULS_GroupLiftRun found = MemberRunAt(building.Position);
        if (found == null || found.contentInContainer || !found.StructureSet.Contains(building))
        {
            return false;
        }

        run = found;
        return true;
    }

    internal bool TryGetPillarRiderRun(Thing thing, out ULS_GroupLiftRun run)
    {
        run = null;
        if (thing is not { Spawned: true } || thing is Pawn || !ULS_LiftPresentation.AnimationActive ||
            !UnityData.IsInMainThread)
        {
            return false;
        }

        ULS_GroupLiftRun found = MemberRunAt(thing.Position);
        if (found == null ||
            !found.InPillarSegment(Find.TickManager.TicksGame) ||
            !ULS_Utility.TryGetControllerAt(groupComp.map, thing.Position, out Building_LiftController controller))
        {
            return false;
        }

        ULS_LiftPresenter presenter = ULS_LiftPresenter.For(found);
        if (!presenter.PillarRiderCell(found, controller) || presenter.ExcludesPillarRider(thing) ||
            thing.def.drawerType == DrawerType.RealtimeOnly && !presenter.BakesPillarRider(thing) ||
            ULS_DrawSuppression.InFlight(thing))
        {
            return false;
        }

        run = found;
        return true;
    }

    private ULS_GroupLiftRun MemberRunAt(IntVec3 cell)
    {
        if (groupComp.LiftRuns.liftRunsByGroupId.Count == 0 || groupComp.PassageControllerAt(cell) is not { } controller)
        {
            return null;
        }

        ULS_GroupLiftRun run = groupComp.LiftRuns.TryGetLiftRun(controller.ControllerGroupId);
        return run != null && run.MemberCells.Contains(cell) ? run : null;
    }

    internal IReadOnlyList<ULS_LiftFootprintEntry> GetInFlightFootprintViewFor(ULS_GroupLiftRun run)
    {
        if (!ULS_LiftPresentation.AnimationActive)
        {
            return Array.Empty<ULS_LiftFootprintEntry>();
        }

        EnsureFootprintView();
        return run != null && footprintViewByRun.TryGetValue(run, out List<ULS_LiftFootprintEntry> list)
            ? list
            : Array.Empty<ULS_LiftFootprintEntry>();
    }

    internal bool TryGetInFlightShaftFor(ULS_GroupLiftRun run, out ULS_LiftShaftEntry entry)
    {
        entry = default;
        if (!ULS_LiftPresentation.AnimationActive || run == null)
        {
            return false;
        }

        EnsureFootprintView();
        return shaftViewByRun.TryGetValue(run, out entry);
    }

    internal IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> GetSunShadowFootprintIndex()
    {
        if (!ULS_LiftPresentation.AnimationActive)
        {
            return null;
        }

        EnsureFootprintView();
        return sunShadowEntryByCell;
    }

    internal bool IsEdgeShadowHole(IntVec3 cell)
    {
        if (!ULS_LiftPresentation.AnimationActive)
        {
            return false;
        }

        EnsureFootprintView();
        return edgeShadowHoles.Contains(cell);
    }

    private void EnsureFootprintView()
    {
        int tick = Find.TickManager.TicksGame;
        bool topology = renderViewTopologyVersion != liftTopologyVersion;
        if (!topology && tick == renderViewTick && groupComp.LiftDriver.SinkCurveRevision == renderViewSinkRevision)
        {
            return;
        }

        renderViewTick = tick;
        renderViewSinkRevision = groupComp.LiftDriver.SinkCurveRevision;
        if (topology)
        {
            renderViewTopologyVersion = liftTopologyVersion;
            RebuildFootprintTopology();
        }

        if (!RefreshFootprintValues(out ULS_GroupLiftRun staleRun))
        {
            ULS_LogText.ReportOnce("ULS_Log_Warning_Internal_GroupMap_FootprintTopologyStale", staleRun.groupId,
                staleRun.groupId);
            RebuildFootprintTopology();
            if (!RefreshFootprintValues(out ULS_GroupLiftRun rebuiltStaleRun))
            {
                ULS_LogText.ReportOnce("ULS_Log_Error_Visual_GroupMap_FootprintRebuildStale", rebuiltStaleRun.groupId,
                    rebuiltStaleRun.groupId);
            }
        }
    }

    private void RebuildFootprintTopology()
    {
        footprintView.Clear();
        footprintStructures.Clear();
        ClearFootprintViewByRun();
        shaftView.Clear();
        edgeShadowHoles.Clear();
        sunShadowEntryByCell.Clear();
        viewMemberCellsUsed = 0;
        viewMemberCellsByRun.Clear();
        footprintEntriesUsed = 0;
        shaftEntriesUsed = 0;

        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
        {
            if (!run.settled && run.TryGetStructureVisible01(out _))
            {
                ULS_LiftShaftEntry shaftEntry = TakeShaftEntry();
                shaftEntry.shaft = ULS_ShaftBounds.ForMemberCells(groupComp.map, MemberCellsForView(run));
                shaftEntry.run = run;
                shaftView.Add(shaftEntry);
                shaftViewByRun[run] = shaftEntry;
            }

            foreach (Building_LiftController member in run.holders)
            {
                if (member is not { Spawned: true } ||
                    !member.TryGetLiftShadowFootprint(out Building structure, out CellRect footprint))
                {
                    continue;
                }

                if (footprintStructures.Contains(structure))
                {
                    continue;
                }

                Building_LiftController anchor = run.AnchorHolderFor(structure);
                if (anchor != null && anchor.Spawned &&
                    (!anchor.TryGetLiftShadowFootprint(out Building anchorStructure, out CellRect anchorFootprint) ||
                     !ReferenceEquals(anchorStructure, structure)))
                {
                    continue;
                }

                AddFootprintEntry(run, anchor ?? member, structure, footprint);
            }
        }

        for (int i = 0; i < footprintView.Count; i++)
        {
            ULS_LiftFootprintEntry entry = footprintView[i];
            if (!(entry.structure.def.staticSunShadowHeight > 0f))
            {
                continue;
            }

            foreach (IntVec3 cell in entry.footprint)
            {
                if (cell.InBounds(groupComp.map))
                {
                    sunShadowEntryByCell[cell] = entry;
                }
            }
        }
    }

    private bool RefreshFootprintValues(out ULS_GroupLiftRun staleRun)
    {
        staleRun = null;
        for (int i = 0; i < shaftView.Count; i++)
        {
            ULS_LiftShaftEntry shaft = shaftView[i];
            if (!shaft.run.TryGetStructureVisible01(out float visible01))
            {
                staleRun = shaft.run;
                return false;
            }

            ULS_GroupSinkCurve curve = ULS_LiftClipRenderer.GroupSinkCurve(shaft.run);
            shaft.drop = curve.SteppedDrop(visible01);
            shaft.maxDrop = curve.Drop(0f);
        }

        ULS_GroupLiftRun current = null;
        ULS_LiftPresenter presenter = null;
        float runVisible01 = 0f;
        float runDrop = 0f;
        for (int i = 0; i < footprintView.Count; i++)
        {
            ULS_LiftFootprintEntry entry = footprintView[i];
            if (!ReferenceEquals(entry.run, current))
            {
                current = entry.run;
                if (!current.TryGetStructureVisible01(out runVisible01))
                {
                    staleRun = current;
                    return false;
                }

                presenter = ULS_LiftPresenter.For(current);
                runDrop = ULS_LiftClipRenderer.GroupSinkCurve(current).SteppedDrop(runVisible01);
            }

            entry.sunShadowHeight =
                entry.structure.def.staticSunShadowHeight * presenter.SunShadow01(current, entry.member, runVisible01);
            entry.drop = runDrop;
        }

        return true;
    }

    private HashSet<IntVec3> MemberCellsForView(ULS_GroupLiftRun run)
    {
        if (viewMemberCellsByRun.TryGetValue(run, out HashSet<IntVec3> cells))
        {
            return cells;
        }

        if (viewMemberCellsUsed == viewMemberCellsPool.Count)
        {
            viewMemberCellsPool.Add(new HashSet<IntVec3>());
        }

        cells = viewMemberCellsPool[viewMemberCellsUsed++];
        run.CollectMemberCells(cells);
        viewMemberCellsByRun[run] = cells;
        return cells;
    }

    internal void DirtyStructureAppearance(IEnumerable<IntVec3> cells, bool thingsAdjacent = true,
        bool buildingsAdjacent = true, bool powerGrid = true, bool things = true)
    {
        Map currentMap = groupComp.map;
        if (currentMap == null || cells == null)
        {
            return;
        }

        ulong flags = (things ? (ulong)MapMeshFlagDefOf.Things : 0UL) |
                      (ulong)MapMeshFlagDefOf.BuildingsDamage |
                      (powerGrid ? (ulong)MapMeshFlagDefOf.PowerGrid : 0UL);
        foreach (IntVec3 cell in cells)
        {
            DirtyPresentationCell(cell, flags, thingsAdjacent, buildingsAdjacent);
        }
    }

    internal static bool MayToggleShown(Building_LiftController member)
    {
        return UniversalLiftStructureMod.Settings.hideControllerWhenLowered || Comp_ULS_ControllerDeck.IsWaterVariant(member);
    }

    internal static bool CastsNeighborEdgeShadow(Building structure)
    {
        return structure?.def != null && structure.def.castEdgeShadows;
    }

    private void DirtyPresentationCell(IntVec3 cell, ulong ownFlags, bool ownAdjacent, bool buildingsAdjacent)
    {
        if (!cell.InBounds(groupComp.map))
        {
            return;
        }

        ulong buildings = (ulong)MapMeshFlagDefOf.Buildings;
        if (ownAdjacent == buildingsAdjacent)
        {
            groupComp.map.mapDrawer.MapMeshDirty(cell, ownFlags | buildings, ownAdjacent, regenAdjacentSections: false);
            return;
        }

        groupComp.map.mapDrawer.MapMeshDirty(cell, ownFlags, ownAdjacent, regenAdjacentSections: false);
        groupComp.map.mapDrawer.MapMeshDirty(cell, buildings, buildingsAdjacent, regenAdjacentSections: false);
    }

    internal void DirtyRunPresentation(ULS_GroupLiftRun run, bool handOver = false, bool narrow = false)
    {
        Map currentMap = groupComp.map;
        if (run == null || currentMap == null)
        {
            return;
        }

        bool ownedGround = run.ownsGround;
        CacheOwnsGround(run, ULS_LiftPresenter.For(run));
        if (handOver)
        {
            if (!ULS_LiftPresentation.AnimationActive)
            {
                DirtyMemberCells(run, (ulong)MapMeshFlagDefOf.Things | (ulong)ULS_MapMeshFlagDefOf.ULS_ControllerLook,
                    waterTerrain: true);
            }

            return;
        }

        ULS_LiftPresenter.NotifyShaftFixturesChanged(run);
        bool powerGrid = RunPrintsPowerGrid(run);
        ulong flags = (ulong)MapMeshFlagDefOf.Things |
                      (ulong)MapMeshFlagDefOf.BuildingsDamage |
                      (powerGrid ? (ulong)MapMeshFlagDefOf.PowerGrid : 0UL);
        bool groundAdjacent = ownedGround || run.ownsGround;

        bool heldDrive = narrow && ULS_LiftPresentation.AnimationActive;
        if (heldDrive)
        {
            flags &= ~(ulong)MapMeshFlagDefOf.Things;
        }

        bool shadowStructure = !narrow;
        if (narrow)
        {
            foreach (Building structure in run.structureRecords.Keys)
            {
                shadowStructure |= CastsNeighborEdgeShadow(structure);
            }
        }

        for (int i = 0; i < run.members.Count; i++)
        {
            if (run.members[i] is not { Spawned: true } member)
            {
                continue;
            }

            ulong memberFlags = (Comp_ULS_ControllerDeck.IsWaterVariant(member)
                ? flags | (ulong)MapMeshFlagDefOf.Terrain
                : flags) | (ulong)ULS_MapMeshFlagDefOf.ULS_ControllerLook;
            bool ownAdjacent = !narrow || groundAdjacent || MayToggleShown(member);
            foreach (IntVec3 cell in member.OccupiedRect())
            {
                DirtyPresentationCell(cell, memberFlags, ownAdjacent, shadowStructure);
            }

            if (heldDrive)
            {
                CellRect rect = member.OccupiedRect();
                bool thingsAdjacent = MayToggleShown(member);
                groupComp.HeldReprint.QueueHeldNeighborhood(rect);
                CellIndex.Report(thingsAdjacent ? rect.ExpandedBy(1) : rect, ULS_CellChangeKind.Things);
                if (ULS_HeldSet.CellsHaveUnheldPrint(currentMap, rect))
                {
                    groupComp.HeldReprint.DirtyThingsCells(rect, thingsAdjacent);
                }
            }
        }

        foreach (KeyValuePair<Building, ULS_LiftStructureRecord> pair in run.structureRecords)
        {
            Building structure = pair.Key;
            if (structure?.def == null || !pair.Value.expectedPosition.IsValid)
            {
                continue;
            }

            Rot4 rotation = run.TryGetStructureDrawPose(structure, out _, out Rot4 drawRot)
                ? drawRot
                : structure.Rotation;
            CellRect footprint = GenAdj.OccupiedRect(pair.Value.expectedPosition, rotation, structure.def.Size);
            bool driveStructure = heldDrive && (!structure.Spawned || ULS_HeldSet.IsHeld(structure));
            if (driveStructure)
            {
                if (structure.Spawned)
                {
                    groupComp.HeldReprint.QueueHeldReprint(structure);
                }

                CellIndex.Report(footprint, ULS_CellChangeKind.Things);
            }

            DirtyStructureAppearance(footprint, thingsAdjacent: !narrow,
                buildingsAdjacent: !narrow || CastsNeighborEdgeShadow(structure), powerGrid: powerGrid,
                things: !driveStructure);
        }
    }

    private bool RunPrintsPowerGrid(ULS_GroupLiftRun run)
    {
        foreach (Building structure in run.structureRecords.Keys)
        {
            if (PrintsPowerGrid(structure))
            {
                return true;
            }
        }

        for (int i = 0; i < run.members.Count; i++)
        {
            if (run.members[i] is { Spawned: true } member && CellsPrintPowerGrid(member.OccupiedRect()))
            {
                return true;
            }
        }

        return false;
    }

    internal bool CellsPrintPowerGrid(CellRect cells)
    {
        foreach (IntVec3 cell in cells)
        {
            if (!cell.InBounds(groupComp.map))
            {
                continue;
            }

            List<Thing> things = groupComp.map.thingGrid.ThingsListAtFast(cell);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is not Building_LiftController && PrintsPowerGrid(things[i]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    internal static bool PrintsPowerGrid(Thing thing)
    {
        if (thing is not Building building)
        {
            return false;
        }

        if (ULS_PowerGridPrinters.Overrides(building.GetType()))
        {
            return true;
        }

        List<ThingComp> comps = building.AllComps;
        for (int i = 0; i < comps.Count; i++)
        {
            if (ULS_PowerGridPrinters.Overrides(comps[i].GetType()))
            {
                return true;
            }
        }

        return false;
    }

    private void DirtyMemberCells(ULS_GroupLiftRun run, ulong flags, bool waterTerrain)
    {
        Map currentMap = groupComp.map;
        for (int i = 0; i < run.members.Count; i++)
        {
            if (run.members[i] is not { Spawned: true } member)
            {
                continue;
            }

            ulong memberFlags = waterTerrain && Comp_ULS_ControllerDeck.IsWaterVariant(member)
                ? flags | (ulong)MapMeshFlagDefOf.Terrain
                : flags;
            foreach (IntVec3 cell in member.OccupiedRect())
            {
                if (cell.InBounds(currentMap))
                {
                    currentMap.mapDrawer.MapMeshDirty(cell, memberFlags, regenAdjacentCells: true,
                        regenAdjacentSections: false);
                }
            }
        }
    }

    internal void RefreshLiftPresentation()
    {
        NotifyLiftRunsChanged();
        groupComp.HeldReprint.DirtyAllHeldCells();
        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
        {
            if (!run.settled)
            {
                if (!ULS_LiftPresentation.AnimationActive)
                {
                    FlushDeferredMeshDirty(run);
                }

                DirtyRunPresentation(run);
                ULS_LiftRunDriver.InvalidateGroupSink(run);
            }
        }
    }

    internal void RefreshTrayContentPresentation()
    {
        NotifyLiftRunsChanged();
        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
        {
            if (!run.settled)
            {
                DirtyRunPresentation(run);
                ULS_LiftRunDriver.InvalidateGroupSink(run);
            }
        }
    }

    internal static void CacheOwnsGround(ULS_GroupLiftRun run, ULS_LiftPresenter presenter)
    {
        run.ownsGround = presenter.OwnsGround(run);
    }

    private ulong[] thresholdDirtySnapshot = Array.Empty<ulong>();

    internal readonly ref struct ThresholdMeshDirtyScope
    {
        private readonly ULS_LiftRenderView owner;
        private readonly ULS_GroupLiftRun run;

        internal ThresholdMeshDirtyScope(ULS_LiftRenderView owner, ULS_GroupLiftRun run)
        {
            this.owner = owner;
            this.run = run;
        }

        public void Dispose() => owner?.EndThresholdMeshDirtyScope(run);
    }

    internal ThresholdMeshDirtyScope BeginThresholdMeshDirtyScope(ULS_GroupLiftRun run)
    {
        if (!ULS_LiftPresentation.AnimationActive)
        {
            return default;
        }

        int index = 0;
        int count = SectionCountX * SectionCountZ;
        if (thresholdDirtySnapshot.Length < count)
        {
            thresholdDirtySnapshot = new ulong[count];
        }

        for (int sx = 0; sx < SectionCountX; sx++)
        {
            for (int sz = 0; sz < SectionCountZ; sz++)
            {
                thresholdDirtySnapshot[index++] = SectionAtCoords(sx, sz).dirtyFlags;
            }
        }

        return new ThresholdMeshDirtyScope(this, run);
    }

    private void EndThresholdMeshDirtyScope(ULS_GroupLiftRun run)
    {
        int index = 0;
        for (int sx = 0; sx < SectionCountX; sx++)
        {
            for (int sz = 0; sz < SectionCountZ; sz++)
            {
                Section section = SectionAtCoords(sx, sz);
                ulong added = section.dirtyFlags & ~thresholdDirtySnapshot[index];
                if (added != 0)
                {
                    section.dirtyFlags &= ~added;
                    run.deferredSectionDirty.TryGetValue(index, out ulong deferred);
                    run.deferredSectionDirty[index] = deferred | added;
                }

                index++;
            }
        }
    }

    internal void FlushDeferredMeshDirty(ULS_GroupLiftRun run)
    {
        if (run.deferredSectionDirty.Count == 0)
        {
            return;
        }

        int countZ = SectionCountZ;
        foreach (KeyValuePair<int, ulong> pair in run.deferredSectionDirty)
        {
            SectionAtCoords(pair.Key / countZ, pair.Key % countZ).dirtyFlags |= pair.Value;
        }

        run.deferredSectionDirty.Clear();
    }

    internal bool HasDeferredThingsDirty(Section section)
    {
        int index = section.botLeft.x / Section.Size * SectionCountZ + section.botLeft.z / Section.Size;
        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.liftRunsByGroupId.Values)
        {
            if (run.deferredSectionDirty.TryGetValue(index, out ulong deferred) &&
                (deferred & (ulong)MapMeshFlagDefOf.Things) != 0UL)
            {
                return true;
            }
        }

        return false;
    }

    private int SectionCountX => (groupComp.map.Size.x + Section.Size - 1) / Section.Size;
    private int SectionCountZ => (groupComp.map.Size.z + Section.Size - 1) / Section.Size;

    private Section SectionAtCoords(int sx, int sz) =>
        groupComp.map.mapDrawer.SectionAt(new IntVec3(sx * Section.Size, 0, sz * Section.Size));

    internal static ulong GroundFlags => (ulong)MapMeshFlagDefOf.Terrain | (ulong)MapMeshFlagDefOf.Snow |
                                         (ulong)MapMeshFlagDefOf.Sand;

    private void AddFootprintEntry(ULS_GroupLiftRun run, Building_LiftController member, Building structure,
        CellRect footprint)
    {
        if (structure.def.castEdgeShadows)
        {
            foreach (IntVec3 cell in footprint)
            {
                edgeShadowHoles.Add(cell);
            }
        }

        ULS_LiftFootprintEntry entry = TakeFootprintEntry();
        entry.member = member;
        entry.structure = structure;
        entry.footprint = footprint;
        entry.shaft = ULS_ShaftBounds.ForMemberCells(groupComp.map, MemberCellsForView(run));
        entry.run = run;
        footprintStructures.Add(structure);
        footprintView.Add(entry);
        if (member.AttachedLiftRun is { } owner)
        {
            if (!footprintViewByRun.TryGetValue(owner, out List<ULS_LiftFootprintEntry> list))
            {
                if (footprintListPool.Count > 0)
                {
                    list = footprintListPool[footprintListPool.Count - 1];
                    footprintListPool.RemoveAt(footprintListPool.Count - 1);
                }
                else
                {
                    list = new List<ULS_LiftFootprintEntry>();
                }

                footprintViewByRun[owner] = list;
            }

            list.Add(entry);
        }
    }

    private ULS_LiftFootprintEntry TakeFootprintEntry()
    {
        if (footprintEntriesUsed == footprintEntryPool.Count)
        {
            footprintEntryPool.Add(new ULS_LiftFootprintEntry());
        }

        return footprintEntryPool[footprintEntriesUsed++];
    }

    private ULS_LiftShaftEntry TakeShaftEntry()
    {
        if (shaftEntriesUsed == shaftEntryPool.Count)
        {
            shaftEntryPool.Add(new ULS_LiftShaftEntry());
        }

        return shaftEntryPool[shaftEntriesUsed++];
    }

    private readonly ULS_RefreshGate liftMeshCacheCleanupGate = new();

    internal void TickLiftMeshCacheCleanup()
    {
        if (!ULS_LiftClipRenderer.HasSettledScopeCaches ||
            groupComp.LiftRuns.HasAnyLiftRun || ULS_PlatformPawnDraw.HasShownPawns)
        {
            return;
        }

        List<Map> maps = Find.Maps;
        if (maps != null)
        {
            foreach (Map other in maps)
            {
                if (other.GetComponent<ULS_ControllerGroupMapComponent>()?.LiftRuns.HasAnyLiftRun == true)
                {
                    return;
                }
            }
        }

        if (!liftMeshCacheCleanupGate.Due(fast: false))
        {
            return;
        }

        ULS_StaticCaches.Clear(ULS_StaticCacheScope.LiftsSettled);
        if (maps != null)
        {
            foreach (Map other in maps)
            {
                other.GetComponent<ULS_ControllerGroupMapComponent>()?.RenderView.ResetRenderView();
            }
        }
    }
}
