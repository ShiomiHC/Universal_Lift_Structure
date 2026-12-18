using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Universal_Lift_Structure;

internal sealed class ULS_LiftPartBatch
{
    internal enum Slot : byte
    {
        Plate,
        Cover,
        WallShade,
        ShaftWallShade,
        CoverRib,
        CoverPlate,
        CoverPlateSeam,
        CoverPlateCover,
        Body,
        Contact
    }

    private readonly record struct BucketKey(Slot slot, Material material, Material companion, int sortY, float sink,
        bool shaderClip, int channels, bool coverDepth, float coverBottom, int anchorRow, bool anchorAboveView);

    private readonly struct Call
    {
        internal readonly Slot slot;
        internal readonly Mesh source;
        internal readonly long version;
        internal readonly Material material;
        internal readonly Material companion;
        internal readonly float sink;
        internal readonly ULS_LiftClipLines? lines;
        internal readonly bool projected;
        internal readonly int channels;
        internal readonly bool coverDepth;
        internal readonly float coverBottom;
        internal readonly int anchorRow;
        internal readonly bool anchorAboveView;
        internal readonly int start;
        internal readonly int count;

        internal Call(Slot slot, Mesh source, Material material, Material companion, float sink, int start, int count,
            ULS_LiftClipLines? lines)
        {
            this.slot = slot;
            this.source = source;
            version = source.EngineMesh.Version;
            this.material = material;
            this.companion = companion;
            this.sink = sink;
            this.lines = lines;
            channels = ULS_EngineMeshReader.ChannelMask(source);
            coverDepth = ULS_CoverDepth.Active;
            coverBottom = coverDepth ? ULS_CoverDepth.Bottom : 0f;
            projected = ULS_DrawCompatHooks.View3DActive?.Invoke() == true;
            anchorRow = projected ? ULS_MeshDraw.AnchorRow : 0;
            anchorAboveView = projected && ULS_MeshDraw.AnchorAboveView;
            this.start = start;
            this.count = count;
        }

        internal bool SameAs(in Call other)
        {
            return slot == other.slot && ReferenceEquals(source, other.source) && version == other.version &&
                   ReferenceEquals(material, other.material) && ReferenceEquals(companion, other.companion) &&
                   lines == other.lines && projected == other.projected &&
                   sink == other.sink && channels == other.channels && coverDepth == other.coverDepth &&
                   coverBottom == other.coverBottom && anchorRow == other.anchorRow &&
                   anchorAboveView == other.anchorAboveView && count == other.count;
        }
    }

    private sealed class Bucket
    {
        internal BucketKey key;
        internal readonly List<ULS_LiftMergedMesh.Source> sources = new();
        internal readonly List<Matrix4x4> matrices = new();
        internal readonly List<ULS_LiftClipLines> lines = new();
    }

    private static readonly ULS_LiftPartBatch window = new();

    [ULS_ScratchBuffer]
    private static readonly ULS_LiftPartBatch immediate = new();
    private static bool open;

    private readonly List<Bucket> buckets = new();
    private readonly Dictionary<BucketKey, int> index = new();
    private int bucketCount;

    private List<Call> calls = new();
    private List<Matrix4x4> callMatrices = new();
    private List<Call> lastCalls = new();
    private List<Matrix4x4> lastCallMatrices = new();

    private bool sameAsLast = true;

    private bool bucketsFromLast;

    internal static bool IsOpen => open;

    internal static bool IsEmpty => window.lastCalls.Count == 0 && window.bucketCount == 0;

    internal static void ClearCache()
    {
        window.lastCalls.Clear();
        window.lastCallMatrices.Clear();
        window.ResetBuckets();
        window.bucketsFromLast = false;
        window.sameAsLast = false;
    }

    internal static void Begin()
    {
        if (open)
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Visual_PartBatch_WindowReentry"));
        }

        open = true;
        window.calls.Clear();
        window.callMatrices.Clear();
        window.sameAsLast = true;
    }

    internal static void End()
    {
        open = false;
        window.calls.Clear();
        window.callMatrices.Clear();
    }

    internal static void Flush()
    {
        bool reuse = window.sameAsLast && window.calls.Count == window.lastCalls.Count && window.bucketsFromLast;
        if (!reuse)
        {
            window.ResetBuckets();
            window.bucketsFromLast = false;
        }

        try
        {
            FlushPlatform(reuse);
            FlushStructure(reuse);
            window.bucketsFromLast = true;
        }
        finally
        {
            (window.calls, window.lastCalls) = (window.lastCalls, window.calls);
            (window.callMatrices, window.lastCallMatrices) = (window.lastCallMatrices, window.callMatrices);
            window.calls.Clear();
            window.callMatrices.Clear();
            window.sameAsLast = true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void FlushPlatform(bool reuse)
    {
        if (!reuse)
        {
            window.Replay(Slot.Plate, Slot.CoverPlateCover);
        }

        window.SubmitSlots(Slot.Plate, Slot.CoverPlateCover, true);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void FlushStructure(bool reuse)
    {
        if (!reuse)
        {
            window.Replay(Slot.Body, Slot.Contact);
        }

        window.SubmitSlots(Slot.Body, Slot.Contact, true);
    }

    internal static void Defer(Slot slot, Mesh source, Material material, Material companion, List<Matrix4x4> matrices,
        float sink, ULS_LiftClipLines? lines)
    {
        if (!open || ULS_MeshDraw.printInto != null)
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Visual_PartBatch_AddOutsideWindow"));
        }

        window.Record(slot, source, material, companion, matrices, sink, lines);
    }

    internal static ULS_LiftPartBatch Immediate()
    {
        immediate.ResetBuckets();
        return immediate;
    }

    internal void Add(Slot slot, Mesh source, Material material, Material companion, List<Matrix4x4> matrices,
        float sink, ULS_LiftClipLines? lines)
    {
        if (source == null || material == null || matrices.Count == 0)
        {
            return;
        }

        AddCore(new Call(slot, source, material, companion, sink, 0, matrices.Count, lines), CollectionsMarshal.AsSpan(matrices));
    }

    internal void Submit()
    {
        try
        {
            SubmitSlots(Slot.Plate, Slot.Contact, false);
        }
        finally
        {
            ResetBuckets();
        }
    }

    private void Record(Slot slot, Mesh source, Material material, Material companion, List<Matrix4x4> matrices,
        float sink, ULS_LiftClipLines? lines)
    {
        if (source == null || material == null || matrices.Count == 0)
        {
            return;
        }

        var call = new Call(slot, source, material, companion, sink, callMatrices.Count, matrices.Count, lines);
        int at = calls.Count;
        calls.Add(call);
        callMatrices.AddRange(matrices);
        if (!sameAsLast)
        {
            return;
        }

        if (at >= lastCalls.Count)
        {
            sameAsLast = false;
            return;
        }

        Call last = lastCalls[at];
        sameAsLast = call.SameAs(last) && call.start == last.start &&
                     MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(callMatrices).Slice(call.start, call.count))
                         .SequenceEqual(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(lastCallMatrices)
                             .Slice(last.start, last.count)));
    }

    private void Replay(Slot first, Slot last)
    {
        foreach (Call call in CollectionsMarshal.AsSpan(calls))
        {
            if (call.slot >= first && call.slot <= last)
            {
                AddCore(call, CollectionsMarshal.AsSpan(callMatrices).Slice(call.start, call.count));
            }
        }
    }

    private void AddCore(in Call call, ReadOnlySpan<Matrix4x4> matrices)
    {
        bool sorted = call.slot is Slot.Plate or Slot.Cover or Slot.CoverRib or Slot.CoverPlate
            or Slot.CoverPlateSeam or Slot.CoverPlateCover or Slot.Body;
        Vector3 center = call.source.bounds.center;
        Bucket bucket = null;
        int bucketSortY = 0;
        foreach (Matrix4x4 matrix in matrices)
        {
            int sortY = sorted ? BitConverter.SingleToInt32Bits(matrix.MultiplyPoint3x4(center).y) : 0;
            if (bucket == null || sortY != bucketSortY)
            {
                bucket = BucketFor(new BucketKey(call.slot, call.material, call.companion, sortY,
                    call.lines.HasValue ? 0f : call.sink, call.lines.HasValue, call.channels, call.coverDepth,
                    call.coverBottom, call.anchorRow, call.anchorAboveView));
                bucketSortY = sortY;
            }

            int last = bucket.sources.Count - 1;
            if (last >= 0 && ReferenceEquals(bucket.sources[last].mesh, call.source))
            {
                ULS_LiftMergedMesh.Source run = bucket.sources[last];
                bucket.sources[last] = run with { count = run.count + 1 };
            }
            else
            {
                bucket.sources.Add(new ULS_LiftMergedMesh.Source(call.source, bucket.matrices.Count, 1));
            }

            if (call.lines is { } lines)
            {
                bucket.lines.Add(new ULS_LiftClipLines(lines.south + matrix.m23, lines.west + matrix.m03,
                    lines.east + matrix.m03, lines.bandTop + matrix.m23));
                bucket.matrices.Add(ULS_MeshDraw.Sunk(matrix, call.sink));
            }
            else
            {
                bucket.matrices.Add(matrix);
            }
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
                            bucket.key.companion, bucket.key.sink, bucket.lines);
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
            ULS_LiftMergedMesh.Draw(bucket.sources, bucket.matrices, key.material, key.companion, key.sink, bucket.lines);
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

    private void ResetBuckets()
    {
        for (int i = 0; i < bucketCount; i++)
        {
            buckets[i].sources.Clear();
            buckets[i].matrices.Clear();
            buckets[i].lines.Clear();
            buckets[i].key = default;
        }

        index.Clear();
        bucketCount = 0;
    }
}
