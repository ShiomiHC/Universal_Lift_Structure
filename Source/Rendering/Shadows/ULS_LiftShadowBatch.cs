using System.Runtime.CompilerServices;

namespace Universal_Lift_Structure;

internal static class ULS_LiftShadowBatch
{
    internal enum Layer : byte
    {
        SunShadow,
        NeighborShadow,
        Cracks
    }

    private readonly record struct BatchKey(Layer layer, int count, ulong hash);

    private sealed class Bucket
    {
        internal Layer layer;
        internal Material material;
        internal Matrix4x4 matrix;
        internal string meshName;
        internal bool coverDepth;
        internal float coverBottom;
        internal int anchorRow;
        internal bool anchorAboveView;
        internal readonly List<ULS_ShadowFragment> fragments = new List<ULS_ShadowFragment>();
    }

    private static readonly ULS_FrameMeshCache<BatchKey> meshes = new ULS_FrameMeshCache<BatchKey>();

    [ULS_ScratchBuffer]
    private static readonly List<Bucket> buckets = new List<Bucket>();

    private static int bucketCount;
    private static bool open;

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> mergedVerts = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> mergedColors = new List<Color32>();

    [ULS_ScratchBuffer]
    private static readonly List<int> mergedTris = new List<int>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector2> mergedUvs = new List<Vector2>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> mergedUv2s = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftClipLines> pieceLines = new();

    internal static bool IsOpen => open;

    internal static bool IsEmpty => meshes.IsEmpty;

    internal static void ClearCache()
    {
        meshes.Clear();
    }

    internal static void Begin()
    {
        if (open)
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Visual_ShadowBatch_WindowReentry"));
        }

        open = true;
    }

    internal static void End()
    {
        open = false;
        ResetBuckets();
    }

    internal static void Flush()
    {
        FlushSunShadow();
        FlushNeighborShadow();
        FlushCracks();
        ResetBuckets();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void FlushSunShadow()
    {
        ULS_LiftSunShadowDraw.UploadFrame();
        FlushLayer(Layer.SunShadow);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void FlushNeighborShadow()
    {
        FlushLayer(Layer.NeighborShadow);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void FlushCracks()
    {
        FlushLayer(Layer.Cracks);
    }

    internal static void Add(Layer layer, ULS_ShadowFragment fragment, Matrix4x4 matrix, Material material,
        string meshName)
    {
        if (!open || ULS_MeshDraw.printInto != null)
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Visual_ShadowBatch_AddOutsideWindow"));
        }

        if (fragment == null || fragment.tris.Count == 0 || material == null)
        {
            return;
        }

        bool coverDepth = ULS_CoverDepth.Active;
        float coverBottom = coverDepth ? ULS_CoverDepth.Bottom : 0f;
        bool projected = ULS_DrawCompatHooks.View3DActive?.Invoke() == true;
        int anchorRow = projected ? ULS_MeshDraw.AnchorRow : 0;
        bool aboveView = projected && ULS_MeshDraw.AnchorAboveView;
        for (int i = 0; i < bucketCount; i++)
        {
            Bucket bucket = buckets[i];
            if (bucket.layer == layer && ReferenceEquals(bucket.material, material) &&
                SameMatrix(bucket.matrix, matrix) && bucket.coverDepth == coverDepth &&
                bucket.coverBottom == coverBottom &&
                bucket.anchorRow == anchorRow && bucket.anchorAboveView == aboveView)
            {
                bucket.fragments.Add(fragment);
                return;
            }
        }

        if (bucketCount == buckets.Count)
        {
            buckets.Add(new Bucket());
        }

        Bucket created = buckets[bucketCount++];
        created.layer = layer;
        created.material = material;
        created.matrix = matrix;
        created.meshName = meshName;
        created.coverDepth = coverDepth;
        created.coverBottom = coverBottom;
        created.anchorRow = anchorRow;
        created.anchorAboveView = aboveView;
        created.fragments.Add(fragment);
    }

    private static void FlushLayer(Layer layer)
    {
        for (int i = 0; i < bucketCount; i++)
        {
            Bucket bucket = buckets[i];
            if (bucket.layer == layer && bucket.fragments.Count > 0)
            {
                Submit(bucket, MergedMesh(bucket));
            }
        }
    }

    private static void Submit(Bucket bucket, Mesh mesh)
    {
        using var anchor = new ULS_DrawAnchorScope(new IntVec3(0, 0, bucket.anchorRow));
        using var above = new ULS_AnchorAboveViewScope(bucket.anchorAboveView);
        if (bucket.coverDepth)
        {
            ULS_CoverDepth.Begin(bucket.coverBottom);
        }

        try
        {
            Material material = bucket.material;
            ULS_ClipBuffer clip = ULS_ClipBuffer.None;
            if (bucket.layer == Layer.Cracks)
            {
                material = ULS_InstancedShaders.ClipMaterial(material, ULS_InstancedShaders.Fetch.Pieces);
                if (material == null)
                {
                    return;
                }

                pieceLines.Clear();
                foreach (var fragment in bucket.fragments)
                {
                    pieceLines.AddRange(fragment.pieceLines);
                }

                clip = ULS_ClipBuffer.ForPieces(pieceLines, 0, pieceLines.Count);
            }

            ULS_MeshDraw.Draw(mesh, bucket.matrix, material, clip);
        }
        finally
        {
            if (bucket.coverDepth)
            {
                ULS_CoverDepth.End();
            }
        }
    }

    private static Mesh MergedMesh(Bucket bucket)
    {
        BatchKey key = new BatchKey(bucket.layer, bucket.fragments.Count, Hash(bucket));
        if (meshes.TryGet(key, out Mesh mesh))
        {
            return mesh;
        }

        mergedVerts.Clear();
        mergedColors.Clear();
        mergedTris.Clear();
        mergedUvs.Clear();
        mergedUv2s.Clear();
        int firstPiece = 0;
        foreach (ULS_ShadowFragment fragment in bucket.fragments)
        {
            int start = mergedVerts.Count;
            mergedVerts.AddRange(fragment.verts);
            mergedColors.AddRange(fragment.colors);
            mergedUvs.AddRange(fragment.uvs);
            if (bucket.layer == Layer.Cracks)
            {
                foreach (Vector3 id in fragment.uv2s)
                {
                    mergedUv2s.Add(new Vector3(firstPiece + id.x, 0f, 0f));
                }

                firstPiece += fragment.pieceLines.Count;
            }
            else
            {
                mergedUv2s.AddRange(fragment.uv2s);
            }

            foreach (int index in fragment.tris)
            {
                mergedTris.Add(start + index);
            }
        }

        mesh = meshes.Rent(bucket.meshName);
        ULS_EngineMeshWriter.Write(mesh, mergedVerts, mergedTris, colors: mergedColors, uv: mergedUvs, uv2: mergedUv2s);
        meshes.Add(key, mesh);
        mergedVerts.Clear();
        mergedColors.Clear();
        mergedTris.Clear();
        mergedUvs.Clear();
        mergedUv2s.Clear();
        return mesh;
    }

    private static ulong Hash(Bucket bucket)
    {
        ulong hash = 14695981039346656037UL;
        if (bucket.layer != Layer.Cracks)
        {
            hash = Mix(hash, RuntimeHelpers.GetHashCode(bucket.material));
            for (int i = 0; i < 16; i++)
            {
                hash = Mix(hash, BitConverter.SingleToInt32Bits(bucket.matrix[i]));
            }

            hash = Mix(hash, bucket.coverDepth ? 1 : 0);
            hash = Mix(hash, BitConverter.SingleToInt32Bits(bucket.coverBottom));
            hash = Mix(hash, bucket.anchorRow);
            hash = Mix(hash, bucket.anchorAboveView ? 1 : 0);
        }

        foreach (ULS_ShadowFragment fragment in bucket.fragments)
        {
            hash = Mix(hash, (int)fragment.Stamp);
            hash = Mix(hash, (int)(fragment.Stamp >> 32));
        }

        return hash;
    }

    private static ulong Mix(ulong hash, int value)
    {
        unchecked
        {
            uint bits = (uint)value;
            for (int i = 0; i < 4; i++)
            {
                hash ^= (byte)(bits >> (i * 8));
                hash *= 1099511628211UL;
            }
        }

        return hash;
    }

    private static bool SameMatrix(in Matrix4x4 a, in Matrix4x4 b)
    {
        for (int i = 0; i < 16; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }

    private static void ResetBuckets()
    {
        for (int i = 0; i < bucketCount; i++)
        {
            buckets[i].fragments.Clear();
            buckets[i].material = null;
        }

        bucketCount = 0;
    }
}
