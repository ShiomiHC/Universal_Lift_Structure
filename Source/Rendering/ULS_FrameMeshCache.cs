using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Universal_Lift_Structure;

internal abstract class ULS_FrameMeshCache
{
    internal const int MaxIdleFrames = 4;

    internal abstract int Count { get; }

    internal abstract int FreeCount { get; }

    internal abstract void CollectMeshes(List<Mesh> into);

    internal bool IsEmpty => Count == 0 && FreeCount == 0;
}

internal sealed class ULS_FrameMeshCache<TKey> : ULS_FrameMeshCache where TKey : IEquatable<TKey>
{
    private struct Entry
    {
        internal Mesh Mesh;
        internal int LastFrame;
    }

    private readonly Dictionary<TKey, Entry> entries = new Dictionary<TKey, Entry>();
    private readonly Stack<Mesh> free = new Stack<Mesh>();
    private readonly List<TKey> staleScratch = new List<TKey>();
    private int sweptFrame = int.MinValue;

    internal override int Count => entries.Count;

    internal override int FreeCount => free.Count;

    internal bool TryGet(in TKey key, out Mesh mesh)
    {
        int frame = SweepIfNewFrame();
        ref Entry entry = ref CollectionsMarshal.GetValueRefOrNullRef(entries, key);
        if (Unsafe.IsNullRef(ref entry))
        {
            mesh = null;
            return false;
        }

        entry.LastFrame = frame;
        mesh = entry.Mesh;
        return true;
    }

    internal Mesh Rent(string name)
    {
        if (free.Count == 0)
        {
            return ULS_EngineMeshWriter.NewMesh(name);
        }

        Mesh mesh = free.Pop();
        mesh.name = name;
        return mesh;
    }

    private void Return(Mesh mesh)
    {
        if (mesh != null)
        {
            free.Push(mesh);
        }
    }

    internal void Add(in TKey key, Mesh mesh)
    {
        entries.Add(key, new Entry { Mesh = mesh, LastFrame = SweepIfNewFrame() });
    }

    internal override void CollectMeshes(List<Mesh> into)
    {
        foreach (Entry entry in entries.Values)
        {
            if (entry.Mesh != null)
            {
                into.Add(entry.Mesh);
            }
        }

        into.AddRange(free);
    }

    internal void Clear()
    {
        foreach (Entry entry in entries.Values)
        {
            entry.Mesh?.Dispose();
        }

        while (free.Count > 0)
        {
            free.Pop().Dispose();
        }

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
            if (frame - pair.Value.LastFrame > MaxIdleFrames)
            {
                staleScratch.Add(pair.Key);
            }
        }

        foreach (TKey key in staleScratch)
        {
            entries.Remove(key, out Entry entry);
            Return(entry.Mesh);
        }

        return frame;
    }
}
