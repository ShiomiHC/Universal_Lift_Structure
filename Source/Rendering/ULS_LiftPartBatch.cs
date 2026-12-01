using System.Runtime.CompilerServices;

namespace Universal_Lift_Structure;

internal sealed class ULS_LiftPartBatch
{
    internal enum Slot : byte
    {
        Plate,
        Cover,
        WallShade,
        ShaftWallShade,
        Body,
        Contact
    }

    private readonly record struct BucketKey(Slot slot, Material material, Material companion, int sortY, float sink,
        int channels, bool coverDepth, float coverBottom, int anchorRow, bool anchorAboveView);

    private sealed class Bucket
    {
        internal BucketKey key;
        internal readonly List<ULS_LiftMergedMesh.Source> sources = new();
        internal readonly List<Matrix4x4> matrices = new();
    }

    [ULS_ScratchBuffer]
    private static readonly ULS_LiftPartBatch window = new();

    [ULS_ScratchBuffer]
    private static readonly ULS_LiftPartBatch immediate = new();
    private static bool open;

    private readonly List<Bucket> buckets = new();
    private readonly Dictionary<BucketKey, int> index = new();
    private int bucketCount;

    internal static bool IsOpen => open;

    internal static void Begin()
    {
        if (open)
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Visual_PartBatch_WindowReentry"));
        }

        open = true;
    }

    internal static void End()
    {
        open = false;
        window.Reset();
    }

    internal static void Flush()
    {
        try
        {
            FlushPlatform();
            FlushStructure();
        }
        finally
        {
            window.Reset();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void FlushPlatform()
    {
        window.SubmitSlots(Slot.Plate, Slot.ShaftWallShade, true);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void FlushStructure()
    {
        window.SubmitSlots(Slot.Body, Slot.Contact, true);
    }

    internal static void Defer(Slot slot, Mesh source, Material material, Material companion, List<Matrix4x4> matrices,
        float sink)
    {
        if (!open || ULS_MeshDraw.printInto != null)
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Visual_PartBatch_AddOutsideWindow"));
        }

        window.Add(slot, source, material, companion, matrices, sink);
    }

    internal static ULS_LiftPartBatch Immediate()
    {
        immediate.Reset();
        return immediate;
    }

    internal void Add(Slot slot, Mesh source, Material material, Material companion, List<Matrix4x4> matrices,
        float sink)
    {
        if (source == null || material == null || matrices.Count == 0)
        {
            return;
        }

        bool sorted = slot is Slot.Plate or Slot.Cover or Slot.Body;
        int channels = ULS_EngineMeshReader.ChannelMask(source);
        bool coverDepth = ULS_CoverDepth.Active;
        float coverBottom = coverDepth ? ULS_CoverDepth.Bottom : 0f;
        bool projected = ULS_DrawCompatHooks.ProjectMatrix != null;
        int anchorRow = projected ? ULS_MeshDraw.AnchorRow : 0;
        bool aboveView = projected && ULS_MeshDraw.AnchorAboveView;
        Vector3 center = source.bounds.center;
        Bucket bucket = null;
        int bucketSortY = 0;
        foreach (Matrix4x4 matrix in matrices)
        {
            int sortY = sorted ? BitConverter.SingleToInt32Bits(matrix.MultiplyPoint3x4(center).y) : 0;
            if (bucket == null || sortY != bucketSortY)
            {
                bucket = BucketFor(new BucketKey(slot, material, companion, sortY, sink, channels, coverDepth,
                    coverBottom, anchorRow, aboveView));
                bucketSortY = sortY;
            }

            int last = bucket.sources.Count - 1;
            if (last >= 0 && ReferenceEquals(bucket.sources[last].mesh, source))
            {
                ULS_LiftMergedMesh.Source run = bucket.sources[last];
                bucket.sources[last] = run with { count = run.count + 1 };
            }
            else
            {
                bucket.sources.Add(new ULS_LiftMergedMesh.Source(source, bucket.matrices.Count, 1));
            }

            bucket.matrices.Add(matrix);
        }
    }

    internal void Submit()
    {
        try
        {
            SubmitSlots(Slot.Plate, Slot.Contact, false);
        }
        finally
        {
            Reset();
        }
    }

    private void SubmitSlots(Slot first, Slot last, bool restore)
    {
        for (Slot slot = first; slot <= last; slot++)
        {
            for (int i = 0; i < bucketCount; i++)
            {
                if (buckets[i].key.slot == slot)
                {
                    Bucket bucket = buckets[i];
                    if (restore)
                    {
                        SubmitBucket(bucket);
                    }
                    else
                    {
                        ULS_LiftMergedMesh.Draw(bucket.sources, bucket.matrices, bucket.key.material,
                            bucket.key.companion, bucket.key.sink);
                    }
                }
            }
        }
    }

    private static void SubmitBucket(Bucket bucket)
    {
        BucketKey key = bucket.key;
        using var anchor = new ULS_DrawAnchorScope(new IntVec3(0, 0, key.anchorRow));
        using var above = new ULS_AnchorAboveViewScope(key.anchorAboveView);
        if (key.coverDepth)
        {
            ULS_CoverDepth.Begin(key.coverBottom);
        }

        try
        {
            ULS_LiftMergedMesh.Draw(bucket.sources, bucket.matrices, key.material, key.companion, key.sink);
        }
        finally
        {
            if (key.coverDepth)
            {
                ULS_CoverDepth.End();
            }
        }
    }

    private Bucket BucketFor(in BucketKey key)
    {
        if (index.TryGetValue(key, out int i))
        {
            return buckets[i];
        }

        if (bucketCount == buckets.Count)
        {
            buckets.Add(new Bucket());
        }

        Bucket bucket = buckets[bucketCount];
        bucket.key = key;
        index.Add(key, bucketCount++);
        return bucket;
    }

    private void Reset()
    {
        for (int i = 0; i < bucketCount; i++)
        {
            buckets[i].sources.Clear();
            buckets[i].matrices.Clear();
            buckets[i].key = default;
        }

        index.Clear();
        bucketCount = 0;
    }
}
