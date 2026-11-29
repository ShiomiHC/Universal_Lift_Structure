namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    private readonly record struct NeighborShadowKey(ulong source, ulong regions, short castXQ, short castZQ,
        byte strengthQ, int shiftXQ, int shiftZQ, bool onCover);

    private static readonly ULS_FrameMeshCache<NeighborShadowKey> neighborShadowCache =
        new ULS_FrameMeshCache<NeighborShadowKey>();

    private const int NeighborShadowStrengthSteps = 255;

    private const float NeighborShadowAltitudeTolerance = 1e-3f;

    internal sealed class NeighborSoup
    {
        internal readonly List<Vector3> Positions = new List<Vector3>();
        internal readonly List<byte> Reds = new List<byte>();
        internal short CastXQ;
        internal short CastZQ;
        internal int PrintVersion;
        internal ulong LayerSignature;
        internal ulong Hash;
        internal int LastFrame;

        internal int GridMinX;
        internal int GridMinZ;
        internal int GridWidth;
        internal int GridHeight;
        internal int[] BucketStart = Array.Empty<int>();
        internal int[] BucketTriangles = Array.Empty<int>();
        internal int[] TriangleStamp = Array.Empty<int>();

        internal int CandidateStamp;
    }

    [ULS_ScratchBuffer]
    private static readonly List<int> neighborCandidates = new List<int>();

    private const float NeighborBucketMargin = 1e-3f;

    private readonly record struct NeighborSoupKey(int mapId, CellRect bounds);

    private static readonly Dictionary<NeighborSoupKey, NeighborSoup> neighborSoups =
        new Dictionary<NeighborSoupKey, NeighborSoup>();

    private static int neighborSoupsSweptFrame = int.MinValue;

    [ULS_ScratchBuffer]
    private static readonly List<NeighborSoupKey> staleSoupScratch = new List<NeighborSoupKey>();

    private readonly record struct SectionCountKey(int mapId, int sx, int sz);

    private static readonly Dictionary<SectionCountKey, int> sectionSoftShadowCounts =
        new Dictionary<SectionCountKey, int>();

    private static int sectionSoftShadowCountsFrame = int.MinValue;

    private static int softShadowPrintVersion;

    internal static void NotifySoftShadowPrinted()
    {
        softShadowPrintVersion++;
    }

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

    internal static void ClearNeighborShadowCache()
    {
        neighborShadowCache.Clear();
        neighborSoups.Clear();
        neighborSoupsSweptFrame = int.MinValue;
        sectionSoftShadowCounts.Clear();
        sectionSoftShadowCountsFrame = int.MinValue;
    }

    internal static bool IsNeighborShadowCacheEmpty => neighborShadowCache.IsEmpty && neighborSoups.Count == 0;

    internal static int NeighborSoupCount => neighborSoups.Count;

    internal static int SoftShadowPrintVersion => softShadowPrintVersion;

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
        NeighborSoup soup = CollectNeighborShadowSoup(map, memberBounds, castXQ, castZQ);
        if (soup.Positions.Count == 0)
        {
            return;
        }

        ulong source = soup.Hash;

        Vector3 origin = new Vector3(memberBounds.minX, 0f, memberBounds.minZ);
        if (context.inCoverSegment)
        {
            ULS_ControllerFrame.CollectCoverCloseRects(context, neighborRegions);
            DrawNeighborShadowPiece(new NeighborShadowKey(source, HashNeighborRegions(), castXQ, castZQ,
                NeighborShadowStrengthSteps, 0, 0, true), soup, origin, Vector3.zero,
                ULS_ControllerFrame.CoverCloseTopAltitude);
        }

        if (strengthQ > 0)
        {
            CollectMemberStrips(context.memberCells);

            DrawNeighborShadowPiece(new NeighborShadowKey(source, HashNeighborRegions(), castXQ, castZQ,
                (byte)strengthQ, shiftXQ, shiftZQ, false), soup, origin, shift,
                ULS_ControllerFrame.WellBandAltitude + LiftingShadowLift);
        }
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

    private static void DrawNeighborShadowPiece(in NeighborShadowKey key, NeighborSoup soup, Vector3 origin,
        Vector3 shift, float altitude)
    {
        if (!neighborShadowCache.TryGet(key, out Mesh mesh))
        {
            mesh = BuildNeighborShadowMesh(soup, origin, shift, key.strengthQ / (float)NeighborShadowStrengthSteps);
            neighborShadowCache.Add(key, mesh);
        }

        if (mesh != null)
        {
            ULS_MeshDraw.Draw(mesh, new Vector3(origin.x, altitude, origin.z), Quaternion.identity,
                MatBases.SunShadowFade);
        }
    }

    private static Mesh BuildNeighborShadowMesh(NeighborSoup soup, Vector3 origin, Vector3 shift, float strength01)
    {
        List<Vector3> soupPositions = soup.Positions;
        List<byte> soupReds = soup.Reds;
        neighborPositions.Clear();
        neighborColors.Clear();
        neighborTriangles.Clear();
        CollectNeighborCandidates(soup, shift);
        List<ShadowVertex> source = sourceScratch;
        foreach (int triangle in neighborCandidates)
        {
            int i = triangle * 3;
            source.Clear();
            float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
            float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
            for (int k = 0; k < 3; k++)
            {
                Vector3 position = soupPositions[i + k] + shift;
                source.Add(new ShadowVertex(position, soupReds[i + k]));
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
                    neighborPositions.Add(new Vector3(vertex.Position.x - origin.x, 0f, vertex.Position.z - origin.z));
                    byte red = (byte)Math.Clamp(MathF.Round(255f - (255f - vertex.Red) * strength01), 0f, 255f);
                    neighborColors.Add(new Color32(red, 0, 0, 0));
                }

                ULS_HalfPlaneClip.AppendFanTriangles(neighborTriangles, start, resultScratch.Count);
            }
        }

        neighborCandidates.Clear();
        if (neighborPositions.Count == 0)
        {
            return null;
        }

        return FillLiftingShadowMesh(neighborShadowCache.Rent("uls_lift_shadow_neighbor"), "uls_lift_shadow_neighbor",
            neighborPositions, neighborColors, neighborTriangles);
    }

    private static NeighborSoup CollectNeighborShadowSoup(Map map, CellRect memberBounds, short castXQ, short castZQ)
    {
        const int margin = 3;
        int reachX = (int)MathF.Ceiling(ULS_SoftShadowReach.CastMaxX) + margin;
        int reachNorth = (int)MathF.Ceiling(ULS_SoftShadowReach.CastMaxSouth) + margin;
        CellRect casters = CellRect.FromLimits(memberBounds.minX - reachX, memberBounds.minZ - margin,
            memberBounds.maxX + reachX, memberBounds.maxZ + reachNorth).ClipInsideMap(map);

        int frame = RealTime.frameCount;
        SweepIdleSoups(frame);
        ulong signature = NeighborLayerSignature(map, casters, frame);
        var key = new NeighborSoupKey(map.uniqueID, memberBounds);
        if (!neighborSoups.TryGetValue(key, out NeighborSoup soup))
        {
            soup = new NeighborSoup();
            neighborSoups.Add(key, soup);
        }
        else if (soup.CastXQ == castXQ && soup.CastZQ == castZQ && soup.PrintVersion == softShadowPrintVersion &&
                 soup.LayerSignature == signature)
        {
            soup.LastFrame = frame;
            return soup;
        }

        soup.CastXQ = castXQ;
        soup.CastZQ = castZQ;
        soup.PrintVersion = softShadowPrintVersion;
        soup.LayerSignature = signature;
        soup.LastFrame = frame;
        ScanNeighborShadowSoup(soup, map, casters,
            new Vector3(castXQ / ShadowCastQuantization, 0f, castZQ / ShadowCastQuantization));
        return soup;
    }

    private static void SweepIdleSoups(int frame)
    {
        if (frame == neighborSoupsSweptFrame)
        {
            return;
        }

        neighborSoupsSweptFrame = frame;
        staleSoupScratch.Clear();
        foreach (KeyValuePair<NeighborSoupKey, NeighborSoup> pair in neighborSoups)
        {
            if (frame - pair.Value.LastFrame > ULS_FrameMeshCache.MaxIdleFrames)
            {
                staleSoupScratch.Add(pair.Key);
            }
        }

        foreach (NeighborSoupKey stale in staleSoupScratch)
        {
            neighborSoups.Remove(stale);
        }

        staleSoupScratch.Clear();
    }

    private static ulong NeighborLayerSignature(Map map, CellRect casters, int frame)
    {
        if (frame != sectionSoftShadowCountsFrame)
        {
            sectionSoftShadowCountsFrame = frame;
            sectionSoftShadowCounts.Clear();
        }

        ulong hash = 14695981039346656037UL;
        for (int sx = casters.minX / Section.Size; sx <= casters.maxX / Section.Size; sx++)
        {
            for (int sz = casters.minZ / Section.Size; sz <= casters.maxZ / Section.Size; sz++)
            {
                var key = new SectionCountKey(map.uniqueID, sx, sz);
                if (!sectionSoftShadowCounts.TryGetValue(key, out int count))
                {
                    count = SectionSoftShadowCount(map, sx, sz);
                    sectionSoftShadowCounts.Add(key, count);
                }

                hash = MixShadowLayout(hash, count);
            }
        }

        return hash;
    }

    private static int SectionSoftShadowCount(Map map, int sx, int sz)
    {
        Section section = map.mapDrawer.SectionAt(new IntVec3(sx * Section.Size, 0, sz * Section.Size));
        SectionLayer layer = section?.GetLayer(typeof(SectionLayer_ThingsGeneral));
        if (layer == null)
        {
            return -1;
        }

        int count = 0;
        foreach (LayerSubMesh subMesh in layer.subMeshes)
        {
            if (subMesh.material == MatBases.SunShadowFade && !subMesh.disabled)
            {
                count += subMesh.verts.Count;
            }
        }

        return count;
    }

    private static void ScanNeighborShadowSoup(NeighborSoup soup, Map map, CellRect casters, Vector3 cast)
    {
        soup.Positions.Clear();
        soup.Reds.Clear();
        float softY = ULS_ControllerFrame.SoftShadowAltitude;
        ulong hash = 14695981039346656037UL;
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

                foreach (LayerSubMesh subMesh in layer.subMeshes)
                {
                    if (subMesh.material != MatBases.SunShadowFade || subMesh.disabled)
                    {
                        continue;
                    }

                    List<Vector3> verts = subMesh.verts;
                    List<Color32> colors = subMesh.colors;
                    List<int> tris = subMesh.tris;
                    for (int t = 0; t + 2 < tris.Count; t += 3)
                    {
                        if (Math.Abs(verts[tris[t]].y - softY) > NeighborShadowAltitudeTolerance)
                        {
                            continue;
                        }

                        for (int k = 0; k < 3; k++)
                        {
                            int index = tris[t + k];
                            Color32 color = colors[index];
                            Vector3 position = verts[index] + cast * (color.a / 255f);
                            position.y = 0f;
                            soup.Positions.Add(position);
                            soup.Reds.Add(color.r);
                            hash = MixShadowLayout(hash, BitConverter.SingleToInt32Bits(position.x));
                            hash = MixShadowLayout(hash, BitConverter.SingleToInt32Bits(position.z));
                            hash = MixShadowLayout(hash, color.r);
                        }
                    }
                }
            }
        }

        soup.Hash = hash;
        BuildNeighborBuckets(soup);
    }

    private static void TriangleCellRange(List<Vector3> positions, int i, out int minX, out int maxX, out int minZ,
        out int maxZ)
    {
        Vector3 a = positions[i];
        Vector3 b = positions[i + 1];
        Vector3 c = positions[i + 2];
        minX = (int)MathF.Floor(Math.Min(a.x, Math.Min(b.x, c.x)) - NeighborBucketMargin);
        maxX = (int)MathF.Floor(Math.Max(a.x, Math.Max(b.x, c.x)) + NeighborBucketMargin);
        minZ = (int)MathF.Floor(Math.Min(a.z, Math.Min(b.z, c.z)) - NeighborBucketMargin);
        maxZ = (int)MathF.Floor(Math.Max(a.z, Math.Max(b.z, c.z)) + NeighborBucketMargin);
    }

    private static void BuildNeighborBuckets(NeighborSoup soup)
    {
        List<Vector3> positions = soup.Positions;
        int triangleCount = positions.Count / 3;
        if (triangleCount == 0)
        {
            soup.GridWidth = 0;
            soup.GridHeight = 0;
            return;
        }

        int gridMinX = int.MaxValue, gridMinZ = int.MaxValue, gridMaxX = int.MinValue, gridMaxZ = int.MinValue;
        for (int t = 0; t < triangleCount; t++)
        {
            TriangleCellRange(positions, t * 3, out int minX, out int maxX, out int minZ, out int maxZ);
            gridMinX = Math.Min(gridMinX, minX);
            gridMaxX = Math.Max(gridMaxX, maxX);
            gridMinZ = Math.Min(gridMinZ, minZ);
            gridMaxZ = Math.Max(gridMaxZ, maxZ);
        }

        int width = gridMaxX - gridMinX + 1;
        int height = gridMaxZ - gridMinZ + 1;
        int cells = width * height;
        soup.GridMinX = gridMinX;
        soup.GridMinZ = gridMinZ;
        soup.GridWidth = width;
        soup.GridHeight = height;
        if (soup.BucketStart.Length < cells + 1)
        {
            soup.BucketStart = new int[cells + 1];
        }

        if (soup.TriangleStamp.Length < triangleCount)
        {
            soup.TriangleStamp = new int[triangleCount];
        }

        int[] start = soup.BucketStart;
        Array.Clear(start, 0, cells + 1);
        Array.Clear(soup.TriangleStamp, 0, triangleCount);
        soup.CandidateStamp = 0;
        for (int t = 0; t < triangleCount; t++)
        {
            TriangleCellRange(positions, t * 3, out int minX, out int maxX, out int minZ, out int maxZ);
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    start[(z - gridMinZ) * width + (x - gridMinX) + 1]++;
                }
            }
        }

        for (int c = 0; c < cells; c++)
        {
            start[c + 1] += start[c];
        }

        if (soup.BucketTriangles.Length < start[cells])
        {
            soup.BucketTriangles = new int[start[cells]];
        }

        int[] entries = soup.BucketTriangles;
        for (int t = 0; t < triangleCount; t++)
        {
            TriangleCellRange(positions, t * 3, out int minX, out int maxX, out int minZ, out int maxZ);
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    entries[start[(z - gridMinZ) * width + (x - gridMinX)]++] = t;
                }
            }
        }

        for (int c = cells; c > 0; c--)
        {
            start[c] = start[c - 1];
        }

        start[0] = 0;
    }

    private static void CollectNeighborCandidates(NeighborSoup soup, Vector3 shift)
    {
        neighborCandidates.Clear();
        if (soup.GridWidth == 0 || neighborRegions.Count == 0)
        {
            return;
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

        int minX = Math.Max(soup.GridMinX, (int)MathF.Floor(minXf - shift.x - NeighborBucketMargin));
        int maxX = Math.Min(soup.GridMinX + soup.GridWidth - 1, (int)MathF.Floor(maxXf - shift.x + NeighborBucketMargin));
        int minZ = Math.Max(soup.GridMinZ, (int)MathF.Floor(minZf - shift.z - NeighborBucketMargin));
        int maxZ = Math.Min(soup.GridMinZ + soup.GridHeight - 1, (int)MathF.Floor(maxZf - shift.z + NeighborBucketMargin));
        if (minX > maxX || minZ > maxZ)
        {
            return;
        }

        if (soup.CandidateStamp == int.MaxValue)
        {
            soup.CandidateStamp = 0;
            Array.Clear(soup.TriangleStamp);
        }

        int stamp = ++soup.CandidateStamp;
        int[] stamps = soup.TriangleStamp;
        int[] start = soup.BucketStart;
        int[] entries = soup.BucketTriangles;
        for (int z = minZ; z <= maxZ; z++)
        {
            int row = (z - soup.GridMinZ) * soup.GridWidth - soup.GridMinX;
            for (int x = minX; x <= maxX; x++)
            {
                int cell = row + x;
                for (int e = start[cell]; e < start[cell + 1]; e++)
                {
                    int triangle = entries[e];
                    if (stamps[triangle] != stamp)
                    {
                        stamps[triangle] = stamp;
                        neighborCandidates.Add(triangle);
                    }
                }
            }
        }

        neighborCandidates.Sort();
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
