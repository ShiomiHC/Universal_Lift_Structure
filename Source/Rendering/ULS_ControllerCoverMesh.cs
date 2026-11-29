namespace Universal_Lift_Structure;

internal static class ULS_ControllerCoverMesh
{
    private const int Subdiv = 8;
    private const int Side = Subdiv + 1;
    private const int StripSubdiv = 8;

    internal readonly struct Sink
    {
        internal readonly List<Vector3> verts;
        internal readonly List<Vector3> uvs;
        internal readonly List<Color32> colors;
        internal readonly List<int> tris;
        internal readonly Vector3 origin;

        internal readonly List<Vector3> mask;

        internal Sink(List<Vector3> verts, List<Vector3> uvs, List<Color32> colors, List<int> tris, Vector3 origin,
            List<Vector3> mask = null)
        {
            this.mask = mask;
            this.verts = verts;
            this.uvs = uvs;
            this.colors = colors;
            this.tris = tris;
            this.origin = origin;
        }

        internal static Sink Of(LayerSubMesh subMesh)
        {
            return new Sink(subMesh.verts, subMesh.uvs, subMesh.colors, subMesh.tris, Vector3.zero,
                subMesh.uvsChannelTwo);
        }
    }

    internal readonly ref struct CellInput
    {
        internal readonly IntVec3 cell;
        internal readonly float[,] depth;
        internal readonly float[,] pollution;
        internal readonly ULS_ControllerCoverHeat.Sources heat;
        internal readonly ReadOnlySpan<ULS_ControllerFrame.EdgeKind> edges;
        internal readonly ReadOnlySpan<float> outerStart;
        internal readonly ReadOnlySpan<float> outerEnd;

        internal CellInput(IntVec3 cell, float[,] depth, float[,] pollution, in ULS_ControllerCoverHeat.Sources heat,
            ReadOnlySpan<ULS_ControllerFrame.EdgeKind> edges, ReadOnlySpan<float> outerStart,
            ReadOnlySpan<float> outerEnd)
        {
            this.cell = cell;
            this.depth = depth;
            this.pollution = pollution;
            this.heat = heat;
            this.edges = edges;
            this.outerStart = outerStart;
            this.outerEnd = outerEnd;
        }
    }

    internal static void AppendPlate(in Sink sink, in CellInput input, float lift, float keptSouth01 = 1f)
    {
        int baseIndex = sink.verts.Count;
        IntVec3 cell = input.cell;

        int lastRow = Math.Max((int)MathF.Ceiling(keptSouth01 * Subdiv), 1);
        int rows = lastRow + 1;
        for (int r = 0; r < rows; r++)
        {
            float v = r == lastRow ? keptSouth01 : r / (float)Subdiv;
            for (int ix = 0; ix < Side; ix++)
            {
                AddVertex(sink, input, new Vector3(cell.x + ix / (float)Subdiv, lift, cell.z + v));
            }
        }

        for (int r = 0; r < rows - 1; r++)
        {
            AddQuadStrip(sink, baseIndex + r * Side, baseIndex + (r + 1) * Side, Subdiv);
        }
    }

    internal static void AppendStrips(in Sink sink, in CellInput input, float lift,
        ReadOnlySpan<ULS_ControllerFrame.CornerKind> corners = default, int maskLook = 0)
    {
        Vector3 center = input.cell.ToVector3Shifted();
        center.y = lift;
        for (int side = 0; side < 4; side++)
        {
            if (input.edges[side] != ULS_ControllerFrame.EdgeKind.Exposed)
            {
                continue;
            }

            int row = maskLook == 0 ? 0 : ULS_ControllerFrame.StripRowOf(input.edges, corners, side);
            int inner = sink.verts.Count;
            for (int i = 0; i <= StripSubdiv; i++)
            {
                float x = i / (float)StripSubdiv;
                AddVertex(sink, input, ULS_ControllerFrame.PlaceOnStrip(side, x, 0f, center),
                    StripMask(maskLook, row, x, 0f));
            }

            int outer = sink.verts.Count;
            for (int i = 0; i <= StripSubdiv; i++)
            {
                float x = float.Lerp(input.outerStart[side], input.outerEnd[side], i / (float)StripSubdiv);
                AddVertex(sink, input,
                    ULS_ControllerFrame.PlaceOnStrip(side, x, ULS_ControllerFrame.FrameWidth, center),
                    StripMask(maskLook, row, x, ULS_ControllerFrame.FrameWidth));
            }

            AddQuadStrip(sink, inner, outer, StripSubdiv);
        }
    }

    internal static void AppendTriangle(in Sink sink, in CellInput input, Vector3 a, Vector3 b, Vector3 c)
    {
        if ((b.z - a.z) * (c.x - a.x) - (b.x - a.x) * (c.z - a.z) < 0f)
        {
            (b, c) = (c, b);
        }

        const float step = 1f / Subdiv;
        Span<Vector3> triangle = stackalloc Vector3[3] { a, b, c };
        Span<Vector3> column = stackalloc Vector3[ClipCapacity];
        Span<Vector3> piece = stackalloc Vector3[ClipCapacity];
        Span<Vector3> swap = stackalloc Vector3[ClipCapacity];
        float originX = input.cell.x;
        float originZ = input.cell.z;
        int firstX = (int)MathF.Floor((Math.Min(a.x, Math.Min(b.x, c.x)) - originX) / step);
        int lastX = (int)MathF.Ceiling((Math.Max(a.x, Math.Max(b.x, c.x)) - originX) / step) - 1;
        for (int ix = firstX; ix <= lastX; ix++)
        {
            int n = Clip(triangle, 3, swap, alongX: true, originX + ix * step, keepAbove: true);
            n = Clip(swap, n, column, alongX: true, originX + (ix + 1) * step, keepAbove: false);
            if (n < 3)
            {
                continue;
            }

            float minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                minZ = Math.Min(minZ, column[i].z);
                maxZ = Math.Max(maxZ, column[i].z);
            }

            int firstZ = (int)MathF.Floor((minZ - originZ) / step);
            int lastZ = (int)MathF.Ceiling((maxZ - originZ) / step) - 1;
            for (int iz = firstZ; iz <= lastZ; iz++)
            {
                int m = Clip(column, n, swap, alongX: false, originZ + iz * step, keepAbove: true);
                m = Clip(swap, m, piece, alongX: false, originZ + (iz + 1) * step, keepAbove: false);
                if (m < 3)
                {
                    continue;
                }

                int first = sink.verts.Count;
                for (int i = 0; i < m; i++)
                {
                    AddVertex(sink, input, piece[i]);
                }

                for (int i = 1; i + 1 < m; i++)
                {
                    sink.tris.Add(first);
                    sink.tris.Add(first + i);
                    sink.tris.Add(first + i + 1);
                }
            }
        }
    }

    private const int ClipCapacity = 8;

    private static int Clip(ReadOnlySpan<Vector3> source, int count, Span<Vector3> result, bool alongX, float bound,
        bool keepAbove)
    {
        int n = 0;
        for (int i = 0; i < count; i++)
        {
            Vector3 current = source[i];
            Vector3 next = source[(i + 1) % count];
            float currentAt = alongX ? current.x : current.z;
            float nextAt = alongX ? next.x : next.z;
            bool currentIn = keepAbove ? currentAt >= bound : currentAt <= bound;
            bool nextIn = keepAbove ? nextAt >= bound : nextAt <= bound;
            if (currentIn)
            {
                result[n++] = current;
            }

            if (currentIn != nextIn)
            {
                result[n++] = Vector3.Lerp(current, next, (bound - currentAt) / (nextAt - currentAt));
            }
        }

        return n;
    }

    private static Vector3 StripMask(int maskLook, int row, float x, float y)
    {
        if (maskLook == 0)
        {
            return default;
        }

        Vector2 uv = ULS_ControllerFrame.StripUv(row, x, y);
        return new Vector3(uv.x, uv.y, maskLook);
    }

    private static void AddVertex(in Sink sink, in CellInput input, Vector3 pos, Vector3 mask = default)
    {
        sink.mask?.Add(mask);
        float u = pos.x - input.cell.x;
        float v = pos.z - input.cell.z;
        (float frame, float lamp) = ULS_ControllerCoverHeat.At(input.heat, input.cell, u, v);
        sink.verts.Add(pos - sink.origin);
        sink.uvs.Add(new Vector3(pos.x, pos.z, 0f));
        sink.colors.Add(new Color32(ToByte(ULS_ControllerCover.SampleField(input.pollution, u, v)), ToByte(frame),
            ToByte(lamp), ToByte(ULS_ControllerCover.SampleField(input.depth, u, v))));
    }

    private static void AddQuadStrip(in Sink sink, int firstRow, int secondRow, int columns)
    {
        for (int i = 0; i < columns; i++)
        {
            int a = firstRow + i;
            int b = secondRow + i;
            sink.tris.Add(a);
            sink.tris.Add(b);
            sink.tris.Add(b + 1);
            sink.tris.Add(a);
            sink.tris.Add(b + 1);
            sink.tris.Add(a + 1);
        }
    }

    private static byte ToByte(float value)
    {
        return (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);
    }
}
