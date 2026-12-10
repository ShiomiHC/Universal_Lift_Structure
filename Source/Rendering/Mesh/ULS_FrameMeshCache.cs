using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Universal_Lift_Structure;

internal abstract class ULS_FrameMeshCache
{
    internal const int MaxIdleFrames = 4;

    internal abstract int Count { get; }

    internal abstract int FreeCount { get; }

    internal bool IsEmpty => Count == 0 && FreeCount == 0;
}

internal sealed class ULS_FrameMeshCache<TKey> : ULS_FrameMeshCache where TKey : IEquatable<TKey>
{
    private readonly ULS_FrameAging<TKey, Mesh> aging = new ULS_FrameAging<TKey, Mesh>();

    internal override int Count => aging.Count;

    internal override int FreeCount => aging.FreeCount;

    internal bool TryGet(in TKey key, out Mesh mesh)
    {
        return aging.TryGet(key, out mesh);
    }

    internal Mesh Rent(string name)
    {
        if (!aging.TryPopFree(out Mesh mesh))
        {
            return ULS_EngineMeshWriter.NewMesh(name);
        }

        mesh.name = name;
        return mesh;
    }

    internal void Add(in TKey key, Mesh mesh)
    {
        aging.Add(key, mesh);
    }

    internal void Clear()
    {
        aging.Clear(static mesh => mesh.Dispose());
    }
}

internal sealed class ULS_FrameAging<TKey, TValue> where TKey : IEquatable<TKey> where TValue : class
{
    private struct Entry
    {
        internal TValue Value;
        internal int LastFrame;
    }

    private readonly Dictionary<TKey, Entry> entries = new Dictionary<TKey, Entry>();
    private readonly Stack<TValue> free = new Stack<TValue>();
    private readonly List<TKey> staleScratch = new List<TKey>();
    private int sweptFrame = int.MinValue;

    internal int Count => entries.Count;

    internal int FreeCount => free.Count;

    internal bool TryGet(in TKey key, out TValue value)
    {
        int frame = SweepIfNewFrame();
        ref Entry entry = ref CollectionsMarshal.GetValueRefOrNullRef(entries, key);
        if (Unsafe.IsNullRef(ref entry))
        {
            value = null;
            return false;
        }

        entry.LastFrame = frame;
        value = entry.Value;
        return true;
    }

    internal bool TryPopFree(out TValue value)
    {
        return free.TryPop(out value);
    }

    internal void Add(in TKey key, TValue value)
    {
        entries.Add(key, new Entry { Value = value, LastFrame = SweepIfNewFrame() });
    }

    internal void RemoveWhere(Func<TKey, bool> match)
    {
        staleScratch.Clear();
        foreach (TKey key in entries.Keys)
        {
            if (match(key))
            {
                staleScratch.Add(key);
            }
        }

        foreach (TKey key in staleScratch)
        {
            entries.Remove(key, out Entry entry);
            if (entry.Value != null)
            {
                free.Push(entry.Value);
            }
        }

        staleScratch.Clear();
    }

    internal void Clear(Action<TValue> dispose)
    {
        if (dispose != null)
        {
            foreach (Entry entry in entries.Values)
            {
                if (entry.Value != null)
                {
                    dispose(entry.Value);
                }
            }

            foreach (TValue value in free)
            {
                dispose(value);
            }
        }

        free.Clear();
        entries.Clear();
        sweptFrame = int.MinValue;
    }

    private int SweepIfNewFrame()
    {
        int frame = RealTime.frameCount;
        if (frame == sweptFrame)
        {
            return frame;
        }

        sweptFrame = frame;
        staleScratch.Clear();
        foreach (KeyValuePair<TKey, Entry> pair in entries)
        {
            if (frame - pair.Value.LastFrame > ULS_FrameMeshCache.MaxIdleFrames)
            {
                staleScratch.Add(pair.Key);
            }
        }

        foreach (TKey key in staleScratch)
        {
            entries.Remove(key, out Entry entry);
            if (entry.Value != null)
            {
                free.Push(entry.Value);
            }
        }

        staleScratch.Clear();
        return frame;
    }
}
