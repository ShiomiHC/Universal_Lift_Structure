using EdgeKind = Universal_Lift_Structure.ULS_ControllerFrame.EdgeKind;
using CornerKind = Universal_Lift_Structure.ULS_ControllerFrame.CornerKind;

namespace Universal_Lift_Structure;

internal static class ULS_ControllerCoverGlow
{
    internal const float HaloPeak = 0.15f;
    internal const float HaloWidthMin = 0.15f;
    internal const float HaloWidthMax = 0.3f;

    internal const float LampHaloPeak = 0.22f;
    internal const float LampHaloRadiusMin = 0.2f;
    internal const float LampHaloRadiusMax = 0.4f;

    private const float SpeckleAmp = 0.5f;

    private const int Subdiv = 8;
    private const int LineRows = 2;
    private const int LampColumns = 6;

    private const float HaloReach = ULS_ControllerFrame.FrameMidline +
                                    (HaloWidthMax > LampHaloRadiusMax ? HaloWidthMax : LampHaloRadiusMax);

    private const int BuryBits = 5;
    private const int BuryLevels = (1 << BuryBits) - 1;

    internal static readonly Color ManualLampColor = new Color(240f / 255f, 240f / 255f, 232f / 255f);

    private static readonly ULS_FrameMeshCache<MeshKey> meshes = new ULS_FrameMeshCache<MeshKey>();

    private enum Part : byte
    {
        Line,
        Lamp,
        Halo
    }

    private readonly record struct MeshKey(int map, IntVec3 cell, Part part, int shape, Packed bury);

    internal readonly record struct Packed(UInt128 first, UInt128 second)
    {
        internal UInt128 Of(int kind)
        {
            return kind == 0 ? first : second;
        }
    }

    internal readonly struct CellBury
    {
        internal readonly IntVec3 cell;
        internal readonly Packed packed;

        internal CellBury(IntVec3 cell, Packed packed)
        {
            this.cell = cell;
            this.packed = packed;
        }

        internal bool Any => packed != default;

        internal bool AnyScattering
        {
            get
            {
                for (int k = 0; k < ULS_ControllerCover.Kinds.Length; k++)
                {
                    if (ULS_ControllerCover.Kinds[k].scatters && packed.Of(k) != UInt128.Zero)
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }

    static ULS_ControllerCoverGlow()
    {
        if (ULS_ControllerCover.Kinds.Length > 2 ||
            ULS_ControllerCover.FieldSide * ULS_ControllerCover.FieldSide * BuryBits > 128)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_ControllerCoverGlow_BuryPackingOverflow"));
        }
    }

    internal static bool IsEmpty => meshes.IsEmpty;

    internal static void ClearMeshCache()
    {
        meshes.Clear();
    }

    private static readonly float[,] depthScratch =
        new float[ULS_ControllerCover.FieldSide, ULS_ControllerCover.FieldSide];

    internal static CellBury Sample(Map map, IntVec3 cell)
    {
        Span<UInt128> packed = stackalloc UInt128[2];
        packed.Clear();
        int groupId = ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller)
            ? controller.ControllerGroupId
            : int.MinValue;
        for (int k = 0; k < ULS_ControllerCover.Kinds.Length; k++)
        {
            ULS_CoverKind kind = ULS_ControllerCover.Kinds[k];
            if (!kind.Visible)
            {
                continue;
            }

            if (!ULS_ControllerCover.TryFillField(map, cell, kind, ULS_CoverSurface.Ground, groupId, depthScratch) ||
                !ULS_ControllerCover.FieldVisible(depthScratch, inCell: false))
            {
                continue;
            }

            for (int p = 0; p < FieldPoints; p++)
            {
                float bury = SmoothStep(kind.buryStart, kind.buryEnd,
                    depthScratch[p % ULS_ControllerCover.FieldSide, p / ULS_ControllerCover.FieldSide]);
                packed[k] |= (UInt128)(uint)MathF.Round(bury * BuryLevels) << (p * BuryBits);
            }
        }

        return new CellBury(cell, new Packed(packed[0], packed[1]));
    }

    private const int FieldPoints = ULS_ControllerCover.FieldSide * ULS_ControllerCover.FieldSide;

    private static void Unpack(UInt128 packed, float[,] field)
    {
        for (int p = 0; p < FieldPoints; p++)
        {
            uint level = (uint)((packed >> (p * BuryBits)) & BuryLevels);
            field[p % ULS_ControllerCover.FieldSide, p / ULS_ControllerCover.FieldSide] = level / (float)BuryLevels;
        }
    }

    private static float SmoothStep(float from, float to, float value)
    {
        float t = Math.Clamp((value - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    internal static Material HaloMaterial(Color color)
    {
        return MaterialPool.MatFrom(new MaterialRequest(BaseContent.WhiteTex, ShaderDatabase.TransparentPostLight,
            color));
    }

    internal static Mesh LineMesh(Map map, in CellBury bury, ReadOnlySpan<EdgeKind> edges,
        ReadOnlySpan<CornerKind> corners, in ULS_ControllerCoverHeat.Sources heat)
    {
        var key = new MeshKey(map.uniqueID, bury.cell, Part.Line,
            ULS_ControllerFrame.PackShape(edges, corners) | PanelBits(bury.cell, heat), bury.packed);
        if (meshes.TryGet(key, out Mesh mesh))
        {
            return mesh;
        }

        BeginBuild(bury, heat);
        for (int side = 0; side < 4; side++)
        {
            if (edges[side] == EdgeKind.Exposed)
            {
                ULS_ControllerFrame.StripCorners(edges, corners, side, quadVerts, quadUvs);
                AppendSubdividedQuad(bury.cell, Subdiv, LineRows, glowUnder: true);
            }
        }

        return Finish(key, "uls_cover_glow_line");
    }

    internal static Mesh LampMesh(Map map, in CellBury bury, ReadOnlySpan<EdgeKind> edges,
        ReadOnlySpan<CornerKind> corners, in ULS_ControllerCoverHeat.Sources heat)
    {
        var key = new MeshKey(map.uniqueID, bury.cell, Part.Lamp,
            ULS_ControllerFrame.PackShape(edges, corners) | PanelBits(bury.cell, heat), bury.packed);
        if (meshes.TryGet(key, out Mesh mesh))
        {
            return mesh;
        }

        BeginBuild(bury, heat);
        ULS_ControllerFrame.PanelCorners(heat.panelSide, quadVerts, quadUvs);
        AppendSubdividedQuad(bury.cell, LampColumns, 1, glowUnder: false);
        return Finish(key, "uls_cover_glow_lamp");
    }

    internal static Mesh HaloMesh(Map map, in CellBury bury, ReadOnlySpan<EdgeKind> edges,
        ReadOnlySpan<CornerKind> corners, bool bands, in ULS_ControllerCoverHeat.Sources heat)
    {
        IntVec3 cell = bury.cell;
        int panelBits = PanelBits(cell, heat);
        bool lamp = panelBits != 0;
        if (!bury.AnyScattering || (!bands && !lamp))
        {
            return null;
        }

        var key = new MeshKey(map.uniqueID, cell, Part.Halo,
            ULS_ControllerFrame.PackShape(edges, corners) | (bands ? 1 << 16 : 0) | panelBits, bury.packed);
        if (meshes.TryGet(key, out Mesh mesh))
        {
            return mesh;
        }

        BeginBuild(bury, heat);
        IntVec3 panelCell = heat.panelCell;
        int panelSide = heat.panelSide;
        segmentCount = 0;
        if (bands)
        {
            CollectBandSegments(edges, corners);
        }

        hasLamp = lamp;
        if (lamp)
        {
            Vector3 lampOrigin = new Vector3(panelCell.x - cell.x + 0.5f, 0f, panelCell.z - cell.z + 0.5f);
            Vector3 a = ULS_ControllerFrame.PlaceOnStrip(panelSide, ULS_ControllerFrame.LampLineX0,
                ULS_ControllerFrame.LampLineY, lampOrigin);
            Vector3 b = ULS_ControllerFrame.PlaceOnStrip(panelSide, ULS_ControllerFrame.LampLineX1,
                ULS_ControllerFrame.LampLineY, lampOrigin);
            lampSegment = (new Vector2(a.x, a.z), new Vector2(b.x, b.z));
        }

        AppendHaloRect(0f, 1f, 0f, 1f);
        float e = HaloReach;
        if (edges[0] == EdgeKind.Exposed)
        {
            AppendHaloRect(Convex(edges, corners, 3) ? -e : 0f, Convex(edges, corners, 0) ? 1f + e : 1f, 1f, 1f + e);
        }

        if (edges[2] == EdgeKind.Exposed)
        {
            AppendHaloRect(Convex(edges, corners, 2) ? -e : 0f, Convex(edges, corners, 1) ? 1f + e : 1f, -e, 0f);
        }

        if (edges[1] == EdgeKind.Exposed)
        {
            AppendHaloRect(1f, 1f + e, corners[1] == CornerKind.Same ? e : 0f,
                corners[0] == CornerKind.Same ? 1f - e : 1f);
        }

        if (edges[3] == EdgeKind.Exposed)
        {
            AppendHaloRect(-e, 0f, corners[2] == CornerKind.Same ? e : 0f,
                corners[3] == CornerKind.Same ? 1f - e : 1f);
        }

        return Finish(key, "uls_cover_glow_halo");
    }

    internal static void BeginSample(in CellBury bury, in ULS_ControllerCoverHeat.Sources heat)
    {
        BeginBuild(bury, heat);
    }

    internal static float VisibilityAt(float u, float v, bool glowUnder)
    {
        return Visibility(buildCell, u, v, glowUnder);
    }

    internal static float ScatterBuryAt(float u, float v)
    {
        return ScatterBury(u, v);
    }

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> buildVerts = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector2> buildUvs = new List<Vector2>();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> buildColors = new List<Color32>();

    [ULS_ScratchBuffer]
    private static readonly List<int> buildTris = new List<int>();

    private static readonly Vector3[] quadVerts = new Vector3[4];
    private static readonly Vector2[] quadUvs = new Vector2[4];

    private static IntVec3 buildCell;
    private static ULS_ControllerCoverHeat.Sources buildHeat;

    private static readonly float[][,] buryGrids = NewBuryGrids();

    private static float[][,] NewBuryGrids()
    {
        var grids = new float[ULS_ControllerCover.Kinds.Length][,];
        for (int k = 0; k < grids.Length; k++)
        {
            grids[k] = new float[ULS_ControllerCover.FieldSide, ULS_ControllerCover.FieldSide];
        }

        return grids;
    }

    private static int PanelBits(IntVec3 cell, in ULS_ControllerCoverHeat.Sources heat)
    {
        int dx = heat.panelCell.x - cell.x;
        int dz = heat.panelCell.z - cell.z;
        if (heat.panelSide < 0 || Math.Abs(dx) > 1 || Math.Abs(dz) > 1)
        {
            return 0;
        }

        return 1 << 17 | (dx + 1) << 18 | (dz + 1) << 20 | heat.panelSide << 22;
    }

    private static void BeginBuild(in CellBury bury, in ULS_ControllerCoverHeat.Sources heat)
    {
        buildCell = bury.cell;
        buildHeat = heat;
        buildVerts.Clear();
        buildUvs.Clear();
        buildColors.Clear();
        buildTris.Clear();
        for (int k = 0; k < buryGrids.Length; k++)
        {
            Unpack(bury.packed.Of(k), buryGrids[k]);
        }
    }

    private static Mesh Finish(in MeshKey key, string name)
    {
        Mesh mesh = meshes.Rent(name);
        ULS_EngineMeshWriter.Write(mesh, buildVerts, buildTris, colors: buildColors,
            uv: buildUvs.Count > 0 ? buildUvs : null);
        meshes.Add(key, mesh);
        return mesh;
    }

    private static void AppendSubdividedQuad(IntVec3 cell, int columns, int rows, bool glowUnder)
    {
        int baseIndex = buildVerts.Count;
        for (int r = 0; r <= rows; r++)
        {
            float t = r / (float)rows;
            Vector3 startPos = Vector3.Lerp(quadVerts[0], quadVerts[1], t);
            Vector3 endPos = Vector3.Lerp(quadVerts[3], quadVerts[2], t);
            Vector2 startUv = Vector2.Lerp(quadUvs[0], quadUvs[1], t);
            Vector2 endUv = Vector2.Lerp(quadUvs[3], quadUvs[2], t);
            for (int c = 0; c <= columns; c++)
            {
                float s = c / (float)columns;
                Vector3 pos = Vector3.Lerp(startPos, endPos, s);
                buildVerts.Add(pos);
                buildUvs.Add(Vector2.Lerp(startUv, endUv, s));
                buildColors.Add(Alpha(Visibility(cell, pos.x + 0.5f, pos.z + 0.5f, glowUnder)));
            }
        }

        for (int r = 0; r < rows; r++)
        {
            AppendQuadStrip(baseIndex + r * (columns + 1), baseIndex + (r + 1) * (columns + 1), columns);
        }
    }

    private static float Visibility(IntVec3 cell, float u, float v, bool glowUnder)
    {
        float visibility = 1f;
        for (int k = 0; k < buryGrids.Length; k++)
        {
            ULS_CoverKind kind = ULS_ControllerCover.Kinds[k];
            float bury = Melted(kind, ULS_ControllerCover.SampleField(buryGrids[k], u, v), u, v);
            if (!kind.scatters)
            {
                bury = Math.Clamp(bury * (1f + SpeckleAmp * (2f * Noise(cell.x + u, cell.z + v) - 1f)), 0f, 1f);
            }

            visibility = Math.Min(visibility, float.Lerp(1f, glowUnder ? kind.glowUnder : kind.lampUnder, bury));
        }

        return visibility;
    }

    private static float Melted(ULS_CoverKind kind, float bury, float u, float v)
    {
        const float strip = ULS_ControllerFrame.FrameWidth;
        if (!kind.heated || bury <= 0f || u < -strip || u > 1f + strip || v < -strip || v > 1f + strip)
        {
            return bury;
        }

        (float frame, float lamp) = ULS_ControllerCoverHeat.At(buildHeat, buildCell, u, v);
        return bury * ULS_ControllerCoverHeat.CoverKeep(frame, lamp, bury);
    }

    private static float Noise(float x, float z)
    {
        uint h = (uint)(int)MathF.Round(x * 16f) * 0x8DA6B343u ^ (uint)(int)MathF.Round(z * 16f) * 0xD8163841u;
        h ^= h >> 13;
        h *= 0x5BD1E995u;
        h ^= h >> 15;
        return (h & 0xFFFF) / 65535f;
    }

    private static float ScatterBury(float u, float v)
    {
        float bury = 0f;
        for (int k = 0; k < buryGrids.Length; k++)
        {
            if (ULS_ControllerCover.Kinds[k].scatters)
            {
                bury = Math.Max(bury, Melted(ULS_ControllerCover.Kinds[k], ULS_ControllerCover.SampleField(buryGrids[k], u, v),
                    u, v));
            }
        }

        return bury;
    }

    private static readonly (Vector2 a, Vector2 b)[] segments = new (Vector2, Vector2)[16];
    private static int segmentCount;
    private static (Vector2 a, Vector2 b) lampSegment;
    private static bool hasLamp;

    private static readonly Vector3 LocalCenter = new Vector3(0.5f, 0f, 0.5f);

    private static bool Convex(ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners, int c)
    {
        return edges[c] == EdgeKind.Exposed && edges[(c + 1) % 4] == EdgeKind.Exposed &&
               corners[c] == CornerKind.Empty;
    }

    private static void CollectBandSegments(ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners)
    {
        float h = ULS_ControllerFrame.FrameMidline;
        for (int side = 0; side < 4; side++)
        {
            if (edges[side] != EdgeKind.Exposed)
            {
                continue;
            }

            int startCorner = (side + 3) % 4;
            float x0 = Convex(edges, corners, startCorner) ? -h : corners[startCorner] == CornerKind.Same ? h : 0f;
            float x1 = Convex(edges, corners, side) ? 1f + h : corners[side] == CornerKind.Same ? 1f - h : 1f;
            AddSegment(side, x0, h, x1, h);
        }

        for (int c = 0; c < 4; c++)
        {
            int i = c;
            int j = (c + 1) % 4;
            if (corners[c] == CornerKind.Same)
            {
                if (edges[i] == EdgeKind.Exposed)
                {
                    AddSegment(i, 1f - h, h, 1f - h, 1f);
                }

                if (edges[j] == EdgeKind.Exposed)
                {
                    AddSegment(j, h, h, h, 1f);
                }
            }
            else if (corners[c] == CornerKind.Empty && edges[i] == EdgeKind.Linked && edges[j] == EdgeKind.Linked)
            {
                AddSegment(i, 1f + h, h, 1f + h, 1f);
                AddSegment(i, 1f + h, h, 2f, h);
            }
        }
    }

    private static void AddSegment(int side, float x0, float y0, float x1, float y1)
    {
        Vector3 a = ULS_ControllerFrame.PlaceOnStrip(side, x0, y0, LocalCenter);
        Vector3 b = ULS_ControllerFrame.PlaceOnStrip(side, x1, y1, LocalCenter);
        segments[segmentCount++] = (new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Math.Clamp(Vector2.Dot(p - a, ab) / Math.Max(ab.sqrMagnitude, 1e-6f), 0f, 1f);
        return (p - (a + ab * t)).magnitude;
    }

    private static float HaloAlpha(float u, float v)
    {
        float bury = ScatterBury(u, v);
        if (bury <= 0f)
        {
            return 0f;
        }

        var p = new Vector2(u, v);
        float keep = 1f;
        if (segmentCount > 0)
        {
            float distance = float.MaxValue;
            for (int i = 0; i < segmentCount; i++)
            {
                distance = Math.Min(distance, DistanceToSegment(p, segments[i].a, segments[i].b));
            }

            keep *= 1f - HaloPeak * bury * Falloff(distance, float.Lerp(HaloWidthMin, HaloWidthMax, bury));
        }

        if (hasLamp)
        {
            float distance = DistanceToSegment(p, lampSegment.a, lampSegment.b);
            keep *= 1f - LampHaloPeak * bury *
                Falloff(distance, float.Lerp(LampHaloRadiusMin, LampHaloRadiusMax, bury));
        }

        return 1f - keep;
    }

    private static float Falloff(float distance, float width)
    {
        float t = Math.Max(0f, 1f - distance / width);
        return t * t;
    }

    private static void AppendHaloRect(float u0, float u1, float v0, float v1)
    {
        int columns = Math.Max(1, (int)MathF.Ceiling((u1 - u0) * Subdiv - 1e-4f));
        int rows = Math.Max(1, (int)MathF.Ceiling((v1 - v0) * Subdiv - 1e-4f));
        int baseIndex = buildVerts.Count;
        for (int r = 0; r <= rows; r++)
        {
            float v = float.Lerp(v0, v1, r / (float)rows);
            for (int c = 0; c <= columns; c++)
            {
                float u = float.Lerp(u0, u1, c / (float)columns);
                buildVerts.Add(new Vector3(u - 0.5f, 0f, v - 0.5f));
                buildColors.Add(Alpha(HaloAlpha(u, v)));
            }
        }

        for (int r = 0; r < rows; r++)
        {
            AppendQuadStrip(baseIndex + r * (columns + 1), baseIndex + (r + 1) * (columns + 1), columns);
        }
    }

    private static void AppendQuadStrip(int firstRow, int secondRow, int columns)
    {
        for (int i = 0; i < columns; i++)
        {
            int a = firstRow + i;
            int b = secondRow + i;
            buildTris.Add(a);
            buildTris.Add(b);
            buildTris.Add(b + 1);
            buildTris.Add(a);
            buildTris.Add(b + 1);
            buildTris.Add(a + 1);
        }
    }

    private static Color32 Alpha(float alpha)
    {
        return new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue,
            (byte)Math.Clamp((int)MathF.Round(alpha * 255f), 0, 255));
    }
}
