using CornerKind = Universal_Lift_Structure.ULS_ControllerFrame.CornerKind;
using EdgeKind = Universal_Lift_Structure.ULS_ControllerFrame.EdgeKind;

namespace Universal_Lift_Structure;

internal static class ULS_TransitCoverDraw
{
    internal enum Part : byte
    {
        PlatformPlate,

        CoverPlate,

        Strips,

        WallShade,

        ShaftWallShade
    }

    private const float WallShadeWidth = 0.3f;
    private const float WallShadePeak = 0.7f;
    private const int WallShadeLevels = 32;
    private const int WallShadeSubdiv = 8;

    private const int WallBitsNorthSouth = (1 << 0) | (1 << 2);
    private const int WallBitsEastWest = (1 << 1) | (1 << 3);

    private const float WallShadeHalfSpan = 0.5f;

    private const float PlatformHeatReach = 0.5f;
    private const int PlatformHeatLevels = 8;

    private const float WallShadeLift = ULS_ControllerFrame.CoverPlateLift + 0.002f;
    private static readonly Color32 ShadeLit = new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, 0);

    private static readonly ULS_FrameMeshCache<MeshKey> meshes = new ULS_FrameMeshCache<MeshKey>();

    internal const int KeepSteps = ULS_ControllerFrame.CoverCloseSteps;

    internal readonly record struct MeshKey(int map, IntVec3 cell, Part part, int kind, UInt128 depth, int shape,
        int keep, UInt128 ring);

    internal static bool IsEmpty => meshes.IsEmpty;

    internal static void ClearMeshCache()
    {
        meshes.Clear();
    }

    private static readonly float[,] depthScratch =
        new float[ULS_ControllerCover.FieldSide, ULS_ControllerCover.FieldSide];

    private static readonly float[,] pollutionScratch =
        new float[ULS_ControllerCover.FieldSide, ULS_ControllerCover.FieldSide];

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> buildVerts = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> buildUvs = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector2> buildUv2 = new List<Vector2>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> buildMask = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> buildColors = new List<Color32>();

    [ULS_ScratchBuffer]
    private static readonly List<int> buildTris = new List<int>();

    internal static readonly (Mesh mesh, Material material)[] Results =
        new (Mesh, Material)[ULS_ControllerCover.Kinds.Length];

    internal static readonly CoverHandle[] ResultHandles = new CoverHandle[ULS_ControllerCover.Kinds.Length];

    internal readonly struct CoverHandle
    {
        internal readonly MeshKey key;

        internal CoverHandle(MeshKey key)
        {
            this.key = key;
        }
    }

    internal static Mesh Refetch(in CoverHandle handle)
    {
        return meshes.TryGet(handle.key, out Mesh mesh) ? mesh : null;
    }

    internal static int HeatLevel(float heatKeep)
    {
        return (int)MathF.Round(Math.Clamp(heatKeep, 0f, 1f) * PlatformHeatLevels);
    }

    internal static int Collect(Map map, Building_LiftController controller, IntVec3 cell, Part part,
        float heatKeep = 1f, int keepSouth = KeepSteps)
    {
        int heatLevel = HeatLevel(heatKeep);
        Span<EdgeKind> edges = stackalloc EdgeKind[4];
        Span<CornerKind> corners = stackalloc CornerKind[4];
        Span<float> outerStart = stackalloc float[4];
        Span<float> outerEnd = stackalloc float[4];
        bool classified = false;
        int count = 0;
        for (int k = 0; k < ULS_ControllerCover.Kinds.Length; k++)
        {
            ULS_CoverKind kind = ULS_ControllerCover.Kinds[k];
            if (!kind.Visible)
            {
                continue;
            }

            if (!ULS_ControllerCover.TryFillField(map, cell, kind, part switch
                {
                    Part.PlatformPlate => ULS_CoverSurface.Platform,
                    Part.CoverPlate => ULS_CoverSurface.Plate,
                    _ => ULS_CoverSurface.Ground
                }, controller.ControllerGroupId, depthScratch) ||
                !ULS_ControllerCover.FieldVisible(depthScratch, inCell: part != Part.Strips))
            {
                continue;
            }

            if (!classified)
            {
                ULS_ControllerFrame.ClassifyForCover(map, cell, controller.ControllerGroupId, edges, corners,
                    outerStart, outerEnd);
                ULS_ControllerCover.FillPollutionField(map, cell, pollutionScratch);
                classified = true;
            }

            ULS_ControllerCoverHeat.Sources heat = kind.heated
                ? ULS_ControllerCoverHeat.Resolve(map, controller, edges)
                : ULS_ControllerCoverHeat.None;
            int maskLook = part != Part.Strips ? 0 : ULS_ControllerFrame.IsAutoLook(map, controller) ? 2 : 1;
            int shape = PackShape(cell, edges, corners, heat) | heatLevel << 24 | maskLook << 29;
            heat = heat with { scale = heat.scale * heatLevel / PlatformHeatLevels };
            var key = new MeshKey(map.uniqueID, cell, part, k, PackDepth(), shape, keepSouth,
                part == Part.Strips ? PackRing() : UInt128.Zero);
            if (!meshes.TryGet(key, out Mesh mesh))
            {
                mesh = Build(new ULS_ControllerCoverMesh.CellInput(cell, depthScratch, pollutionScratch, heat, edges,
                    outerStart, outerEnd, kind), corners, part, kind.lift, keepSouth, maskLook);
                meshes.Add(key, mesh);
            }

            ResultHandles[count] = new CoverHandle(key);
            Results[count++] = (mesh, kind.material);
        }

        return count;
    }

    internal sealed class CoverPlateClass
    {
        internal readonly EdgeKind[] edges = new EdgeKind[4];
        internal readonly CornerKind[] corners = new CornerKind[4];
        internal readonly float[] outerStart = new float[4];
        internal readonly float[] outerEnd = new float[4];
        internal ULS_ControllerCoverHeat.Sources heat;

        internal bool heatResolved;
    }

    internal static void ClassifyCoverPlate(Map map, Building_LiftController controller, IntVec3 cell,
        CoverPlateClass into)
    {
        ULS_ControllerFrame.ClassifyForCover(map, cell, controller.ControllerGroupId, into.edges, into.corners,
            into.outerStart, into.outerEnd);
        into.heatResolved = false;
    }

    internal static int CollectCoverPlate(Map map, Building_LiftController controller, IntVec3 cell, CoverPlateClass cls,
        int keepSouth)
    {
        int heatLevel = HeatLevel(1f);
        bool pollutionFilled = false;
        int count = 0;
        for (int k = 0; k < ULS_ControllerCover.Kinds.Length; k++)
        {
            ULS_CoverKind kind = ULS_ControllerCover.Kinds[k];
            if (!kind.Visible)
            {
                continue;
            }

            if (!ULS_ControllerCover.TryFillField(map, cell, kind, ULS_CoverSurface.Plate,
                    controller.ControllerGroupId, depthScratch) ||
                !ULS_ControllerCover.FieldVisible(depthScratch, inCell: true))
            {
                continue;
            }

            if (!pollutionFilled)
            {
                ULS_ControllerCover.FillPollutionField(map, cell, pollutionScratch);
                pollutionFilled = true;
            }

            ULS_ControllerCoverHeat.Sources heat = ULS_ControllerCoverHeat.None;
            if (kind.heated)
            {
                if (!cls.heatResolved)
                {
                    cls.heat = ULS_ControllerCoverHeat.Resolve(map, controller, cls.edges);
                    cls.heatResolved = true;
                }

                heat = cls.heat;
            }
            int shape = PackShape(cell, cls.edges, cls.corners, heat) | heatLevel << 24;
            heat = heat with { scale = heat.scale * heatLevel / PlatformHeatLevels };
            var key = new MeshKey(map.uniqueID, cell, Part.CoverPlate, k, PackDepth(), shape, keepSouth,
                UInt128.Zero);
            if (!meshes.TryGet(key, out Mesh mesh))
            {
                mesh = Build(new ULS_ControllerCoverMesh.CellInput(cell, depthScratch, pollutionScratch, heat,
                    cls.edges, cls.outerStart, cls.outerEnd, kind), cls.corners, Part.CoverPlate, kind.lift, keepSouth, 0);
                meshes.Add(key, mesh);
            }

            ResultHandles[count] = new CoverHandle(key);
            Results[count++] = (mesh, kind.material);
        }

        return count;
    }

    private static Mesh Build(in ULS_ControllerCoverMesh.CellInput input, ReadOnlySpan<CornerKind> corners, Part part,
        float kindLift, int keepSouth, int maskLook)
    {
        buildVerts.Clear();
        buildUvs.Clear();
        buildColors.Clear();
        buildTris.Clear();
        buildMask.Clear();
        var sink = new ULS_ControllerCoverMesh.Sink(buildVerts, buildUvs, buildColors, buildTris,
            input.cell.ToVector3Shifted(), maskLook != 0 ? buildMask : null);
        switch (part)
        {
            case Part.PlatformPlate:
                ULS_ControllerCoverMesh.AppendPlate(sink, input, ULS_ControllerFrame.CoverPlateLift + kindLift);
                break;
            case Part.CoverPlate:
                ULS_ControllerCoverMesh.AppendPlate(sink, input, ULS_ControllerFrame.ShaftCoverPlateLift + kindLift,
                    keepSouth / (float)KeepSteps);
                break;
            default:
                ULS_ControllerCoverMesh.AppendStrips(sink, input, ULS_ControllerFrame.ShaftCoverStripLift + kindLift,
                    corners, maskLook);
                break;
        }

        buildUv2.Clear();
        foreach (Vector3 uv in buildUvs)
        {
            buildUv2.Add(new Vector2(uv.x, uv.y));
        }

        Mesh mesh = meshes.Rent("uls_transit_cover");
        ULS_EngineMeshWriter.Write(mesh, buildVerts, buildTris, colors: buildColors, uv: buildUv2,
            uv2: maskLook != 0 ? buildMask : null);
        return mesh;
    }

    internal static float PlatformHeatKeep(float sinkDepth)
    {
        return Math.Clamp(1f - sinkDepth / PlatformHeatReach, 0f, 1f);
    }

    internal static Mesh WallShade(Map map, Building_LiftController controller, IntVec3 cell, float sinkDepth)
    {
        int level = WallShadeLevel(sinkDepth);
        if (level == 0)
        {
            return null;
        }

        int walls = WallShadeMask(map, controller, cell);
        return walls == 0 ? null : WallShadeMesh(map, walls, level);
    }

    internal static Mesh WallShadeMesh(Map map, int walls, int level)
    {
        var key = new MeshKey(map.uniqueID, IntVec3.Invalid, Part.WallShade, level, UInt128.Zero, walls, KeepSteps,
            UInt128.Zero);
        if (meshes.TryGet(key, out Mesh mesh))
        {
            return mesh;
        }

        buildVerts.Clear();
        buildColors.Clear();
        buildTris.Clear();
        AppendWallShade(buildVerts, buildColors, buildTris, Vector3.zero, walls, level);
        mesh = meshes.Rent("uls_platform_wall_shade");
        ULS_EngineMeshWriter.Write(mesh, buildVerts, buildTris, colors: buildColors);
        meshes.Add(key, mesh);
        return mesh;
    }

    internal static int WallShadeLevel(float sinkDepth)
    {
        float occlusion = 1f - WallShadeHalfSpan / MathF.Sqrt(WallShadeHalfSpan * WallShadeHalfSpan + sinkDepth * sinkDepth);
        return (int)MathF.Round(Math.Clamp(occlusion, 0f, 1f) * WallShadeLevels);
    }

    private static float WallShadeFoot(int level)
    {
        return 1f - WallShadePeak * level / WallShadeLevels;
    }

    private const float ShaftWallSinkQuantization = 64f;

    private const int ShaftWallRowsPerCell = 16;

    internal static float ShaftWallBrightness(float depth, int shaftSpan)
    {
        float platform = ULS_LiftClipRenderer.SteppedPlatformBrightness(ULS_LiftClipRenderer.PlatformBrightness(depth, shaftSpan));
        return platform * WallShadeFoot(WallShadeLevel(depth));
    }

    private static byte ShaftWallShadeByte(float depth, int shaftSpan)
    {
        return (byte)MathF.Round(byte.MaxValue * ShaftWallBrightness(depth, shaftSpan));
    }

    internal static Mesh ShaftWallShade(Map map, float sink, float platformDepth, int clipCells,
        int shaftSpan)
    {
        int sinkSteps = (int)MathF.Ceiling(sink * ShaftWallSinkQuantization);
        if (sinkSteps <= 0 || clipCells <= 0)
        {
            return null;
        }

        float height = Math.Min(sinkSteps / ShaftWallSinkQuantization, clipCells);
        bool footAtPlatform = height < clipCells;
        byte foot = footAtPlatform ? ShaftWallShadeByte(platformDepth, shaftSpan) : byte.MinValue;
        var key = new MeshKey(map.uniqueID, IntVec3.Invalid, Part.ShaftWallShade, sinkSteps, foot, shaftSpan,
            clipCells, UInt128.Zero);
        if (meshes.TryGet(key, out Mesh mesh))
        {
            return mesh;
        }

        int rows = Math.Max(1, (int)MathF.Ceiling(height * ShaftWallRowsPerCell));
        buildVerts.Clear();
        buildColors.Clear();
        buildTris.Clear();
        for (int i = 0; i <= rows; i++)
        {
            float drop = height * i / rows;
            byte shade = i == rows && footAtPlatform
                ? foot
                : ShaftWallShadeByte(drop * ULS_LiftClipRenderer.DepthPerSinkCell, shaftSpan);
            var color = new Color32(shade, shade, shade, byte.MaxValue);
            buildVerts.Add(new Vector3(-0.5f, 0f, 0.5f - drop));
            buildVerts.Add(new Vector3(0.5f, 0f, 0.5f - drop));
            buildColors.Add(color);
            buildColors.Add(color);
        }

        for (int i = 0; i < rows; i++)
        {
            int a = i * 2;
            int b = a + 2;
            buildTris.Add(a);
            buildTris.Add(a + 1);
            buildTris.Add(b + 1);
            buildTris.Add(a);
            buildTris.Add(b + 1);
            buildTris.Add(b);
        }

        mesh = meshes.Rent("uls_shaft_wall_shade");
        ULS_EngineMeshWriter.Write(mesh, buildVerts, buildTris, colors: buildColors);
        meshes.Add(key, mesh);
        return mesh;
    }

    internal static int WallShadeMask(Map map, Building_LiftController controller, IntVec3 cell)
    {
        Span<EdgeKind> edges = stackalloc EdgeKind[4];
        Span<CornerKind> corners = stackalloc CornerKind[4];
        Span<float> outerStart = stackalloc float[4];
        Span<float> outerEnd = stackalloc float[4];
        ULS_ControllerFrame.ClassifyForCover(map, cell, controller.ControllerGroupId, edges, corners, outerStart,
            outerEnd);
        return WallMask(edges, corners);
    }

    internal static void AppendWallShade(List<Vector3> verts, List<Color32> colors, List<int> tris, Vector3 origin,
        int walls, int level)
    {
        var dark = (byte)MathF.Round(byte.MaxValue * WallShadeFoot(level));
        var shaded = new Color32(dark, dark, dark, byte.MaxValue);
        int start = verts.Count;
        int columns = (walls & ~WallBitsNorthSouth) == 0 ? 1 : WallShadeSubdiv;
        int rows = (walls & ~WallBitsEastWest) == 0 ? 1 : WallShadeSubdiv;
        int side = columns + 1;
        for (int iz = 0; iz <= rows; iz++)
        {
            for (int ix = 0; ix <= columns; ix++)
            {
                float u = ix / (float)columns;
                float v = iz / (float)rows;
                float t = Math.Max(0f, 1f - WallDistance(u, v, walls) / WallShadeWidth);
                verts.Add(origin + new Vector3(u - 0.5f, WallShadeLift, v - 0.5f));
                colors.Add(Color32.Lerp(ShadeLit, shaded, t * t));
            }
        }

        for (int iz = 0; iz < rows; iz++)
        {
            for (int ix = 0; ix < columns; ix++)
            {
                int a = start + iz * side + ix;
                int b = a + side;
                tris.Add(a);
                tris.Add(b);
                tris.Add(b + 1);
                tris.Add(a);
                tris.Add(b + 1);
                tris.Add(a + 1);
            }
        }
    }

    private static int WallMask(ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners)
    {
        int mask = 0;
        for (int i = 0; i < 4; i++)
        {
            if (edges[i] != EdgeKind.Linked)
            {
                mask |= 1 << i;
            }

            if (edges[i] == EdgeKind.Linked && edges[(i + 1) % 4] == EdgeKind.Linked &&
                corners[i] != CornerKind.Same)
            {
                mask |= 1 << (4 + i);
            }
        }

        return mask;
    }

    private static float WallDistance(float u, float v, int walls)
    {
        float distance = float.MaxValue;
        for (int i = 0; i < 4; i++)
        {
            if ((walls & (1 << i)) != 0)
            {
                distance = Math.Min(distance, i switch { 0 => 1f - v, 1 => 1f - u, 2 => v, _ => u });
            }

            if ((walls & (1 << (4 + i))) != 0)
            {
                (float cu, float cv) = i switch { 0 => (1f, 1f), 1 => (1f, 0f), 2 => (0f, 0f), _ => (0f, 1f) };
                distance = Math.Min(distance, MathF.Sqrt((u - cu) * (u - cu) + (v - cv) * (v - cv)));
            }
        }

        return distance;
    }

    private static UInt128 PackRing()
    {
        UInt128 packed = UInt128.Zero;
        int slot = 0;
        const int last = ULS_ControllerCover.FieldSide - 1;
        for (int i = 0; i <= last; i++)
        {
            for (int j = 0; j <= last; j++)
            {
                if (i == 0 || i == last || j == 0 || j == last)
                {
                    packed |= (UInt128)(uint)MathF.Round(Math.Clamp(depthScratch[i, j], 0f, 1f) * 255f) << (slot * 8);
                    slot++;
                }
            }
        }

        return packed;
    }

    private static UInt128 PackDepth()
    {
        UInt128 packed = UInt128.Zero;
        for (int p = 0; p < 9; p++)
        {
            int x = p % 3 + 1;
            int z = p / 3 + 1;
            packed |= (UInt128)(uint)MathF.Round(Math.Clamp(depthScratch[x, z], 0f, 1f) * 255f) << (p * 8);
            packed |= (UInt128)(uint)MathF.Round(Math.Clamp(pollutionScratch[x, z], 0f, 1f) * 15f) << (72 + p * 4);
        }

        return packed;
    }

    private static int PackShape(IntVec3 cell, ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners,
        in ULS_ControllerCoverHeat.Sources heat)
    {
        int packed = ULS_ControllerFrame.PackShape(edges, corners);
        int dx = heat.panelCell.x - cell.x;
        int dz = heat.panelCell.z - cell.z;
        if (heat.panelSide >= 0 && Math.Abs(dx) <= 1 && Math.Abs(dz) <= 1)
        {
            packed |= 1 << 16 | (dx + 1) << 17 | (dz + 1) << 19 | heat.panelSide << 21;
        }

        return heat.scale >= 1f ? packed | 1 << 23 : packed;
    }
}
