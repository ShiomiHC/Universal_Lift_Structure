using System.Runtime.CompilerServices;

namespace Universal_Lift_Structure;

internal readonly record struct ULS_LiftPart(
    Mesh mesh,
    Matrix4x4 localToCenter,
    Material material,
    int altitudeLevel,
    float southLineRel,
    string meshName = "uls_lift_clip_body",
    Material companion = null);

internal readonly record struct ULS_LiftClipLines(float south, float west, float east, float bandTop)
{
    internal static readonly ULS_LiftClipLines Unbounded = new(float.NegativeInfinity, float.NegativeInfinity,
        float.PositiveInfinity, float.NegativeInfinity);
}

internal static class ULS_LiftMeshKernel
{
    private const float MatrixQuantization = 256f;
    private const float LineQuantization = 4096f;

    internal static bool IsEmpty => kernelMeshCache.IsEmpty && !uvFitMemo.Any() && !facingMemo.Any();

    internal static void Clear()
    {
        kernelMeshCache.Clear();
        uvFitMemo.Clear();
        facingMemo.Clear();
    }

    internal static Mesh Build(in ULS_LiftPart part, float sink, in ULS_LiftClipLines lines)
    {
        Mesh source = part.mesh;
        if (source == null)
        {
            return null;
        }

        ULS_LiftClipLines clip = NormalizeLines(source, part.localToCenter, sink, lines);
        KernelMeshKey key = new KernelMeshKey(
            source.GetInstanceID(),
            source.EngineMesh.Version,
            part.meshName,
            QuantizeMatrix(part.localToCenter),
            QuantizeLine(sink),
            QuantizeLine(clip.south),
            QuantizeLine(clip.west),
            QuantizeLine(clip.east),
            QuantizeLine(clip.bandTop));
        if (kernelMeshCache.TryGet(key, out Mesh cached))
        {
            return cached;
        }

        Mesh mesh = kernelMeshCache.Rent(part.meshName);
        FillMesh(mesh, part, sink, clip, null, null);
        kernelMeshCache.Add(key, mesh);
        return mesh;
    }

    internal static ULS_LiftClipLines NormalizeLines(Mesh source, Matrix4x4 localToCenter, float sink,
        in ULS_LiftClipLines lines)
    {
        Bounds local = source.bounds;
        if (local.size == Vector3.zero)
        {
            return lines;
        }

        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float minZ = float.MaxValue;
        float maxZ = float.MinValue;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = localToCenter.MultiplyPoint3x4(new Vector3(
                (corner & 1) == 0 ? local.min.x : local.max.x,
                (corner & 2) == 0 ? local.min.y : local.max.y,
                (corner & 4) == 0 ? local.min.z : local.max.z));
            minX = Math.Min(minX, point.x);
            maxX = Math.Max(maxX, point.x);
            minZ = Math.Min(minZ, point.z - sink);
            maxZ = Math.Max(maxZ, point.z - sink);
        }

        float south = ULS_WellClip.South.Contains(minZ, maxZ, lines) ? float.NegativeInfinity : lines.south;
        if ((ULS_WellClip.West.Contains(minX, maxX, lines) && ULS_WellClip.East.Contains(minX, maxX, lines)) || ULS_WellClip.North.Contains(minZ, maxZ, lines))
        {
            return new ULS_LiftClipLines(south, float.NegativeInfinity, float.PositiveInfinity,
                float.NegativeInfinity);
        }

        return new ULS_LiftClipLines(south,
            ULS_WellClip.West.Contains(minX, maxX, lines) ? float.NegativeInfinity : lines.west,
            ULS_WellClip.East.Contains(minX, maxX, lines) ? float.PositiveInfinity : lines.east,
            ULS_WellClip.Band.Contains(minZ, maxZ, lines) ? float.PositiveInfinity : lines.bandTop);
    }

    internal static bool Unclipped(Mesh source, Matrix4x4 localToCenter, float sink, in ULS_LiftClipLines lines)
    {
        if (source == null)
        {
            return false;
        }

        ULS_LiftClipLines clip = NormalizeLines(source, localToCenter, sink, lines);
        return float.IsNegativeInfinity(clip.south) && float.IsNegativeInfinity(clip.west) &&
               float.IsPositiveInfinity(clip.east);
    }

    internal static Mesh BuildRect(in ULS_LiftPart part, Rect keep, string meshName)
    {
        Mesh source = part.mesh;
        if (source == null)
        {
            return null;
        }

        KernelMeshKey key = new KernelMeshKey(
            source.GetInstanceID(),
            source.EngineMesh.Version,
            meshName,
            QuantizeMatrix(part.localToCenter),
            QuantizeLine(keep.yMax),
            QuantizeLine(keep.yMin),
            QuantizeLine(keep.xMin),
            QuantizeLine(keep.xMax),
            float.NaN);
        if (kernelMeshCache.TryGet(key, out Mesh cached))
        {
            return cached;
        }

        Mesh mesh = kernelMeshCache.Rent(meshName);
        FillMesh(mesh, part with { meshName = meshName }, 0f, default, null, keep);
        kernelMeshCache.Add(key, mesh);
        return mesh;
    }

    internal static void BuildInto(Mesh target, in ULS_LiftPart part, float sink, in ULS_LiftClipLines lines,
        Vector3? sunCast = null)
    {
        if (target == null)
        {
            return;
        }

        if (part.mesh == null)
        {
            ULS_EngineMeshWriter.WriteEmpty(target);
            return;
        }

        FillMesh(target, part, sink, lines, sunCast, null);
    }

    internal static bool IsFullyTransparent(Material material)
    {
        return material?.mainTexture is Texture2D texture && ULS_TextureOpaqueBounds.IsFullyTransparent(texture);
    }

    internal static bool IsInvisible(in ULS_LiftPart part)
    {
        return IsFullyTransparent(part.material) && (part.companion == null || IsFullyTransparent(part.companion));
    }

    internal static bool MeasureOpaqueRect(in ULS_LiftPart part, out Rect worldRect)
    {
        worldRect = default;
        if (part.mesh == null)
        {
            return false;
        }

        if (part.material is { } material && material.mainTextureScale == Vector2.one &&
            material.mainTextureOffset == Vector2.zero && material.mainTexture is Texture2D texture &&
            ULS_TextureOpaqueBounds.TryGetBounds(texture, out Rect uvRect) &&
            TryFitUvToLocal(part.mesh, out UvAffine fit))
        {
            AccumulateUvRect(part.localToCenter, fit, uvRect, out worldRect);
            return true;
        }

        AccumulateBounds(part.localToCenter, part.mesh.bounds, out worldRect);
        return part.material is { } plain && plain.mainTexture == null;
    }

    private static void FillMesh(Mesh mesh, in ULS_LiftPart part, float sink, in ULS_LiftClipLines lines,
        Vector3? sunCast, Rect? keep)
    {
        Mesh source = part.mesh;
        ULS_EngineMeshReader.Positions(source, sourceVertices);
        ULS_EngineMeshReader.Uv0(source, sourceUv);
        ULS_EngineMeshReader.Colors(source, sourceColors);
        ULS_EngineMeshReader.Normals(source, sourceNormals);
        ULS_EngineMeshReader.Tangents(source, sourceTangents);
        ULS_EngineMeshReader.Triangles(source, sourceTriangles);

        int vertexCount = sourceVertices.Count;
        bool hasUv = sourceUv.Count == vertexCount;
        bool hasColors = sourceColors.Count == vertexCount;
        bool hasNormals = sourceNormals.Count == vertexCount;
        bool hasTangents = sourceTangents.Count == vertexCount;

        placed.Clear();
        for (int i = 0; i < vertexCount; i++)
        {
            Vector3 point = part.localToCenter.MultiplyPoint3x4(sourceVertices[i]);
            point.z -= sink;
            if (sunCast is { } cast && hasColors)
            {
                point += cast * ((Color)sourceColors[i]).a;
            }

            placed.Add(point);
        }

        outVertices.Clear();
        outUv.Clear();
        outColors.Clear();
        outNormals.Clear();
        outTangents.Clear();
        outTriangles.Clear();

        bool share = keep == null && sunCast == null && (hasNormals || FacesAligned(source));
        if (share)
        {
            sharedIndex.Clear();
            for (int i = 0; i < vertexCount; i++)
            {
                sharedIndex.Add(-1);
            }
        }

        for (int i = 0; i + 2 < sourceTriangles.Count; i += 3)
        {
            if (share && Untouched(placed[sourceTriangles[i]], placed[sourceTriangles[i + 1]],
                    placed[sourceTriangles[i + 2]], lines))
            {
                for (int k = 0; k < 3; k++)
                {
                    int index = sourceTriangles[i + k];
                    if (sharedIndex[index] < 0)
                    {
                        sharedIndex[index] = outVertices.Count;
                        AppendVertex(new KernelVertex(
                            placed[index],
                            hasUv ? sourceUv[index] : default,
                            hasColors ? CastBaked(sourceColors[index], false) : default,
                            hasNormals ? sourceNormals[index] : default,
                            hasTangents ? sourceTangents[index] : default));
                    }

                    outTriangles.Add(sharedIndex[index]);
                }

                continue;
            }

            triangle.Clear();
            for (int k = 0; k < 3; k++)
            {
                int index = sourceTriangles[i + k];
                triangle.Add(new KernelVertex(
                    placed[index],
                    hasUv ? sourceUv[index] : default,
                    hasColors ? CastBaked(sourceColors[index], sunCast.HasValue) : default,
                    hasNormals ? sourceNormals[index] : default,
                    hasTangents ? sourceTangents[index] : default));
            }

            if (keep is { } box)
            {
                ULS_HalfPlaneClip.Clip(triangle, clipped, box.yMin, alongX: false, keepGreater: true);
                ULS_HalfPlaneClip.Clip(clipped, lower, box.yMax, alongX: false, keepGreater: false);
                ULS_HalfPlaneClip.Clip(lower, clipped, box.xMin, alongX: true, keepGreater: true);
                ULS_HalfPlaneClip.Clip(clipped, lower, box.xMax, alongX: true, keepGreater: false);
                AppendFan(lower);
                continue;
            }

            for (int region = 0; region < 2; region++)
            {
                var input = triangle;
                for (int step = 0; step < ULS_WellClip.Count(region == 0); step++)
                {
                    var plane = ULS_WellClip.At(region == 0, step);
                    var output = input == clipped ? lower : clipped;
                    ULS_HalfPlaneClip.Clip(input, output, plane.Value(lines), plane.alongX, plane.greater);
                    input = output;
                }
                AppendFan(input);
            }
        }

        ULS_EngineMeshWriter.Rename(mesh, part.meshName);
        ULS_EngineMeshWriter.Write(mesh, outVertices, outTriangles, hasNormals ? outNormals : null,
            recalculateNormals: true, hasTangents ? outTangents : null, hasColors ? outColors : null,
            hasUv ? outUv : null);
    }

    private static bool Untouched(Vector3 a, Vector3 b, Vector3 c, in ULS_LiftClipLines lines)
    {
        for (int region = 0; region < 2; region++)
        {
            bool kept = true;
            for (int step = 0; step < ULS_WellClip.Count(region == 0); step++)
            {
                var plane = ULS_WellClip.At(region == 0, step);
                if (!plane.Contains(a, lines) || !plane.Contains(b, lines) || !plane.Contains(c, lines))
                {
                    kept = false;
                    break;
                }
            }
            if (kept) return true;
        }
        return false;
    }

    private static Color CastBaked(Color color, bool baked)
    {
        if (baked)
        {
            color.a = 0f;
        }

        return color;
    }

    private static KernelVertex LerpVertex(in KernelVertex from, in KernelVertex to, float t)
    {
        Vector3 normal = Vector3.Lerp(from.Normal, to.Normal, t);
        if (normal.sqrMagnitude > 1e-12f)
        {
            normal.Normalize();
        }

        Vector4 tangent = Vector4.Lerp(from.Tangent, to.Tangent, t);
        Vector3 tangentXyz = new Vector3(tangent.x, tangent.y, tangent.z);
        if (tangentXyz.sqrMagnitude > 1e-12f)
        {
            tangentXyz.Normalize();
            tangent = new Vector4(tangentXyz.x, tangentXyz.y, tangentXyz.z, t < 0.5f ? from.Tangent.w : to.Tangent.w);
        }

        return new KernelVertex(Vector3.Lerp(from.Position, to.Position, t),
            Vector2.Lerp(from.Uv, to.Uv, t), Color.Lerp(from.Color, to.Color, t), normal, tangent);
    }

    private static void AppendFan(List<KernelVertex> polygon)
    {
        if (polygon.Count < 3)
        {
            return;
        }

        int start = outVertices.Count;
        for (int i = 0; i < polygon.Count; i++)
        {
            AppendVertex(polygon[i]);
        }

        ULS_HalfPlaneClip.AppendFanTriangles(outTriangles, start, polygon.Count);
    }

    private static void AppendVertex(in KernelVertex vertex)
    {
        outVertices.Add(vertex.Position);
        outUv.Add(vertex.Uv);
        outColors.Add(vertex.Color);
        outNormals.Add(vertex.Normal);
        outTangents.Add(vertex.Tangent);
    }

    private sealed class FacingMemo
    {
        internal long version;
        internal bool aligned;
    }

    private static readonly ConditionalWeakTable<Mesh, FacingMemo> facingMemo =
        new ConditionalWeakTable<Mesh, FacingMemo>();

    private static bool FacesAligned(Mesh mesh)
    {
        long version = mesh.EngineMesh.Version;
        if (facingMemo.TryGetValue(mesh, out FacingMemo memo) && memo.version == version)
        {
            return memo.aligned;
        }

        bool aligned = SolveFacesAligned();
        if (memo == null)
        {
            facingMemo.AddOrUpdate(mesh, new FacingMemo { version = version, aligned = aligned });
        }
        else
        {
            memo.version = version;
            memo.aligned = aligned;
        }

        return aligned;
    }

    private static bool SolveFacesAligned()
    {
        Vector3 first = Vector3.zero;
        for (int i = 0; i + 2 < sourceTriangles.Count; i += 3)
        {
            Vector3 a = sourceVertices[sourceTriangles[i]];
            Vector3 normal = Vector3.Cross(sourceVertices[sourceTriangles[i + 1]] - a,
                sourceVertices[sourceTriangles[i + 2]] - a);
            if (normal.sqrMagnitude < 1e-12f)
            {
                continue;
            }

            normal.Normalize();
            if (first == Vector3.zero)
            {
                first = normal;
            }
            else if (Vector3.Dot(first, normal) < 1f - 1e-5f)
            {
                return false;
            }
        }

        return true;
    }

    private static QuantizedMatrix QuantizeMatrix(Matrix4x4 matrix)
    {
        return new QuantizedMatrix(
            QuantizeMatrixElement(matrix.m00), QuantizeMatrixElement(matrix.m01),
            QuantizeMatrixElement(matrix.m02), QuantizeMatrixElement(matrix.m03),
            QuantizeMatrixElement(matrix.m10), QuantizeMatrixElement(matrix.m11),
            QuantizeMatrixElement(matrix.m12), QuantizeMatrixElement(matrix.m13),
            QuantizeMatrixElement(matrix.m20), QuantizeMatrixElement(matrix.m21),
            QuantizeMatrixElement(matrix.m22), QuantizeMatrixElement(matrix.m23),
            QuantizeMatrixElement(matrix.m30), QuantizeMatrixElement(matrix.m31),
            QuantizeMatrixElement(matrix.m32), QuantizeMatrixElement(matrix.m33));
    }

    private static int QuantizeMatrixElement(float value)
    {
        return (int)MathF.Round(value * MatrixQuantization);
    }

    private static float QuantizeLine(float value)
    {
        return float.IsInfinity(value) ? value : MathF.Round(value * LineQuantization) / LineQuantization;
    }

    private sealed class UvFitMemo
    {
        internal long version;
        internal bool ok;
        internal UvAffine fit;
    }

    private static readonly ConditionalWeakTable<Mesh, UvFitMemo> uvFitMemo =
        new ConditionalWeakTable<Mesh, UvFitMemo>();

    private static bool TryFitUvToLocal(Mesh mesh, out UvAffine fit)
    {
        long version = mesh.EngineMesh.Version;
        if (uvFitMemo.TryGetValue(mesh, out UvFitMemo memo) && memo.version == version)
        {
            fit = memo.fit;
            return memo.ok;
        }

        bool ok = SolveUvToLocal(mesh, out UvAffine solved);
        fit = solved;
        if (memo == null)
        {
            uvFitMemo.AddOrUpdate(mesh, new UvFitMemo { version = version, ok = ok, fit = solved });
        }
        else
        {
            memo.version = version;
            memo.ok = ok;
            memo.fit = solved;
        }

        return ok;
    }

    private static bool SolveUvToLocal(Mesh mesh, out UvAffine fit)
    {
        fit = default;
        ULS_EngineMeshReader.Positions(mesh, fitVertices);
        ULS_EngineMeshReader.Uv0(mesh, fitUv);
        List<Vector3> vertices = fitVertices;
        List<Vector2> uv = fitUv;
        if (vertices.Count < 3 || vertices.Count != uv.Count)
        {
            return false;
        }

        for (int i = 1; i < uv.Count; i++)
        {
            for (int j = i + 1; j < uv.Count; j++)
            {
                float du1 = uv[i].x - uv[0].x;
                float dv1 = uv[i].y - uv[0].y;
                float du2 = uv[j].x - uv[0].x;
                float dv2 = uv[j].y - uv[0].y;
                float det = du1 * dv2 - du2 * dv1;
                if (Math.Abs(det) < 1e-6f)
                {
                    continue;
                }

                float dx1 = vertices[i].x - vertices[0].x;
                float dx2 = vertices[j].x - vertices[0].x;
                float dz1 = vertices[i].z - vertices[0].z;
                float dz2 = vertices[j].z - vertices[0].z;
                float ax = (dx1 * dv2 - dx2 * dv1) / det;
                float bx = (du1 * dx2 - du2 * dx1) / det;
                float az = (dz1 * dv2 - dz2 * dv1) / det;
                float bz = (du1 * dz2 - du2 * dz1) / det;
                fit = new UvAffine(ax, bx, vertices[0].x - ax * uv[0].x - bx * uv[0].y,
                    az, bz, vertices[0].z - az * uv[0].x - bz * uv[0].y);
                return true;
            }
        }

        return false;
    }

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> fitVertices = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector2> fitUv = new List<Vector2>();

    private static void AccumulateUvRect(Matrix4x4 localToCenter, in UvAffine fit, Rect uvRect,
        out Rect worldRect)
    {
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float minZ = float.MaxValue;
        float maxZ = float.MinValue;
        for (int corner = 0; corner < 4; corner++)
        {
            float u = (corner & 1) == 0 ? uvRect.xMin : uvRect.xMax;
            float v = (corner & 2) == 0 ? uvRect.yMin : uvRect.yMax;
            Vector3 local = new Vector3(fit.ax * u + fit.bx * v + fit.cx, 0f,
                fit.az * u + fit.bz * v + fit.cz);
            Vector3 world = localToCenter.MultiplyPoint3x4(local);
            minX = Math.Min(minX, world.x);
            maxX = Math.Max(maxX, world.x);
            minZ = Math.Min(minZ, world.z);
            maxZ = Math.Max(maxZ, world.z);
        }

        worldRect = new Rect(minX, minZ, maxX - minX, maxZ - minZ);
    }

    private static void AccumulateBounds(Matrix4x4 localToCenter, Bounds bounds, out Rect worldRect)
    {
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float minZ = float.MaxValue;
        float maxZ = float.MinValue;
        for (int corner = 0; corner < 4; corner++)
        {
            Vector3 local = new Vector3((corner & 1) == 0 ? bounds.min.x : bounds.max.x, 0f,
                (corner & 2) == 0 ? bounds.min.z : bounds.max.z);
            Vector3 world = localToCenter.MultiplyPoint3x4(local);
            minX = Math.Min(minX, world.x);
            maxX = Math.Max(maxX, world.x);
            minZ = Math.Min(minZ, world.z);
            maxZ = Math.Max(maxZ, world.z);
        }

        worldRect = new Rect(minX, minZ, maxX - minX, maxZ - minZ);
    }

    private static readonly ULS_FrameMeshCache<KernelMeshKey> kernelMeshCache =
        new ULS_FrameMeshCache<KernelMeshKey>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> sourceVertices = new List<Vector3>();
    [ULS_ScratchBuffer]
    private static readonly List<Vector2> sourceUv = new List<Vector2>();
    [ULS_ScratchBuffer]
    private static readonly List<Color32> sourceColors = new List<Color32>();
    [ULS_ScratchBuffer]
    private static readonly List<Vector3> sourceNormals = new List<Vector3>();
    [ULS_ScratchBuffer]
    private static readonly List<Vector4> sourceTangents = new List<Vector4>();

    [ULS_ScratchBuffer]
    private static readonly List<int> sourceTriangles = new List<int>();
    [ULS_ScratchBuffer]
    private static readonly List<Vector3> placed = new List<Vector3>();
    [ULS_ScratchBuffer]
    private static readonly List<Vector3> outVertices = new List<Vector3>();
    [ULS_ScratchBuffer]
    private static readonly List<Vector2> outUv = new List<Vector2>();
    [ULS_ScratchBuffer]
    private static readonly List<Color32> outColors = new List<Color32>();
    [ULS_ScratchBuffer]
    private static readonly List<Vector3> outNormals = new List<Vector3>();
    [ULS_ScratchBuffer]
    private static readonly List<Vector4> outTangents = new List<Vector4>();
    [ULS_ScratchBuffer]
    private static readonly List<int> outTriangles = new List<int>();
    [ULS_ScratchBuffer]
    private static readonly List<int> sharedIndex = new List<int>();
    [ULS_ScratchBuffer]
    private static readonly List<KernelVertex> triangle = new List<KernelVertex>(3);
    [ULS_ScratchBuffer]
    private static readonly List<KernelVertex> clipped = new List<KernelVertex>(8);
    [ULS_ScratchBuffer]
    private static readonly List<KernelVertex> lower = new List<KernelVertex>(8);

    private readonly record struct KernelMeshKey(
        int meshId,
        long meshVersion,
        string meshName,
        QuantizedMatrix localToCenter,
        float sinkOrKeepTop,
        float south,
        float west,
        float east,
        float bandTop);

    private readonly record struct QuantizedMatrix(
        int m00,
        int m01,
        int m02,
        int m03,
        int m10,
        int m11,
        int m12,
        int m13,
        int m20,
        int m21,
        int m22,
        int m23,
        int m30,
        int m31,
        int m32,
        int m33);

    private readonly struct UvAffine
    {
        internal readonly float ax;
        internal readonly float bx;
        internal readonly float cx;
        internal readonly float az;
        internal readonly float bz;
        internal readonly float cz;

        internal UvAffine(float ax, float bx, float cx, float az, float bz, float cz)
        {
            this.ax = ax;
            this.bx = bx;
            this.cx = cx;
            this.az = az;
            this.bz = bz;
            this.cz = cz;
        }
    }

    private readonly struct KernelVertex : IULS_ClipVertex<KernelVertex>
    {
        internal readonly Vector3 Position;
        internal readonly Vector2 Uv;
        internal readonly Color Color;
        internal readonly Vector3 Normal;
        internal readonly Vector4 Tangent;

        internal KernelVertex(Vector3 position, Vector2 uv, Color color, Vector3 normal, Vector4 tangent)
        {
            Position = position;
            Uv = uv;
            Color = color;
            Normal = normal;
            Tangent = tangent;
        }

        public float Along(bool alongX) => alongX ? Position.x : Position.z;

        public static KernelVertex Lerp(in KernelVertex from, in KernelVertex to, float t) => LerpVertex(from, to, t);
    }
}
