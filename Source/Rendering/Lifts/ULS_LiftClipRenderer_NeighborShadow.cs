namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    private readonly record struct NeighborShadowKey(ulong source, ulong regions, short castXQ, short castZQ);

    private readonly record struct NeighborWellKey(ulong source, ulong regions, short castXQ, short castZQ,
        int slot, int slotGeneration, int maxDepthQ);

    private static readonly ULS_FrameFragmentCache<NeighborShadowKey> neighborShadowCache =
        new ULS_FrameFragmentCache<NeighborShadowKey>();

    private static readonly ULS_FrameFragmentCache<NeighborWellKey> neighborWellCache =
        new ULS_FrameFragmentCache<NeighborWellKey>();

    private const int NeighborShadowStrengthSteps = 255;

    private const float NeighborDepthSteps = 64f;

    [ULS_ScratchBuffer]
    private static readonly List<int> neighborCandidates = new List<int>();

    private const float NeighborCandidateMargin = 1e-3f;

    [ULS_ScratchBuffer]
    private static readonly List<ULS_SectionShadowTriangles> neighborSources = new List<ULS_SectionShadowTriangles>();

    [ULS_ScratchBuffer]
    private static readonly List<IntVec3> neighborCellScratch = new List<IntVec3>();

    [ULS_ScratchBuffer]
    private static readonly List<Rect> neighborRegions = new List<Rect>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> neighborPositions = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> neighborColors = new List<Color32>();

    [ULS_ScratchBuffer]
    private static readonly List<int> neighborTriangles = new List<int>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector2> neighborUvs = new List<Vector2>();

    internal sealed class NeighborSourceMemo : IULS_CellReader
    {
        internal bool valid;
        internal int mapId;
        internal CellRect memberBounds;
        internal short castXQ;
        internal short castZQ;
        internal int stamp;
        internal ulong hash;
        internal int triangleCount;
        internal readonly List<ULS_SectionShadowTriangles> sources = new List<ULS_SectionShadowTriangles>();

        internal readonly List<int> generations = new List<int>();

        public void Invalidate(CellRect changed, ULS_CellChangeKind kind)
        {
            valid = false;
        }
    }

    internal static void ClearNeighborShadowCache()
    {
        neighborShadowCache.Clear();
        neighborWellCache.Clear();
    }

    internal static bool IsNeighborShadowCacheEmpty => neighborShadowCache.IsEmpty && neighborWellCache.IsEmpty;

    internal static void DrawNeighborSoftShadow(ULS_GroupDrawContext context, CellRect viewRect)
    {
        Map map = context.map;
        if (context.inPillarSegment || context.memberCells.Count == 0 || !ULS_VanillaShadowGates.ShadowsVisible(map))
        {
            return;
        }

        int strengthQ = Math.Clamp(
            (int)MathF.Round(context.run.StructureHeight01(Find.TickManager.TicksGame) * NeighborShadowStrengthSteps),
            0, NeighborShadowStrengthSteps);
        if (!context.inCoverSegment && strengthQ == 0)
        {
            return;
        }

        CellRect memberBounds = CellRect.FromLimits(int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        bool first = true;
        foreach (IntVec3 cell in context.memberCells)
        {
            memberBounds = first ? CellRect.SingleCell(cell) : memberBounds.Encapsulate(CellRect.SingleCell(cell));
            first = false;
        }

        if (!viewRect.Overlaps(memberBounds))
        {
            return;
        }

        Vector3 cast = CurrentShadowCastVector();
        short castXQ = QuantizeShadowCast(cast.x);
        short castZQ = QuantizeShadowCast(cast.z);
        Vector3 castQ = new Vector3(castXQ / ShadowCastQuantization, 0f, castZQ / ShadowCastQuantization);

        ulong source = NeighborSources(context, memberBounds, castXQ, castZQ, new Vector2(castQ.x, castQ.z),
            out int triangleCount);
        if (triangleCount == 0)
        {
            neighborSources.Clear();
            return;
        }

        if (context.inCoverSegment)
        {
            ULS_ControllerFrame.CollectCoverCloseRects(context, neighborRegions);
            DrawNeighborCoverPiece(new NeighborShadowKey(source, HashNeighborRegions(), castXQ, castZQ));
        }

        if (strengthQ > 0)
        {
            DrawNeighborWellPiece(context, source, castXQ, castZQ, new Vector2(castQ.x, castQ.z));
        }

        neighborSources.Clear();
    }

    private static void CollectMemberStrips(HashSet<IntVec3> memberCells)
    {
        neighborCellScratch.Clear();
        foreach (IntVec3 cell in memberCells)
        {
            neighborCellScratch.Add(cell);
        }

        neighborCellScratch.Sort(static (a, b) => a.z != b.z ? a.z.CompareTo(b.z) : a.x.CompareTo(b.x));
        neighborRegions.Clear();
        for (int i = 0; i < neighborCellScratch.Count;)
        {
            IntVec3 first = neighborCellScratch[i];
            int last = i;
            while (last + 1 < neighborCellScratch.Count && neighborCellScratch[last + 1].z == first.z &&
                   neighborCellScratch[last + 1].x == neighborCellScratch[last].x + 1)
            {
                last++;
            }

            neighborRegions.Add(new Rect(first.x, first.z, last - i + 1, 1f));
            i = last + 1;
        }

        neighborCellScratch.Clear();
    }

    private static void DrawNeighborCoverPiece(in NeighborShadowKey key)
    {
        if (!neighborShadowCache.TryGet(key, out ULS_ShadowFragment fragment))
        {
            fragment = BuildNeighborShadowFragment();
            neighborShadowCache.Add(key, fragment);
        }

        if (fragment != null)
        {
            ULS_LiftShadowBatch.Add(ULS_LiftShadowBatch.Layer.NeighborShadow, fragment,
                Matrix4x4.Translate(new Vector3(0f, ULS_ControllerFrame.CoverCloseTopAltitude, 0f)),
                MatBases.SunShadowFade, "uls_lift_shadow_neighbor");
        }
    }

    private static void DrawNeighborWellPiece(ULS_GroupDrawContext context, ulong source, short castXQ, short castZQ,
        Vector2 cast)
    {
        ULS_GroupLiftRun run = context.run;
        float wellDepth = run.TryGetStructureVisible01(out float rawVisible01)
            ? context.presenter.PlatformWellDepth(run, rawVisible01)
            : 0f;
        int slot = ULS_LiftSunShadowDraw.PrepareNeighborPiece(context.groupComp, run, wellDepth,
            run.StructureHeight01(Find.TickManager.TicksGame), out int generation);
        if (slot < 0)
        {
            return;
        }

        CollectMemberStrips(context.memberCells);
        int maxDepthQ = (int)MathF.Ceiling(context.presenter.PlatformWellDepth(run, 0f) * NeighborDepthSteps);
        var key = new NeighborWellKey(source, HashNeighborRegions(), castXQ, castZQ, slot, generation, maxDepthQ);
        if (!neighborWellCache.TryGet(key, out ULS_ShadowFragment fragment))
        {
            fragment = BuildNeighborWellFragment(cast, maxDepthQ / NeighborDepthSteps, slot);
            neighborWellCache.Add(key, fragment);
        }

        if (fragment != null)
        {
            ULS_LiftShadowBatch.Add(ULS_LiftShadowBatch.Layer.NeighborShadow, fragment,
                Matrix4x4.Translate(new Vector3(0f, ULS_ControllerFrame.WellBandAltitude + LiftingShadowLift, 0f)),
                ULS_LiftSunShadowDraw.NeighborMaterial, "uls_lift_shadow_neighbor");
        }
    }

    private static ULS_ShadowFragment BuildNeighborWellFragment(Vector2 cast, float maxDepth, int slot)
    {
        neighborPositions.Clear();
        neighborColors.Clear();
        neighborTriangles.Clear();
        neighborUvs.Clear();
        if (neighborRegions.Count == 0)
        {
            return null;
        }

        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
        foreach (Rect region in neighborRegions)
        {
            minX = Math.Min(minX, region.xMin);
            maxX = Math.Max(maxX, region.xMax);
            minZ = Math.Min(minZ, region.yMin);
            maxZ = Math.Max(maxZ, region.yMax);
        }

        float reachX = cast.x * maxDepth;
        float reachZ = (cast.y - 1f / DepthPerSinkCell) * maxDepth;
        float queryMinX = Math.Min(minX, minX - reachX) - NeighborCandidateMargin;
        float queryMaxX = Math.Max(maxX, maxX - reachX) + NeighborCandidateMargin;
        float queryMinZ = Math.Min(minZ, minZ - reachZ) - NeighborCandidateMargin;
        float queryMaxZ = Math.Max(maxZ, maxZ - reachZ) + NeighborCandidateMargin;
        Vector2 uv = new Vector2(slot, 0f);
        foreach (ULS_SectionShadowTriangles sectionSource in neighborSources)
        {
            sectionSource.Collect(queryMinX, queryMaxX, queryMinZ, queryMaxZ, neighborCandidates);
            List<Vector2> points = sectionSource.points;
            List<byte> reds = sectionSource.reds;
            foreach (int triangle in neighborCandidates)
            {
                int start = neighborPositions.Count;
                for (int k = 0; k < 3; k++)
                {
                    Vector2 point = points[triangle * 3 + k];
                    neighborPositions.Add(new Vector3(point.x, 0f, point.y));
                    neighborColors.Add(new Color32(reds[triangle * 3 + k], 0, 0, 0));
                    neighborUvs.Add(uv);
                }

                neighborTriangles.Add(start);
                neighborTriangles.Add(start + 1);
                neighborTriangles.Add(start + 2);
            }
        }

        neighborCandidates.Clear();
        if (neighborPositions.Count == 0)
        {
            return null;
        }

        ULS_ShadowFragment fragment = neighborWellCache.Rent();
        fragment.Fill(neighborPositions, neighborColors, neighborTriangles, neighborUvs, slot);
        neighborPositions.Clear();
        neighborColors.Clear();
        neighborTriangles.Clear();
        neighborUvs.Clear();
        return fragment;
    }

    private static ULS_ShadowFragment BuildNeighborShadowFragment()
    {
        neighborPositions.Clear();
        neighborColors.Clear();
        neighborTriangles.Clear();
        if (neighborRegions.Count == 0)
        {
            return null;
        }

        float minXf = float.PositiveInfinity, maxXf = float.NegativeInfinity;
        float minZf = float.PositiveInfinity, maxZf = float.NegativeInfinity;
        foreach (Rect region in neighborRegions)
        {
            minXf = Math.Min(minXf, region.xMin);
            maxXf = Math.Max(maxXf, region.xMax);
            minZf = Math.Min(minZf, region.yMin);
            maxZf = Math.Max(maxZf, region.yMax);
        }

        List<ShadowVertex> source = sourceScratch;
        foreach (ULS_SectionShadowTriangles sectionSource in neighborSources)
        {
            sectionSource.Collect(minXf - NeighborCandidateMargin, maxXf + NeighborCandidateMargin,
                minZf - NeighborCandidateMargin, maxZf + NeighborCandidateMargin, neighborCandidates);
            List<Vector2> points = sectionSource.points;
            List<byte> reds = sectionSource.reds;
            foreach (int triangle in neighborCandidates)
            {
                int i = triangle * 3;
                source.Clear();
                float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
                float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 position = new Vector3(points[i + k].x, 0f, points[i + k].y);
                    source.Add(new ShadowVertex(position, reds[i + k]));
                    minX = Math.Min(minX, position.x);
                    maxX = Math.Max(maxX, position.x);
                    minZ = Math.Min(minZ, position.z);
                    maxZ = Math.Max(maxZ, position.z);
                }

                foreach (Rect region in neighborRegions)
                {
                    if (maxX <= region.xMin || minX >= region.xMax || maxZ <= region.yMin || minZ >= region.yMax)
                    {
                        continue;
                    }

                    ClipShadowToRect(source, firstScratch, secondScratch, resultScratch, region.xMin, region.xMax,
                        region.yMin, region.yMax);
                    if (resultScratch.Count < 3)
                    {
                        continue;
                    }

                    int start = neighborPositions.Count;
                    foreach (ShadowVertex vertex in resultScratch)
                    {
                        neighborPositions.Add(new Vector3(vertex.Position.x, 0f, vertex.Position.z));
                        neighborColors.Add(new Color32(vertex.Red, 0, 0, 0));
                    }

                    ULS_HalfPlaneClip.AppendFanTriangles(neighborTriangles, start, resultScratch.Count);
                }
            }
        }

        neighborCandidates.Clear();
        if (neighborPositions.Count == 0)
        {
            return null;
        }

        ULS_ShadowFragment fragment = neighborShadowCache.Rent();
        fragment.Fill(neighborPositions, neighborColors, neighborTriangles);
        neighborPositions.Clear();
        neighborColors.Clear();
        neighborTriangles.Clear();
        return fragment;
    }

    private static ulong NeighborSources(ULS_GroupDrawContext context, CellRect memberBounds, short castXQ,
        short castZQ, Vector2 cast, out int triangleCount)
    {
        Map map = context.map;
        NeighborSourceMemo memo = context.run.neighborSourceMemo;
        if (memo.valid && memo.mapId == map.uniqueID && memo.memberBounds == memberBounds &&
            memo.castXQ == castXQ && memo.castZQ == castZQ &&
            memo.stamp == context.groupComp.RenderView.softShadowSourceStamp && SourcesUnchanged(memo))
        {
            neighborSources.Clear();
            neighborSources.AddRange(memo.sources);
            triangleCount = memo.triangleCount;
            return memo.hash;
        }

        ulong hash = CollectNeighborSources(map, context.groupComp, memberBounds, cast, out triangleCount,
            out CellRect casters);
        memo.valid = true;
        memo.mapId = map.uniqueID;
        memo.memberBounds = memberBounds;
        memo.castXQ = castXQ;
        memo.castZQ = castZQ;
        memo.stamp = context.groupComp.RenderView.softShadowSourceStamp;
        memo.hash = hash;
        memo.triangleCount = triangleCount;
        memo.sources.Clear();
        memo.sources.AddRange(neighborSources);
        memo.generations.Clear();
        foreach (ULS_SectionShadowTriangles source in neighborSources)
        {
            memo.generations.Add(source.Generation);
        }

        context.groupComp.RenderView.CellIndex.Register(memo, casters,
            ULS_CellChangeKind.ThingsLayer | ULS_CellChangeKind.HeldLayer);
        return hash;
    }

    private static bool SourcesUnchanged(NeighborSourceMemo memo)
    {
        for (int i = 0; i < memo.sources.Count; i++)
        {
            if (memo.sources[i].Generation != memo.generations[i])
            {
                return false;
            }
        }

        return true;
    }

    private static ulong CollectNeighborSources(Map map, ULS_ControllerGroupMapComponent groupComp,
        CellRect memberBounds, Vector2 cast, out int triangleCount, out CellRect casters)
    {
        const int margin = 3;
        int reachX = (int)MathF.Ceiling(ULS_SoftShadowReach.CastMaxX) + margin;
        int reachNorth = (int)MathF.Ceiling(ULS_SoftShadowReach.CastMaxSouth) + margin;
        casters = CellRect.FromLimits(memberBounds.minX - reachX, memberBounds.minZ - margin,
            memberBounds.maxX + reachX, memberBounds.maxZ + reachNorth).ClipInsideMap(map);

        neighborSources.Clear();
        triangleCount = 0;
        ulong hash = MixShadowLayout(14695981039346656037UL, map.uniqueID);
        for (int sx = casters.minX / Section.Size; sx <= casters.maxX / Section.Size; sx++)
        {
            for (int sz = casters.minZ / Section.Size; sz <= casters.maxZ / Section.Size; sz++)
            {
                Section section = map.mapDrawer.SectionAt(new IntVec3(sx * Section.Size, 0, sz * Section.Size));
                if (section == null)
                {
                    continue;
                }

                AddSoftShadowSource(groupComp, section, section.GetLayer(typeof(SectionLayer_ThingsGeneral)), held: false,
                    groupComp.RenderView.ThingsLayerRevision(section), cast, ref triangleCount, ref hash);
                AddSoftShadowSource(groupComp, section, section.GetLayer(typeof(SectionLayer_ULS_HeldThings)), held: true,
                    groupComp.HeldReprint.HeldThingsLayerRevision(section), cast, ref triangleCount, ref hash);
            }
        }

        return hash;
    }

    private static void AddSoftShadowSource(ULS_ControllerGroupMapComponent groupComp, Section section, SectionLayer layer,
        bool held, int revision, Vector2 cast, ref int triangleCount, ref ulong hash)
    {
        if (layer == null)
        {
            return;
        }

        var key = (section.botLeft, held);
        if (!groupComp.RenderView.softShadowSources.TryGetValue(key, out ULS_SectionShadowTriangles sectionSource))
        {
            sectionSource = new ULS_SectionShadowTriangles(ULS_SectionShadowTriangles.Kind.SoftShadow);
            groupComp.RenderView.softShadowSources.Add(key, sectionSource);
        }

        if (!sectionSource.Matches(revision, cast))
        {
            sectionSource.Fill(layer, cast, revision);
        }

        neighborSources.Add(sectionSource);
        triangleCount += sectionSource.TriangleCount;
        hash = MixShadowLayout(hash, section.botLeft.x);
        hash = MixShadowLayout(hash, section.botLeft.z);
        hash = MixShadowLayout(hash, held ? 1 : 0);
        hash = MixShadowLayout(hash, revision);
    }

    private static ulong HashNeighborRegions()
    {
        ulong hash = 14695981039346656037UL;
        foreach (Rect region in neighborRegions)
        {
            hash = MixShadowLayout(hash, BitConverter.SingleToInt32Bits(region.xMin));
            hash = MixShadowLayout(hash, BitConverter.SingleToInt32Bits(region.yMin));
            hash = MixShadowLayout(hash, BitConverter.SingleToInt32Bits(region.xMax));
            hash = MixShadowLayout(hash, BitConverter.SingleToInt32Bits(region.yMax));
        }

        return MixShadowLayout(hash, neighborRegions.Count);
    }
}
