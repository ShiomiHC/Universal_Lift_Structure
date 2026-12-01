namespace Universal_Lift_Structure;

internal readonly struct ULS_LiftFootprintEntry
{
    internal readonly Building_LiftController member;
    internal readonly Building structure;
    internal readonly CellRect footprint;

    internal readonly float sunShadowHeight;

    internal readonly float visibleNorthEdgeZ;

    internal readonly float drop;

    internal readonly ULS_ShaftBounds shaft;

    internal ULS_LiftFootprintEntry(
        Building_LiftController member,
        Building structure,
        CellRect footprint,
        float sunShadowHeight,
        float visibleNorthEdgeZ,
        float drop,
        ULS_ShaftBounds shaft)
    {
        this.member = member;
        this.structure = structure;
        this.footprint = footprint;
        this.sunShadowHeight = sunShadowHeight;
        this.visibleNorthEdgeZ = visibleNorthEdgeZ;
        this.drop = drop;
        this.shaft = shaft;
    }
}

internal readonly struct ULS_LiftShaftEntry
{
    internal readonly ULS_ShaftBounds shaft;

    internal readonly float drop;

    internal readonly ULS_GroupLiftRun run;

    internal ULS_LiftShaftEntry(ULS_ShaftBounds shaft, float drop, ULS_GroupLiftRun run)
    {
        this.shaft = shaft;
        this.drop = drop;
        this.run = run;
    }
}

public partial class ULS_ControllerGroupMapComponent
{
    private int liftRunsVersion;

    private int renderViewFrame = -1;
    private int renderViewTick = int.MinValue;
    private int renderViewVersion = int.MinValue;

    private readonly List<ULS_LiftFootprintEntry> footprintView = new List<ULS_LiftFootprintEntry>();

    private readonly HashSet<Building> footprintStructures = new HashSet<Building>();

    private readonly Dictionary<ULS_GroupLiftRun, List<ULS_LiftFootprintEntry>> footprintViewByRun =
        new Dictionary<ULS_GroupLiftRun, List<ULS_LiftFootprintEntry>>();
    private readonly List<List<ULS_LiftFootprintEntry>> footprintListPool = new List<List<ULS_LiftFootprintEntry>>();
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

    private readonly HashSet<Building> inFlightStructures = new HashSet<Building>();
    private int inFlightStructuresVersion = int.MinValue;

    private void NotifyLiftRunChanged(ULS_GroupLiftRun run)
    {
        run.ForgetContentSets();
        liftRunsVersion++;
        NotifyLiftSunShadowChanged(run);
    }

    private void NotifyLiftRunsChanged()
    {
        liftRunsVersion++;
        NotifyLiftSunShadowChanged();
    }

    internal int LiftSunShadowVersion { get; private set; }

    internal int LiftSunShadowEpoch { get; private set; }

    internal void NotifyLiftSunShadowChanged()
    {
        LiftSunShadowVersion++;
        LiftSunShadowEpoch++;
    }

    internal void NotifyLiftSunShadowChanged(ULS_GroupLiftRun run)
    {
        if (run == null)
        {
            NotifyLiftSunShadowChanged();
            return;
        }

        LiftSunShadowVersion++;
        run.sunShadowVersion++;
        pendingSunShadowFanout.Add(run);
    }

    private readonly Dictionary<IntVec3, int> sunShadowLayerRevisions = new Dictionary<IntVec3, int>();

    internal void NoteSunShadowLayerRegenerated(Section section)
    {
        sunShadowLayerRevisions.TryGetValue(section.botLeft, out int revision);
        sunShadowLayerRevisions[section.botLeft] = revision + 1;
        LiftSunShadowVersion++;
        CellRect sectionRect = new CellRect(section.botLeft.x, section.botLeft.z, Section.Size, Section.Size);
        List<(ULS_GroupLiftRun run, CellRect reach)> reaches = SunShadowReaches();
        for (int i = 0; i < reaches.Count; i++)
        {
            if (reaches[i].reach.Overlaps(sectionRect))
            {
                reaches[i].run.sunShadowVersion++;
            }
        }

        foreach (KeyValuePair<ULS_GroupLiftRun, ULS_LiftSunShadowDraw.NeighborCastCandidates> pair in
                 neighborCastCandidates)
        {
            if (!pair.Key.settled && pair.Value.Reads(section))
            {
                pair.Key.sunShadowVersion++;
            }
        }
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
            candidates = new ULS_LiftSunShadowDraw.NeighborCastCandidates();
            neighborCastCandidates[run] = candidates;
        }

        return candidates;
    }

    private readonly Dictionary<IntVec3, ULS_SectionShadowTriangles> sectionCastTriangles =
        new Dictionary<IntVec3, ULS_SectionShadowTriangles>();

    internal ULS_SectionShadowTriangles SectionCastTrianglesFor(Section section, SectionLayer layer,
        Vector2 cast)
    {
        if (!sectionCastTriangles.TryGetValue(section.botLeft, out ULS_SectionShadowTriangles cached))
        {
            cached = new ULS_SectionShadowTriangles(ULS_SectionShadowTriangles.Kind.SunShadow);
            sectionCastTriangles[section.botLeft] = cached;
        }

        int revision = SunShadowLayerRevision(section);
        if (!cached.Matches(revision, cast))
        {
            cached.Fill(layer, cast, revision);
        }

        return cached;
    }

    internal int SunShadowLayerRevision(Section section)
    {
        sunShadowLayerRevisions.TryGetValue(section.botLeft, out int revision);
        return revision;
    }

    private readonly Dictionary<IntVec3, int> thingsLayerRevisions = new Dictionary<IntVec3, int>();

    internal int ThingsLayerEpoch { get; private set; }

    internal void NoteThingsLayerRegenerated(Section section)
    {
        thingsLayerRevisions.TryGetValue(section.botLeft, out int revision);
        thingsLayerRevisions[section.botLeft] = revision + 1;
        ThingsLayerEpoch++;
    }

    internal int ThingsLayerRevision(Section section)
    {
        thingsLayerRevisions.TryGetValue(section.botLeft, out int revision);
        return revision;
    }

    private readonly HashSet<ULS_GroupLiftRun> pendingSunShadowFanout = new HashSet<ULS_GroupLiftRun>();

    [ULS_ScratchBuffer]
    private static readonly List<(ULS_GroupLiftRun run, CellRect reach)> TmpFanoutTargets =
        new List<(ULS_GroupLiftRun run, CellRect reach)>();

    internal void SettleSunShadowFanout()
    {
        if (pendingSunShadowFanout.Count == 0)
        {
            return;
        }

        List<(ULS_GroupLiftRun run, CellRect reach)> allReaches = SunShadowReaches();
        List<(ULS_GroupLiftRun run, CellRect reach)> reaches = TmpFanoutTargets;
        reaches.Clear();
        foreach ((ULS_GroupLiftRun run, CellRect reach) target in allReaches)
        {
            if (!pendingSunShadowFanout.Contains(target.run))
            {
                reaches.Add(target);
            }
        }

        foreach (ULS_GroupLiftRun run in pendingSunShadowFanout)
        {
            CellRect? area = run.sunShadowFanoutRect;
            if (run.TryGetShadowReachRect(out CellRect current))
            {
                area = area is { } previous ? previous.Encapsulate(current) : current;
            }

            run.sunShadowFanoutRect = run.settled ? null : area;
            if (area is not { } touched)
            {
                continue;
            }

            CellRect expanded = touched.ExpandedBy(1);
            for (int i = 0; i < reaches.Count; i++)
            {
                if (reaches[i].reach.Overlaps(expanded))
                {
                    reaches[i].run.sunShadowVersion++;
                }
            }
        }

        reaches.Clear();
        pendingSunShadowFanout.Clear();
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
        foreach (ULS_GroupLiftRun run in InFlightLiftRuns)
        {
            if (!run.settled && run.TryGetShadowReachRect(out CellRect rect))
            {
                sunShadowReaches.Add((run, rect.ExpandedBy(1)));
            }
        }

        return sunShadowReaches;
    }

    internal void ResetRenderView()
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
        renderViewFrame = -1;
        renderViewTick = int.MinValue;
        renderViewVersion = int.MinValue;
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
        inFlightStructures.Clear();
        foreach (ULS_GroupLiftRun run in InFlightLiftRuns)
        {
            if (run.settled)
            {
                continue;
            }

            foreach (Building structure in run.structureRecords.Keys)
            {
                if (structure != null)
                {
                    inFlightStructures.Add(structure);
                }
            }
        }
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
        if (found == null || found.contentInContainer || found.coverThings.Contains(thing))
        {
            return false;
        }

        if (!looseFire && !ULS_LoweredContents.ShouldCollect(thing, found.MemberCells, found.StructureSet))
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
            !ULS_Utility.TryGetControllerAt(map, thing.Position, out Building_LiftController controller))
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
        if (liftRunsByGroupId.Count == 0 || PassageControllerAt(cell) is not { } controller)
        {
            return null;
        }

        ULS_GroupLiftRun run = TryGetLiftRun(controller.ControllerGroupId);
        return run != null && run.MemberCells.Contains(cell) ? run : null;
    }

    internal IReadOnlyList<ULS_LiftFootprintEntry> GetInFlightFootprintView()
    {
        if (!ULS_LiftPresentation.AnimationActive)
        {
            return Array.Empty<ULS_LiftFootprintEntry>();
        }

        EnsureFootprintView();
        return footprintView;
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

    internal IReadOnlyList<ULS_LiftShaftEntry> GetInFlightShaftView()
    {
        if (!ULS_LiftPresentation.AnimationActive)
        {
            return Array.Empty<ULS_LiftShaftEntry>();
        }

        EnsureFootprintView();
        return shaftView;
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
        int frame = RealTime.frameCount;
        int tick = Find.TickManager.TicksGame;
        if (frame == renderViewFrame &&
            tick == renderViewTick &&
            liftRunsVersion == renderViewVersion)
        {
            return;
        }

        renderViewFrame = frame;
        renderViewTick = tick;
        renderViewVersion = liftRunsVersion;
        footprintView.Clear();
        footprintStructures.Clear();
        ClearFootprintViewByRun();
        shaftView.Clear();
        edgeShadowHoles.Clear();
        sunShadowEntryByCell.Clear();
        viewMemberCellsUsed = 0;
        viewMemberCellsByRun.Clear();

        foreach (ULS_GroupLiftRun run in InFlightLiftRuns)
        {
            if (!run.settled && run.TryGetStructureVisible01(out float runVisible01))
            {
                var shaftEntry = new ULS_LiftShaftEntry(ULS_ShaftBounds.ForMemberCells(map, MemberCellsForView(run)),
                    ULS_LiftClipRenderer.GroupSinkCurve(run).SteppedDrop(runVisible01), run);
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
                if (cell.InBounds(map))
                {
                    sunShadowEntryByCell[cell] = entry;
                }
            }
        }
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
        bool buildingsAdjacent = true)
    {
        Map currentMap = map;
        if (currentMap == null || cells == null)
        {
            return;
        }

        ulong flags = (ulong)MapMeshFlagDefOf.Things |
                      (ulong)MapMeshFlagDefOf.BuildingsDamage |
                      (ulong)MapMeshFlagDefOf.PowerGrid;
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
        if (!cell.InBounds(map))
        {
            return;
        }

        ulong buildings = (ulong)MapMeshFlagDefOf.Buildings;
        if (ownAdjacent == buildingsAdjacent)
        {
            map.mapDrawer.MapMeshDirty(cell, ownFlags | buildings, ownAdjacent, regenAdjacentSections: false);
            return;
        }

        map.mapDrawer.MapMeshDirty(cell, ownFlags, ownAdjacent, regenAdjacentSections: false);
        map.mapDrawer.MapMeshDirty(cell, buildings, buildingsAdjacent, regenAdjacentSections: false);
    }

    internal void DirtyRunPresentation(ULS_GroupLiftRun run, bool handOver = false, bool narrow = false)
    {
        Map currentMap = map;
        if (run == null || currentMap == null)
        {
            return;
        }

        bool ownedGround = run.ownsGround;
        CacheOwnsGround(run, ULS_LiftPresenter.For(run));
        if (handOver)
        {
            if (ownedGround != run.ownsGround)
            {
                DirtyMemberCells(run, GroundFlags, waterTerrain: false);
            }

            return;
        }

        ULS_LiftPresenter.NotifyShaftFixturesChanged(run);
        ulong flags = (ulong)MapMeshFlagDefOf.Things |
                      (ulong)MapMeshFlagDefOf.BuildingsDamage |
                      (ulong)MapMeshFlagDefOf.PowerGrid;
        bool groundAdjacent = ownedGround || run.ownsGround;
        if (groundAdjacent)
        {
            flags |= GroundFlags;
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

            ulong memberFlags = Comp_ULS_ControllerDeck.IsWaterVariant(member)
                ? flags | (ulong)MapMeshFlagDefOf.Terrain
                : flags;
            bool ownAdjacent = !narrow || groundAdjacent || MayToggleShown(member);
            foreach (IntVec3 cell in member.OccupiedRect())
            {
                DirtyPresentationCell(cell, memberFlags, ownAdjacent, shadowStructure);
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
            DirtyStructureAppearance(GenAdj.OccupiedRect(pair.Value.expectedPosition, rotation, structure.def.Size),
                thingsAdjacent: !narrow, buildingsAdjacent: !narrow || CastsNeighborEdgeShadow(structure));
        }
    }

    private void DirtyMemberCells(ULS_GroupLiftRun run, ulong flags, bool waterTerrain)
    {
        Map currentMap = map;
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
        foreach (ULS_GroupLiftRun run in InFlightLiftRuns)
        {
            if (!run.settled)
            {
                DirtyRunPresentation(run);
                InvalidateGroupSink(run);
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
        private readonly ULS_ControllerGroupMapComponent owner;
        private readonly ULS_GroupLiftRun run;

        internal ThresholdMeshDirtyScope(ULS_ControllerGroupMapComponent owner, ULS_GroupLiftRun run)
        {
            this.owner = owner;
            this.run = run;
        }

        public void Dispose() => owner?.EndThresholdMeshDirtyScope(run);
    }

    private ThresholdMeshDirtyScope BeginThresholdMeshDirtyScope(ULS_GroupLiftRun run)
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

    private void FlushDeferredMeshDirty(ULS_GroupLiftRun run)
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

    private int SectionCountX => (map.Size.x + Section.Size - 1) / Section.Size;
    private int SectionCountZ => (map.Size.z + Section.Size - 1) / Section.Size;

    private Section SectionAtCoords(int sx, int sz) =>
        map.mapDrawer.SectionAt(new IntVec3(sx * Section.Size, 0, sz * Section.Size));

    internal static ulong GroundFlags => (ulong)MapMeshFlagDefOf.Terrain | (ulong)MapMeshFlagDefOf.Snow |
                                         (ulong)MapMeshFlagDefOf.Sand;

    private void AddFootprintEntry(ULS_GroupLiftRun run, Building_LiftController member, Building structure,
        CellRect footprint)
    {
        float visibleNorthEdgeZ = float.MaxValue;
        float drop = 0f;
        bool hasVisible = member.TryGetLiftVisible01(out float visible01);

        float sunShadowHeight = structure.def.staticSunShadowHeight *
                                ULS_LiftPresenter.For(run).SunShadow01(run, member, visible01);
        if (hasVisible)
        {
            drop = ULS_LiftClipRenderer.GroupSinkCurve(run).SteppedDrop(visible01);
            visibleNorthEdgeZ = ULS_LiftClipRenderer.VisibleNorthEdgeZ(footprint, drop);
        }

        if (structure.def.castEdgeShadows)
        {
            foreach (IntVec3 cell in footprint)
            {
                edgeShadowHoles.Add(cell);
            }
        }

        var entry = new ULS_LiftFootprintEntry(member, structure, footprint, sunShadowHeight,
            visibleNorthEdgeZ, drop, ULS_ShaftBounds.ForMemberCells(map, MemberCellsForView(run)));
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
}
