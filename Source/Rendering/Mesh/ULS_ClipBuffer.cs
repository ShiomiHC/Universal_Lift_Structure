using System.Runtime.InteropServices;
using Waylith.Rendering;
using Material = UnityEngine.Material;
using Shader = UnityEngine.Shader;

namespace Universal_Lift_Structure;

internal readonly struct ULS_ClipBuffer
{
    internal static ULS_ClipBuffer None => default;
    private readonly int mode;
    private readonly ULS_LiftClipLines single;
    private readonly List<ULS_LiftClipLines> items;
    private readonly int start;
    private readonly int count;
    internal bool Instances => mode == 1 && items != null;
    internal ULS_LiftClipLines this[int index] => items == null ? single : items[start + index];

    internal ULS_ClipBuffer(ULS_LiftClipLines lines)
    {
        mode = 1;
        single = lines;
        count = 1;
    }

    private ULS_ClipBuffer(int mode, List<ULS_LiftClipLines> items, int start, int count)
    {
        ArgumentOutOfRangeException.ThrowIfZero(count);
        this.mode = mode;
        this.items = items;
        this.start = start;
        this.count = count;
    }

    internal static ULS_ClipBuffer ForInstances(List<ULS_LiftClipLines> lines, int start, int count) =>
        new(1, lines, start, count);

    internal static ULS_ClipBuffer ForPieces(List<ULS_LiftClipLines> lines, int start, int count) =>
        new(2, lines, start, count);

    internal InstanceStorageBinding[] Bind(Material material, InstanceStorageBinding[] storage)
    {
        if (mode == 0 && !ULS_InstancedShaders.UsesClipBuffer(material))
        {
            return storage;
        }

        Array.Resize(ref storage, (storage?.Length ?? 0) + 1);
        storage[^1] = Binding();
        return storage;
    }

    internal void BindInstances(Material material, List<InstanceStorageBinding> storage)
    {
        if (mode != 0 || ULS_InstancedShaders.UsesClipBuffer(material))
        {
            storage.Add(Binding());
        }
    }

    private InstanceStorageBinding Binding()
    {
        using var rented = new PooledList<Vector4>(out var data);
        data.Add(new Vector4(mode, 0, 0, 0));
        for (int i = 0; i < count; i++)
        {
            var line = this[i];
            data.Add(new Vector4(Finite(line.south), Finite(line.west), Finite(line.east), Finite(line.bandTop)));
        }
        var buffer = MeshDrawSubmission.RentInstanceDataBuffer();
        int generation = buffer.Write(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(data)), 16, data.Count);
        return new InstanceStorageBinding(Shader.PropertyToID(ULS_InstancedShaders.ClipSlot), buffer, generation);
    }

    private static float Finite(float value) => Math.Clamp(value, -1e20f, 1e20f);
}
