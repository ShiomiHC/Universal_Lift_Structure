namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    private readonly record struct NeighborShadowKey(ulong source, ulong regions, short castXQ, short castZQ,
        byte strengthQ, int shiftXQ, int shiftZQ, bool onCover);

    private static readonly ULS_FrameFragmentCache<NeighborShadowKey> neighborShadowCache =
        new ULS_FrameFragmentCache<NeighborShadowKey>();

    private const int NeighborShadowStrengthSteps = 255;

    [ULS_ScratchBuffer]
    private static readonly List<int> neighborCandidates = new List<int>();

    private const float NeighborCandidateMargin = 1e-3f;

    private readonly record struct SoftShadowSourceKey(int mapId, IntVec3 botLeft);

    private static readonly Dictionary<SoftShadowSourceKey, ULS_SectionShadowTriangles> softShadowSources =
        new Dictionary<SoftShadowSourceKey, ULS_SectionShadowTriangles>();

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

    private static int softShadowSourceStamp;

    internal sealed class NeighborSourceMemo
    {
        internal bool valid;
        internal int mapId;
        internal CellRect memberBounds;
        internal short castXQ;
        internal short castZQ;
        internal int epoch;
        internal int stamp;
        internal ulong hash;
        internal int triangleCount;
        internal readonly List<ULS_SectionShadowTriangles> sources = new List<ULS_SectionShadowTriangles>();
    }

    internal static void ClearNeighborShadowCache()
    {
        neighborShadowCache.Clear();
        softShadowSources.Clear();
        softShadowSourceStamp++;
    }

    internal static bool IsNeighborShadowCacheEmpty => neighborShadowCache.IsEmpty && softShadowSources.Count == 0;

    internal static int SoftShadowSourceCount => softShadowSources.Count;

    internal static void DrawNeighborSoftShadow(ULS_GroupDrawContext context, CellRect viewRect)
    {
        Map map = context.map;
        if (context.inPillarSegment || context.memberCells.Count == 0 || !DebugViewSettings.drawShadows ||
            map.Biome.disableShadows)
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

        int shiftXQ = 0;
        int shiftZQ = 0;
        if (strengthQ > 0 && context.run.TryGetStructureVisible01(out float rawVisible01))
        {
            float wellDepth = context.presenter.PlatformWellDepth(context.run, rawVisible01);
            float drop = wellDepth / DepthPerSinkCell;
            shiftXQ = (int)MathF.Round(castQ.x * wellDepth * ShadowSinkQuantization);
            shiftZQ = (int)MathF.Round((castQ.z * wellDepth - drop) * ShadowSinkQuantization);
        }

        Vector3 shift = new Vector3(shiftXQ / ShadowSinkQuantization, 0f, shiftZQ / ShadowSinkQuantization);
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
            DrawNeighborShadowPiece(new NeighborShadowKey(source, HashNeighborRegions(), castXQ, castZQ,
                NeighborShadowStrengthSteps, 0, 0, true), Vector3.zero, ULS_ControllerFrame.CoverCloseTopAltitude);
        }

        if (strengthQ > 0)
        {
            CollectMemberStrips(context.memberCells);

            DrawNeighborShadowPiece(new NeighborShadowKey(source, HashNeighborRegions(), castXQ, castZQ,
                (byte)strengthQ, shiftXQ, shiftZQ, false), shift,
                ULS_ControllerFrame.WellBandAltitude + LiftingShadowLift);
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

    private static void DrawNeighborShadowPiece(in NeighborShadowKey key, Vector3 shift, float altitude)
    {
        if (!neighborShadowCache.TryGet(key, out ULS_ShadowFragment fragment))
        {
            fragment = BuildNeighborShadowFragment(shift, key.strengthQ / (float)NeighborShadowStrengthSteps);
            neighborShadowCache.Add(key, fragment);
        }

        if (fragment != null)
        {
            ULS_LiftShadowBatch.Add(ULS_LiftShadowBatch.Layer.NeighborShadow, fragment,
                Matrix4x4.Translate(new Vector3(0f, altitude, 0f)), MatBases.SunShadowFade, "uls_lift_shadow_neighbor");
        }
    }

    private static ULS_ShadowFragment BuildNeighborShadowFragment(Vector3 shift, float strength01)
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
            sectionSource.Collect(minXf - shift.x - NeighborCandidateMargin, maxXf - shift.x + NeighborCandidateMargin,
                minZf - shift.z - NeighborCandidateMargin, maxZf - shift.z + NeighborCandidateMargin, neighborCandidates);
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
                    Vector3 position = new Vector3(points[i + k].x, 0f, points[i + k].y) + shift;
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
                        byte red = (byte)Math.Clamp(MathF.Round(255f - (255f - vertex.Red) * strength01), 0f, 255f);
                        neighborColors.Add(new Color32(red, 0, 0, 0));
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
        int epoch = context.groupComp.ThingsLayerEpoch;
        if (memo.valid && memo.mapId == map.uniqueID && memo.memberBounds == memberBounds &&
            memo.castXQ == castXQ && memo.castZQ == castZQ && memo.epoch == epoch &&
            memo.stamp == softShadowSourceStamp)
        {
            neighborSources.Clear();
            neighborSources.AddRange(memo.sources);
            triangleCount = memo.triangleCount;
            return memo.hash;
        }

        ulong hash = CollectNeighborSources(map, context.groupComp, memberBounds, cast, out triangleCount);
        memo.valid = true;
        memo.mapId = map.uniqueID;
        memo.memberBounds = memberBounds;
        memo.castXQ = castXQ;
        memo.castZQ = castZQ;
        memo.epoch = epoch;
        memo.stamp = softShadowSourceStamp;
        memo.hash = hash;
        memo.triangleCount = triangleCount;
        memo.sources.Clear();
        memo.sources.AddRange(neighborSources);
        return hash;
    }

    private static ulong CollectNeighborSources(Map map, ULS_ControllerGroupMapComponent groupComp,
        CellRect memberBounds, Vector2 cast, out int triangleCount)
    {
        const int margin = 3;
        int reachX = (int)MathF.Ceiling(ULS_SoftShadowReach.CastMaxX) + margin;
        int reachNorth = (int)MathF.Ceiling(ULS_SoftShadowReach.CastMaxSouth) + margin;
        CellRect casters = CellRect.FromLimits(memberBounds.minX - reachX, memberBounds.minZ - margin,
            memberBounds.maxX + reachX, memberBounds.maxZ + reachNorth).ClipInsideMap(map);

        neighborSources.Clear();
        triangleCount = 0;
        ulong hash = MixShadowLayout(14695981039346656037UL, map.uniqueID);
        for (int sx = casters.minX / Section.Size; sx <= casters.maxX / Section.Size; sx++)
        {
            for (int sz = casters.minZ / Section.Size; sz <= casters.maxZ / Section.Size; sz++)
            {
                Section section = map.mapDrawer.SectionAt(new IntVec3(sx * Section.Size, 0, sz * Section.Size));
                SectionLayer layer = section?.GetLayer(typeof(SectionLayer_ThingsGeneral));
                if (layer == null)
                {
                    continue;
                }

                var key = new SoftShadowSourceKey(map.uniqueID, section.botLeft);
                if (!softShadowSources.TryGetValue(key, out ULS_SectionShadowTriangles sectionSource))
                {
                    sectionSource = new ULS_SectionShadowTriangles(ULS_SectionShadowTriangles.Kind.SoftShadow);
                    softShadowSources.Add(key, sectionSource);
                }

                int revision = groupComp.ThingsLayerRevision(section);
                if (!sectionSource.Matches(revision, cast))
                {
                    sectionSource.Fill(layer, cast, revision);
                    softShadowSourceStamp++;
                }

                neighborSources.Add(sectionSource);
                triangleCount += sectionSource.TriangleCount;
                hash = MixShadowLayout(hash, section.botLeft.x);
                hash = MixShadowLayout(hash, section.botLeft.z);
                hash = MixShadowLayout(hash, revision);
            }
        }

        return hash;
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
