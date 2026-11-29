namespace Universal_Lift_Structure;

internal static class ULS_LiftSunShadowDraw
{
    private static readonly Color32 FlatVertexColor = new Color32(0, 0, 0, 0);

    private readonly record struct MeshKey(ULS_GroupLiftRun run, int epoch, int version);

    private static readonly ULS_FrameMeshCache<MeshKey> meshes = new ULS_FrameMeshCache<MeshKey>();

    private readonly struct ShadowPoint : IULS_ClipVertex<ShadowPoint>
    {
        internal readonly Vector2 P;

        internal ShadowPoint(Vector2 p)
        {
            P = p;
        }

        public float Along(bool alongX) => alongX ? P.x : P.y;

        public static ShadowPoint Lerp(in ShadowPoint from, in ShadowPoint to, float t) =>
            new ShadowPoint(from.P + (to.P - from.P) * t);
    }

    private sealed class Output
    {
        internal readonly List<Vector3> verts = new List<Vector3>();
        internal readonly List<Color32> colors = new List<Color32>();
        internal readonly List<int> tris = new List<int>();

        internal void Clear()
        {
            verts.Clear();
            colors.Clear();
            tris.Clear();
        }
    }

    [ULS_ScratchBuffer]
    private static readonly Output output = new Output();

    [ULS_ScratchBuffer]
    private static readonly List<ShadowPoint> polygonScratch = new List<ShadowPoint>(8);

    [ULS_ScratchBuffer]
    private static readonly List<ShadowPoint> clipScratchA = new List<ShadowPoint>(8);

    [ULS_ScratchBuffer]
    private static readonly List<ShadowPoint> clipScratchB = new List<ShadowPoint>(8);

    internal static bool IsEmpty => meshes.IsEmpty;

    internal static void ClearMeshCache()
    {
        meshes.Clear();
    }

    internal static void Draw(ULS_GroupDrawContext context)
    {
        if (!Enabled(context.map))
        {
            return;
        }

        Mesh mesh = MeshFor(context.map, context.run, context.presenter.ShadowParts(context.run));
        if (mesh != null)
        {
            ULS_MeshDraw.Draw(mesh, Matrix4x4.Translate(new Vector3(0f, AltitudeLayer.Shadows.AltitudeFor(), 0f)),
                MatBases.SunShadow);
        }
    }

    internal static bool Enabled(Map map)
    {
        return MatBases.SunShadow.shader.isSupported && DebugViewSettings.drawShadows && !map.Biome.disableShadows &&
               ULS_DrawCompatHooks.SunShadowMeshReplaced?.Invoke() != true;
    }

    internal static Mesh MeshFor(Map map, ULS_GroupLiftRun run, ULS_LiftShadowParts parts)
    {
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null)
        {
            return null;
        }

        groupComp.SettleSunShadowFanout();
        MeshKey key = new MeshKey(run, groupComp.LiftSunShadowEpoch, run.sunShadowVersion);
        if (meshes.TryGet(key, out Mesh mesh))
        {
            return mesh;
        }

        output.Clear();
        Build(groupComp, run, parts, output);
        if (output.tris.Count == 0)
        {
            meshes.Add(key, null);
            return null;
        }

        mesh = meshes.Rent("uls_lift_sun_shadow");
        ULS_EngineMeshWriter.Write(mesh, output.verts, output.tris, colors: output.colors);
        meshes.Add(key, mesh);
        output.Clear();
        return mesh;
    }

    internal static void CollectCurrentGeometry(Map map, List<Vector3> verts, List<Color32> colors, List<int> tris)
    {
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null || !ULS_LiftPresentation.AnimationActive || !Enabled(map))
        {
            return;
        }

        float y = AltitudeLayer.Shadows.AltitudeFor();
        List<Vector3> meshVerts = new List<Vector3>();
        List<Color32> meshColors = new List<Color32>();
        List<int> meshTris = new List<int>();
        foreach (ULS_GroupLiftRun run in groupComp.InFlightLiftRuns)
        {
            Mesh mesh = run.settled ? null : MeshFor(map, run, ULS_LiftPresenter.For(run).ShadowParts(run));
            if (mesh == null)
            {
                continue;
            }

            ULS_EngineMeshReader.Positions(mesh, meshVerts);
            ULS_EngineMeshReader.Colors(mesh, meshColors);
            ULS_EngineMeshReader.Triangles(mesh, meshTris);
            int start = verts.Count;
            for (int i = 0; i < meshVerts.Count; i++)
            {
                verts.Add(meshVerts[i] + new Vector3(0f, y, 0f));
                colors.Add(meshColors[i]);
            }

            for (int i = 0; i < meshTris.Count; i++)
            {
                tris.Add(start + meshTris[i]);
            }
        }
    }

    private static void Build(ULS_ControllerGroupMapComponent groupComp, ULS_GroupLiftRun run,
        ULS_LiftShadowParts parts, Output into)
    {
        IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> liftCells = groupComp.GetSunShadowFootprintIndex();
        if (liftCells == null)
        {
            return;
        }

        Map map = groupComp.map;
        Vector3 cast3 = ULS_LiftClipRenderer.QuantizedShadowCast();
        Vector2 cast = new Vector2(cast3.x, cast3.z);
        IReadOnlyList<ULS_LiftFootprintEntry> footprints = groupComp.GetInFlightFootprintViewFor(run);
        for (int i = 0; i < footprints.Count; i++)
        {
            ULS_LiftFootprintEntry entry = footprints[i];
            if (!(entry.structure.def.staticSunShadowHeight > 0f))
            {
                continue;
            }

            foreach (IntVec3 cell in entry.footprint)
            {
                if (liftCells.TryGetValue(cell, out ULS_LiftFootprintEntry owner) &&
                    ReferenceEquals(owner.structure, entry.structure))
                {
                    AddCell(into, groupComp, liftCells, cell, owner, parts, cast);
                }
            }
        }

        if ((parts & (ULS_LiftShadowParts.ShaftWall | ULS_LiftShadowParts.NeighborShift)) == 0)
        {
            return;
        }

        if (!groupComp.TryGetInFlightShaftFor(run, out ULS_LiftShaftEntry shaft))
        {
            return;
        }

        if ((parts & ULS_LiftShadowParts.ShaftWall) != 0)
        {
            AddShaftWallCast(into, map, shaft, cast);
        }

        if ((parts & ULS_LiftShadowParts.NeighborShift) != 0)
        {
            AddNeighborCast(into, groupComp, shaft, cast);
        }
    }

    private static readonly Type SunShadowLayerType = AccessTools.TypeByName("Verse.SectionLayer_SunShadows");

    private static void AddNeighborCast(Output into, ULS_ControllerGroupMapComponent groupComp, ULS_LiftShaftEntry entry,
        Vector2 cast)
    {
        Map map = groupComp.map;
        HashSet<IntVec3> memberCells = entry.shaft.MemberCells;
        if (!(entry.drop > 0f) || memberCells == null || memberCells.Count == 0 || SunShadowLayerType == null)
        {
            return;
        }

        int minX = int.MaxValue, maxX = int.MinValue, minZ = int.MaxValue, maxZ = int.MinValue;
        foreach (IntVec3 cell in memberCells)
        {
            minX = Math.Min(minX, cell.x);
            maxX = Math.Max(maxX, cell.x);
            minZ = Math.Min(minZ, cell.z);
            maxZ = Math.Max(maxZ, cell.z);
        }

        Vector2 shift = NeighborShift(cast, entry.drop);
        CellRect casters = NeighborCasters(map, minX, maxX, minZ, maxZ, shift);
        int sxMin = casters.minX / Section.Size, sxMax = casters.maxX / Section.Size;
        int szMin = casters.minZ / Section.Size, szMax = casters.maxZ / Section.Size;
        NeighborCastCandidates candidates = groupComp.NeighborCastCandidatesFor(entry.run);
        if (!candidates.Covers(groupComp, cast, minX, maxX, minZ, maxZ, entry.drop, sxMin, sxMax, szMin, szMax))
        {
            candidates.Fill(groupComp, cast, minX, maxX, minZ, maxZ, Math.Max(2f * entry.drop, 1f));
        }

        Span<Vector2> points = stackalloc Vector2[3];
        List<Vector2> unshifted = candidates.points;
        List<int> sections = candidates.sections;
        for (int t = 0; t < sections.Count; t++)
        {
            int sx = sections[t] >> 16, sz = sections[t] & 0xFFFF;
            if (sx < sxMin || sx > sxMax || sz < szMin || sz > szMax)
            {
                continue;
            }

            float pMinX = float.PositiveInfinity, pMaxX = float.NegativeInfinity;
            float pMinZ = float.PositiveInfinity, pMaxZ = float.NegativeInfinity;
            for (int k = 0; k < 3; k++)
            {
                Vector2 point = unshifted[t * 3 + k] + shift;
                points[k] = point;
                pMinX = Math.Min(pMinX, point.x);
                pMaxX = Math.Max(pMaxX, point.x);
                pMinZ = Math.Min(pMinZ, point.y);
                pMaxZ = Math.Max(pMaxZ, point.y);
            }

            if (pMaxX <= minX || pMinX >= maxX + 1 || pMaxZ <= minZ || pMinZ >= maxZ + 1)
            {
                continue;
            }

            AddClippedPolygon(into, map, entry.shaft, inside: true, points);
        }
    }

    private static Vector2 NeighborShift(Vector2 cast, float drop) =>
        cast * (drop * ULS_LiftClipRenderer.DepthPerSinkCell) + new Vector2(0f, -drop);

    private static CellRect NeighborCasters(Map map, int minX, int maxX, int minZ, int maxZ, Vector2 shift)
    {
        int reachX = (int)MathF.Ceiling(ULS_SoftShadowReach.CastMaxX + Math.Abs(shift.x)) + 1;
        int reachZ = (int)MathF.Ceiling(ULS_SoftShadowReach.CastMaxSouth + Math.Abs(shift.y)) + 1;
        return CellRect.FromLimits(minX - reachX, minZ - reachZ, maxX + reachX, maxZ + reachZ).ClipInsideMap(map);
    }

    internal sealed class NeighborCastCandidates
    {
        internal readonly List<Vector2> points = new List<Vector2>();
        internal readonly List<int> sections = new List<int>();
        private readonly List<(Section section, int revision)> sources = new List<(Section, int)>();
        private Vector2 cast;
        private int minX, maxX, minZ, maxZ;
        private float coveredDrop = -1f;
        private int sxMin, sxMax, szMin, szMax;

        internal bool Covers(ULS_ControllerGroupMapComponent groupComp, Vector2 currentCast, int curMinX, int curMaxX,
            int curMinZ, int curMaxZ, float drop, int curSxMin, int curSxMax, int curSzMin, int curSzMax)
        {
            if (currentCast != cast || curMinX != minX || curMaxX != maxX || curMinZ != minZ || curMaxZ != maxZ ||
                drop > coveredDrop || curSxMin < sxMin || curSxMax > sxMax || curSzMin < szMin || curSzMax > szMax)
            {
                return false;
            }

            for (int i = 0; i < sources.Count; i++)
            {
                if (groupComp.SunShadowLayerRevision(sources[i].section) != sources[i].revision)
                {
                    return false;
                }
            }

            return true;
        }

        internal bool Reads(Section section)
        {
            for (int i = 0; i < sources.Count; i++)
            {
                if (ReferenceEquals(sources[i].section, section))
                {
                    return true;
                }
            }

            return false;
        }

        internal void Fill(ULS_ControllerGroupMapComponent groupComp, Vector2 newCast, int newMinX, int newMaxX,
            int newMinZ, int newMaxZ, float newCoveredDrop)
        {
            Map map = groupComp.map;
            points.Clear();
            sections.Clear();
            sources.Clear();
            cast = newCast;
            minX = newMinX;
            maxX = newMaxX;
            minZ = newMinZ;
            maxZ = newMaxZ;
            coveredDrop = newCoveredDrop;
            Vector2 far = NeighborShift(newCast, newCoveredDrop);
            CellRect casters = NeighborCasters(map, newMinX, newMaxX, newMinZ, newMaxZ, far);
            sxMin = casters.minX / Section.Size;
            sxMax = casters.maxX / Section.Size;
            szMin = casters.minZ / Section.Size;
            szMax = casters.maxZ / Section.Size;

            const float Slack = 0.001f;
            float lowX = newMinX - Math.Max(0f, far.x) - Slack, highX = newMaxX + 1 - Math.Min(0f, far.x) + Slack;
            float lowZ = newMinZ - Math.Max(0f, far.y) - Slack, highZ = newMaxZ + 1 - Math.Min(0f, far.y) + Slack;
            for (int sx = sxMin; sx <= sxMax; sx++)
            {
                for (int sz = szMin; sz <= szMax; sz++)
                {
                    Section section = map.mapDrawer.SectionAt(new IntVec3(sx * Section.Size, 0, sz * Section.Size));
                    SectionLayer layer = section?.GetLayer(SunShadowLayerType);
                    if (layer == null)
                    {
                        continue;
                    }

                    sources.Add((section, groupComp.SunShadowLayerRevision(section)));
                    SectionCastTriangles cached = groupComp.SectionCastTrianglesFor(section, layer, newCast);
                    cached.Collect(lowX, highX, lowZ, highZ, selectedScratch);
                    for (int i = 0; i < selectedScratch.Count; i++)
                    {
                        int first = selectedScratch[i] * 3;
                        points.Add(cached.points[first]);
                        points.Add(cached.points[first + 1]);
                        points.Add(cached.points[first + 2]);
                        sections.Add(sx << 16 | sz);
                    }
                }
            }

            selectedScratch.Clear();
        }
    }

    [ULS_ScratchBuffer]
    private static readonly List<int> selectedScratch = new List<int>();

    internal sealed class SectionCastTriangles
    {
        internal readonly List<Vector2> points = new List<Vector2>();
        private readonly List<float> minX = new List<float>();
        private readonly List<float> maxX = new List<float>();
        private readonly List<float> minZ = new List<float>();
        private readonly List<float> maxZ = new List<float>();
        private readonly List<List<int>> rows = new List<List<int>>();
        private int rowCount;
        private int baseRow;
        private float maxSpanZ;
        private int revision = -1;
        private Vector2 cast;

        internal bool Matches(int currentRevision, Vector2 currentCast) =>
            revision == currentRevision && cast == currentCast;

        internal void Fill(SectionLayer layer, Vector2 newCast, int newRevision)
        {
            revision = newRevision;
            cast = newCast;
            points.Clear();
            minX.Clear();
            maxX.Clear();
            minZ.Clear();
            maxZ.Clear();
            maxSpanZ = 0f;
            int lowRow = int.MaxValue, highRow = int.MinValue;
            foreach (LayerSubMesh subMesh in layer.subMeshes)
            {
                if (subMesh.material != MatBases.SunShadow || subMesh.disabled)
                {
                    continue;
                }

                List<Vector3> verts = subMesh.verts;
                List<Color32> colors = subMesh.colors;
                List<int> tris = subMesh.tris;
                for (int t = 0; t + 2 < tris.Count; t += 3)
                {
                    float pMinX = float.PositiveInfinity, pMaxX = float.NegativeInfinity;
                    float pMinZ = float.PositiveInfinity, pMaxZ = float.NegativeInfinity;
                    for (int k = 0; k < 3; k++)
                    {
                        int index = tris[t + k];
                        Vector3 vertex = verts[index];
                        Vector2 point = new Vector2(vertex.x, vertex.z) + newCast * (colors[index].a / 255f);
                        points.Add(point);
                        pMinX = Math.Min(pMinX, point.x);
                        pMaxX = Math.Max(pMaxX, point.x);
                        pMinZ = Math.Min(pMinZ, point.y);
                        pMaxZ = Math.Max(pMaxZ, point.y);
                    }

                    minX.Add(pMinX);
                    maxX.Add(pMaxX);
                    minZ.Add(pMinZ);
                    maxZ.Add(pMaxZ);
                    maxSpanZ = Math.Max(maxSpanZ, pMaxZ - pMinZ);
                    int row = (int)MathF.Floor(pMinZ);
                    lowRow = Math.Min(lowRow, row);
                    highRow = Math.Max(highRow, row);
                }
            }

            for (int i = 0; i < rowCount; i++)
            {
                rows[i].Clear();
            }

            rowCount = minZ.Count == 0 ? 0 : highRow - lowRow + 1;
            baseRow = lowRow;
            while (rows.Count < rowCount)
            {
                rows.Add(new List<int>());
            }

            for (int i = 0; i < minZ.Count; i++)
            {
                rows[(int)MathF.Floor(minZ[i]) - baseRow].Add(i);
            }
        }

        internal void Collect(float lowX, float highX, float lowZ, float highZ, List<int> selected)
        {
            selected.Clear();
            if (rowCount == 0)
            {
                return;
            }

            int first = Math.Max(0, (int)MathF.Floor(lowZ - maxSpanZ) - baseRow);
            int last = Math.Min(rowCount - 1, (int)MathF.Floor(highZ) - baseRow);
            for (int r = first; r <= last; r++)
            {
                List<int> row = rows[r];
                for (int j = 0; j < row.Count; j++)
                {
                    int i = row[j];
                    if (maxX[i] < lowX || minX[i] > highX || maxZ[i] < lowZ || minZ[i] > highZ)
                    {
                        continue;
                    }

                    selected.Add(i);
                }
            }

            selected.Sort();
        }
    }

    private static void AddCell(Output into, ULS_ControllerGroupMapComponent groupComp,
        IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> liftCells, IntVec3 cell, ULS_LiftFootprintEntry entry,
        ULS_LiftShadowParts parts, Vector2 cast)
    {
        Map map = groupComp.map;
        Building edifice = map.edificeGrid[cell];
        bool inFlight = IsInFlight(groupComp, edifice);
        float outsideHeight = entry.sunShadowHeight;
        float fullHeight = entry.structure.def.staticSunShadowHeight;
        float ownStatic = edifice?.def?.staticSunShadowHeight ?? fullHeight;

        if (!inFlight && edifice?.def != null && ownStatic >= fullHeight)
        {
            return;
        }

        if ((parts & ULS_LiftShadowParts.Inside) != 0)
        {
            AddInsideCast(into, map, liftCells, cell, entry, fullHeight, cast);
        }

        if ((parts & ULS_LiftShadowParts.Outside) != 0)
        {
            AddOutsideCast(into, groupComp, liftCells, cell, entry, outsideHeight, cast);
        }

        if ((parts & ULS_LiftShadowParts.TallerNeighborStrips) != 0)
        {
            AddTallerNeighborStrips(into, cell, outsideHeight, ownStatic, groupComp, liftCells, cast);
        }
    }

    private static void AddInsideCast(Output into, Map map,
        IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> liftCells, IntVec3 cell, ULS_LiftFootprintEntry entry,
        float height, Vector2 cast)
    {
        float southZ = cell.z - entry.drop;
        float northZ = southZ + 1f;
        Vector2 extrude = cast * height;
        AddClippedQuad(into, map, entry.shaft, inside: true,
            new Vector2(cell.x, southZ), new Vector2(cell.x, northZ),
            new Vector2(cell.x + 1, northZ), new Vector2(cell.x + 1, southZ));
        if (InsideNeighborHeight(liftCells, cell + IntVec3.West, entry) < height)
        {
            AddClippedEdgeSweep(into, map, entry.shaft, inside: true,
                new Vector2(cell.x, southZ), new Vector2(cell.x, northZ), extrude);
        }

        if (InsideNeighborHeight(liftCells, cell + IntVec3.East, entry) < height)
        {
            AddClippedEdgeSweep(into, map, entry.shaft, inside: true,
                new Vector2(cell.x + 1, southZ), new Vector2(cell.x + 1, northZ), extrude);
        }

        if (InsideNeighborHeight(liftCells, cell + IntVec3.South, entry) < height)
        {
            AddClippedEdgeSweep(into, map, entry.shaft, inside: true,
                new Vector2(cell.x, southZ), new Vector2(cell.x + 1, southZ), extrude);
        }

        if (cast.y > 0f && InsideNeighborHeight(liftCells, cell + IntVec3.North, entry) < height)
        {
            AddClippedEdgeSweep(into, map, entry.shaft, inside: true,
                new Vector2(cell.x, northZ), new Vector2(cell.x + 1, northZ), extrude);
        }
    }

    private static void AddOutsideCast(Output into, ULS_ControllerGroupMapComponent groupComp,
        IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> liftCells, IntVec3 cell, ULS_LiftFootprintEntry entry,
        float height, Vector2 cast)
    {
        Map map = groupComp.map;
        if (!(height > 0f))
        {
            return;
        }

        Vector2 extrude = cast * height;
        AddClippedQuad(into, map, entry.shaft, inside: false,
            new Vector2(cell.x, cell.z), new Vector2(cell.x, cell.z + 1),
            new Vector2(cell.x + 1, cell.z + 1), new Vector2(cell.x + 1, cell.z));
        if (OutsideNeighborHeight(groupComp, liftCells, cell + IntVec3.West) < height)
        {
            AddClippedEdgeSweep(into, map, entry.shaft, inside: false,
                new Vector2(cell.x, cell.z), new Vector2(cell.x, cell.z + 1), extrude);
        }

        if (OutsideNeighborHeight(groupComp, liftCells, cell + IntVec3.East) < height)
        {
            AddClippedEdgeSweep(into, map, entry.shaft, inside: false,
                new Vector2(cell.x + 1, cell.z), new Vector2(cell.x + 1, cell.z + 1), extrude);
        }

        if (OutsideNeighborHeight(groupComp, liftCells, cell + IntVec3.South) < height)
        {
            AddClippedEdgeSweep(into, map, entry.shaft, inside: false,
                new Vector2(cell.x, cell.z), new Vector2(cell.x + 1, cell.z), extrude);
        }

        if (cast.y > 0f && OutsideNeighborHeight(groupComp, liftCells, cell + IntVec3.North) < height)
        {
            AddClippedEdgeSweep(into, map, entry.shaft, inside: false,
                new Vector2(cell.x, cell.z + 1), new Vector2(cell.x + 1, cell.z + 1), extrude);
        }
    }

    private static void AddTallerNeighborStrips(Output into, IntVec3 cell, float height, float ownStatic,
        ULS_ControllerGroupMapComponent groupComp, IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> liftCells,
        Vector2 cast)
    {
        if (TryGetTallerNeighbor(cell + IntVec3.West, height, ownStatic, groupComp, liftCells, out float westHeight))
        {
            AddEdgeSweep(into, new Vector2(cell.x, cell.z), new Vector2(cell.x, cell.z + 1), cast * westHeight);
        }

        if (TryGetTallerNeighbor(cell + IntVec3.East, height, ownStatic, groupComp, liftCells, out float eastHeight))
        {
            AddEdgeSweep(into, new Vector2(cell.x + 1, cell.z), new Vector2(cell.x + 1, cell.z + 1),
                cast * eastHeight);
        }

        if (TryGetTallerNeighbor(cell + IntVec3.South, height, ownStatic, groupComp, liftCells, out float southHeight))
        {
            AddEdgeSweep(into, new Vector2(cell.x, cell.z), new Vector2(cell.x + 1, cell.z), cast * southHeight);
        }
    }

    private static void AddShaftWallCast(Output into, Map map, ULS_LiftShaftEntry entry, Vector2 cast)
    {
        if (!(entry.drop > 0f) || entry.shaft.MemberCells == null)
        {
            return;
        }

        Vector2 extrude = cast * (entry.drop * ULS_LiftClipRenderer.DepthPerSinkCell);
        foreach (IntVec3 cell in entry.shaft.MemberCells)
        {
            float southZ = cell.z - entry.drop;
            float northZ = southZ + 1f;
            if (!entry.shaft.IsSupport(cell + IntVec3.West))
            {
                AddClippedEdgeSweep(into, map, entry.shaft, inside: true,
                    new Vector2(cell.x, southZ), new Vector2(cell.x, northZ), extrude);
            }

            if (!entry.shaft.IsSupport(cell + IntVec3.East))
            {
                AddClippedEdgeSweep(into, map, entry.shaft, inside: true,
                    new Vector2(cell.x + 1, southZ), new Vector2(cell.x + 1, northZ), extrude);
            }

            if (!entry.shaft.IsSupport(cell + IntVec3.South))
            {
                AddClippedEdgeSweep(into, map, entry.shaft, inside: true,
                    new Vector2(cell.x, southZ), new Vector2(cell.x + 1, southZ), extrude);
            }

            if (!entry.shaft.IsSupport(cell + IntVec3.North))
            {
                AddClippedEdgeSweep(into, map, entry.shaft, inside: true,
                    new Vector2(cell.x, northZ), new Vector2(cell.x + 1, northZ), extrude);
            }
        }
    }

    private static float InsideNeighborHeight(IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> liftCells,
        IntVec3 side, ULS_LiftFootprintEntry entry)
    {
        if (liftCells.TryGetValue(side, out ULS_LiftFootprintEntry neighbor) &&
            ReferenceEquals(neighbor.shaft.MemberCells, entry.shaft.MemberCells))
        {
            return neighbor.structure.def.staticSunShadowHeight;
        }

        return 0f;
    }

    private static float OutsideNeighborHeight(ULS_ControllerGroupMapComponent groupComp,
        IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> liftCells, IntVec3 side)
    {
        Map map = groupComp.map;
        if (!side.InBounds(map))
        {
            return float.MaxValue;
        }

        if (liftCells.TryGetValue(side, out ULS_LiftFootprintEntry neighbor))
        {
            return neighbor.sunShadowHeight;
        }

        Building edifice = map.edificeGrid[side];
        if (edifice == null || IsInFlight(groupComp, edifice))
        {
            return 0f;
        }

        return edifice.def?.staticSunShadowHeight ?? 0f;
    }

    private static bool TryGetTallerNeighbor(IntVec3 side, float height, float ownStatic,
        ULS_ControllerGroupMapComponent groupComp, IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> liftCells,
        out float neighborHeight)
    {
        neighborHeight = 0f;
        Map map = groupComp.map;
        if (!side.InBounds(map) || liftCells.ContainsKey(side))
        {
            return false;
        }

        Building edifice = map.edificeGrid[side];
        if (edifice == null || IsInFlight(groupComp, edifice))
        {
            return false;
        }

        neighborHeight = edifice.def?.staticSunShadowHeight ?? 0f;
        return neighborHeight > height && neighborHeight <= ownStatic;
    }

    private static bool IsInFlight(ULS_ControllerGroupMapComponent groupComp, Building edifice)
    {
        return edifice != null && groupComp.IsInFlightStructure(edifice);
    }

    private static void AddClippedEdgeSweep(Output into, Map map, ULS_ShaftBounds shaft, bool inside,
        Vector2 a, Vector2 b, Vector2 extrude)
    {
        AddClippedQuad(into, map, shaft, inside, a, b, b + extrude, a + extrude);
    }

    private static void AddEdgeSweep(Output into, Vector2 a, Vector2 b, Vector2 extrude)
    {
        polygonScratch.Clear();
        polygonScratch.Add(new ShadowPoint(a));
        polygonScratch.Add(new ShadowPoint(b));
        polygonScratch.Add(new ShadowPoint(b + extrude));
        polygonScratch.Add(new ShadowPoint(a + extrude));
        AppendFan(into, polygonScratch);
    }

    private static void AddClippedQuad(Output into, Map map, ULS_ShaftBounds shaft, bool inside,
        Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
    {
        ReadOnlySpan<Vector2> points = stackalloc Vector2[] { p0, p1, p2, p3 };
        AddClippedPolygon(into, map, shaft, inside, points);
    }

    private static void AddClippedPolygon(Output into, Map map, ULS_ShaftBounds shaft, bool inside,
        ReadOnlySpan<Vector2> points)
    {
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
        foreach (Vector2 point in points)
        {
            minX = Math.Min(minX, point.x);
            maxX = Math.Max(maxX, point.x);
            minZ = Math.Min(minZ, point.y);
            maxZ = Math.Max(maxZ, point.y);
        }

        if (!(maxX - minX > 0f) || !(maxZ - minZ > 0f))
        {
            return;
        }

        int cellMinX = (int)MathF.Floor(minX);
        int cellMaxX = (int)MathF.Ceiling(maxX) - 1;
        int cellMinZ = (int)MathF.Floor(minZ);
        int cellMaxZ = (int)MathF.Ceiling(maxZ) - 1;
        for (int cz = cellMinZ; cz <= cellMaxZ; cz++)
        {
            for (int cx = cellMinX; cx <= cellMaxX; cx++)
            {
                IntVec3 cell = new IntVec3(cx, 0, cz);
                if (!cell.InBounds(map) || shaft.IsSupport(cell) != inside)
                {
                    continue;
                }

                polygonScratch.Clear();
                foreach (Vector2 point in points)
                {
                    polygonScratch.Add(new ShadowPoint(point));
                }

                ULS_HalfPlaneClip.Clip(polygonScratch, clipScratchA, cx, alongX: true, keepGreater: true);
                ULS_HalfPlaneClip.Clip(clipScratchA, clipScratchB, cx + 1, alongX: true, keepGreater: false);
                ULS_HalfPlaneClip.Clip(clipScratchB, clipScratchA, cz, alongX: false, keepGreater: true);
                ULS_HalfPlaneClip.Clip(clipScratchA, clipScratchB, cz + 1, alongX: false, keepGreater: false);
                AppendFan(into, clipScratchB);
            }
        }
    }

    private static void AppendFan(Output into, List<ShadowPoint> polygon)
    {
        if (polygon.Count < 3)
        {
            return;
        }

        Vector2 pivot = polygon[0].P;
        float twiceArea = 0f;
        for (int i = 1; i < polygon.Count - 1; i++)
        {
            Vector2 a = polygon[i].P - pivot;
            Vector2 b = polygon[i + 1].P - pivot;
            twiceArea += a.x * b.y - b.x * a.y;
        }

        if (!(Math.Abs(twiceArea) > 1e-6f))
        {
            return;
        }

        int start = into.verts.Count;
        for (int i = 0; i < polygon.Count; i++)
        {
            into.verts.Add(new Vector3(polygon[i].P.x, 0f, polygon[i].P.y));
            into.colors.Add(FlatVertexColor);
        }

        bool clockwise = twiceArea < 0f;
        for (int i = 1; i < polygon.Count - 1; i++)
        {
            into.tris.Add(start);
            into.tris.Add(start + (clockwise ? i : i + 1));
            into.tris.Add(start + (clockwise ? i + 1 : i));
        }
    }
}
