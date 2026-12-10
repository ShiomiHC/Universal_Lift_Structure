namespace Universal_Lift_Structure;

internal sealed class ULS_SectionShadowTriangles
{
    internal enum Kind
    {
        SunShadow,

        SoftShadow,
    }

    private const float SoftShadowAltitudeTolerance = 1e-3f;

    private const float RowStartMargin = 1e-3f;

    private readonly Kind kind;
    internal readonly List<Vector2> points = new List<Vector2>();
    internal readonly List<byte> reds = new List<byte>();
    private readonly List<float> minX = new List<float>();
    private readonly List<float> maxX = new List<float>();
    private readonly List<float> minZ = new List<float>();
    private readonly List<float> maxZ = new List<float>();
    private readonly List<List<(float minX, int index)>> rows = new List<List<(float minX, int index)>>();

    private readonly List<float> rowMaxSpanX = new List<float>();
    private int rowCount;
    private int baseRow;
    private float maxSpanZ;
    private int revision = -1;
    private Vector2 cast;

    private int generation;

    internal ULS_SectionShadowTriangles(Kind kind)
    {
        this.kind = kind;
    }

    internal int TriangleCount => minZ.Count;

    internal int Generation => generation;

    internal bool Matches(int currentRevision, Vector2 currentCast) =>
        revision == currentRevision && cast == currentCast;

    internal void Fill(SectionLayer layer, Vector2 newCast, int newRevision)
    {
        generation = unchecked(generation + 1);
        revision = newRevision;
        cast = newCast;
        points.Clear();
        reds.Clear();
        minX.Clear();
        maxX.Clear();
        minZ.Clear();
        maxZ.Clear();
        maxSpanZ = 0f;
        Material material = kind == Kind.SunShadow ? MatBases.SunShadow : MatBases.SunShadowFade;
        float softY = ULS_ControllerFrame.SoftShadowAltitude;
        int lowRow = int.MaxValue, highRow = int.MinValue;
        foreach (LayerSubMesh subMesh in layer.subMeshes)
        {
            if (subMesh.material != material || subMesh.disabled)
            {
                continue;
            }

            List<Vector3> verts = subMesh.verts;
            List<Color32> colors = subMesh.colors;
            List<int> tris = subMesh.tris;
            for (int t = 0; t + 2 < tris.Count; t += 3)
            {
                if (kind == Kind.SoftShadow && Math.Abs(verts[tris[t]].y - softY) > SoftShadowAltitudeTolerance)
                {
                    continue;
                }

                float pMinX = float.PositiveInfinity, pMaxX = float.NegativeInfinity;
                float pMinZ = float.PositiveInfinity, pMaxZ = float.NegativeInfinity;
                for (int k = 0; k < 3; k++)
                {
                    int index = tris[t + k];
                    Vector3 vertex = verts[index];
                    Color32 color = colors[index];
                    Vector2 point = new Vector2(vertex.x, vertex.z) + newCast * (color.a / 255f);
                    points.Add(point);
                    if (kind == Kind.SoftShadow)
                    {
                        reds.Add(color.r);
                    }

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
            rows.Add(new List<(float minX, int index)>());
        }

        while (rowMaxSpanX.Count < rowCount)
        {
            rowMaxSpanX.Add(0f);
        }

        for (int i = 0; i < minZ.Count; i++)
        {
            rows[(int)MathF.Floor(minZ[i]) - baseRow].Add((minX[i], i));
        }

        for (int r = 0; r < rowCount; r++)
        {
            List<(float minX, int index)> row = rows[r];
            row.Sort();
            float span = 0f;
            foreach ((float _, int index) in row)
            {
                span = Math.Max(span, maxX[index] - minX[index]);
            }

            rowMaxSpanX[r] = span;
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
            List<(float minX, int index)> row = rows[r];
            float from = lowX - rowMaxSpanX[r] - RowStartMargin;
            int lo = 0, hi = row.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (row[mid].minX < from)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }

            for (int j = lo; j < row.Count; j++)
            {
                int i = row[j].index;
                if (minX[i] > highX)
                {
                    break;
                }

                if (maxX[i] < lowX || maxZ[i] < lowZ || minZ[i] > highZ)
                {
                    continue;
                }

                selected.Add(i);
            }
        }

        selected.Sort();
    }
}
