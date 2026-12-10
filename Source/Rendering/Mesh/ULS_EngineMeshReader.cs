using System.Runtime.InteropServices;
using CpuMeshData = Waylith.Graphics.Meshes.CpuMeshData;
using EngineAttribute = Waylith.Graphics.Meshes.VertexAttribute;
using EngineFormat = Waylith.Graphics.Meshes.VertexAttributeFormat;
using EngineSemantic = Waylith.Graphics.Meshes.VertexAttributeSemantic;
using MeshIndexFormat = Waylith.Graphics.Meshes.MeshIndexFormat;
using VertexLayout = Waylith.Graphics.Meshes.VertexLayout;

namespace Universal_Lift_Structure;

internal static class ULS_EngineMeshReader
{
    internal static int VertexCount(Mesh mesh) => mesh.EngineMesh.CpuStorage.VertexCount;

    internal static int ChannelMask(Mesh mesh)
    {
        VertexLayout layout = mesh.EngineMesh.CpuStorage.Layout;
        int mask = 0;
        if (layout.TryGetAttribute(EngineSemantic.Normal, out _))
        {
            mask |= 1;
        }

        if (layout.TryGetAttribute(EngineSemantic.Tangent, out _))
        {
            mask |= 2;
        }

        if (layout.TryGetAttribute(EngineSemantic.Color, out _))
        {
            mask |= 4;
        }

        if (layout.TryGetAttribute(EngineSemantic.TexCoord0, out _))
        {
            mask |= 8;
        }

        if (layout.TryGetAttribute(EngineSemantic.TexCoord1, out _))
        {
            mask |= 16;
        }

        return mask;
    }

    internal static void Positions(Mesh mesh, List<Vector3> into)
    {
        into.Clear();
        CpuMeshData storage = mesh.EngineMesh.CpuStorage;
        if (!TryOpen(storage, EngineSemantic.Position, out Span<byte> stream, out int stride, out EngineAttribute a))
        {
            return;
        }

        for (int i = 0; i < storage.VertexCount; i++)
        {
            Span<byte> v = stream.Slice(i * stride + a.OffsetBytes);
            into.Add(new Vector3(Component(v, a, 0), Component(v, a, 1), Component(v, a, 2)));
        }
    }

    internal static void Normals(Mesh mesh, List<Vector3> into)
    {
        into.Clear();
        CpuMeshData storage = mesh.EngineMesh.CpuStorage;
        if (!TryOpen(storage, EngineSemantic.Normal, out Span<byte> stream, out int stride, out EngineAttribute a))
        {
            return;
        }

        for (int i = 0; i < storage.VertexCount; i++)
        {
            Span<byte> v = stream.Slice(i * stride + a.OffsetBytes);
            into.Add(new Vector3(Component(v, a, 0), Component(v, a, 1), Component(v, a, 2)));
        }
    }

    internal static void Tangents(Mesh mesh, List<Vector4> into)
    {
        into.Clear();
        CpuMeshData storage = mesh.EngineMesh.CpuStorage;
        if (!TryOpen(storage, EngineSemantic.Tangent, out Span<byte> stream, out int stride, out EngineAttribute a))
        {
            return;
        }

        for (int i = 0; i < storage.VertexCount; i++)
        {
            Span<byte> v = stream.Slice(i * stride + a.OffsetBytes);
            into.Add(new Vector4(Component(v, a, 0), Component(v, a, 1), Component(v, a, 2), Component(v, a, 3)));
        }
    }

    internal static void Uv0(Mesh mesh, List<Vector2> into)
    {
        into.Clear();
        CpuMeshData storage = mesh.EngineMesh.CpuStorage;
        if (!TryOpen(storage, EngineSemantic.TexCoord0, out Span<byte> stream, out int stride, out EngineAttribute a))
        {
            return;
        }

        for (int i = 0; i < storage.VertexCount; i++)
        {
            Span<byte> v = stream.Slice(i * stride + a.OffsetBytes);
            into.Add(new Vector2(Component(v, a, 0), Component(v, a, 1)));
        }
    }

    internal static void Uv1(Mesh mesh, List<Vector3> into)
    {
        into.Clear();
        CpuMeshData storage = mesh.EngineMesh.CpuStorage;
        if (!TryOpen(storage, EngineSemantic.TexCoord1, out Span<byte> stream, out int stride, out EngineAttribute a))
        {
            return;
        }

        for (int i = 0; i < storage.VertexCount; i++)
        {
            Span<byte> v = stream.Slice(i * stride + a.OffsetBytes);
            into.Add(new Vector3(Component(v, a, 0), Component(v, a, 1), Component(v, a, 2)));
        }
    }

    internal static void Colors(Mesh mesh, List<Color32> into)
    {
        into.Clear();
        CpuMeshData storage = mesh.EngineMesh.CpuStorage;
        if (!TryOpen(storage, EngineSemantic.Color, out Span<byte> stream, out int stride, out EngineAttribute a))
        {
            return;
        }

        bool bytes = a.Format == EngineFormat.UNorm8 && a.Dimension == 4;
        for (int i = 0; i < storage.VertexCount; i++)
        {
            Span<byte> v = stream.Slice(i * stride + a.OffsetBytes);
            into.Add(bytes
                ? new Color32(v[0], v[1], v[2], v[3])
                : new Color32(ToByte(Component(v, a, 0)), ToByte(Component(v, a, 1)), ToByte(Component(v, a, 2)),
                    a.Dimension > 3 ? ToByte(Component(v, a, 3)) : byte.MaxValue));
        }
    }

    internal static void Triangles(Mesh mesh, List<int> into)
    {
        into.Clear();
        CpuMeshData storage = mesh.EngineMesh.CpuStorage;
        if (storage.SubMeshes.Length == 0)
        {
            return;
        }

        Waylith.Graphics.Meshes.SubMesh subMesh = storage.SubMeshes[0];
        Span<byte> indexBytes = storage.GetIndexBuffer().AsSpan();
        if (storage.IndexFormat == MeshIndexFormat.UInt16)
        {
            Span<ushort> indices = MemoryMarshal.Cast<byte, ushort>(indexBytes);
            for (int i = 0; i < subMesh.IndexCount; i++)
            {
                into.Add(indices[subMesh.IndexStart + i] + subMesh.BaseVertex);
            }
        }
        else
        {
            Span<int> indices = MemoryMarshal.Cast<byte, int>(indexBytes);
            for (int i = 0; i < subMesh.IndexCount; i++)
            {
                into.Add(indices[subMesh.IndexStart + i] + subMesh.BaseVertex);
            }
        }
    }

    private static bool TryOpen(CpuMeshData storage, EngineSemantic semantic, out Span<byte> stream, out int stride,
        out EngineAttribute attribute)
    {
        VertexLayout layout = storage.Layout;
        if (storage.VertexCount == 0 || !layout.TryGetAttribute(semantic, out attribute))
        {
            stream = default;
            stride = 0;
            attribute = default;
            return false;
        }

        stream = storage.GetVertexStream(attribute.Stream).AsSpan();
        stride = layout.GetStreamStride(attribute.Stream);
        return true;
    }

    private static float Component(Span<byte> vertex, in EngineAttribute attribute, int index)
    {
        if (index >= attribute.Dimension)
        {
            return 0f;
        }

        int size = VertexLayout.GetComponentByteSize(attribute.Format);
        Span<byte> at = vertex.Slice(index * size);
        return attribute.Format switch
        {
            EngineFormat.Float32 => MemoryMarshal.Read<float>(at),
            EngineFormat.Float16 => (float)MemoryMarshal.Read<Half>(at),
            EngineFormat.UNorm8 => at[0] / 255f,
            EngineFormat.SNorm8 => Math.Max((sbyte)at[0] / 127f, -1f),
            EngineFormat.UNorm16 => MemoryMarshal.Read<ushort>(at) / 65535f,
            EngineFormat.SNorm16 => Math.Max(MemoryMarshal.Read<short>(at) / 32767f, -1f),
            _ => throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Visual_EngineMeshReader_UnsupportedVertexFormat", attribute.Semantic,
                    attribute.Format)),
        };
    }

    private static byte ToByte(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);
}
