using System.Runtime.InteropServices;
using CpuMeshData = Waylith.Graphics.Meshes.CpuMeshData;
using EngineAttribute = Waylith.Graphics.Meshes.VertexAttribute;
using EngineFormat = Waylith.Graphics.Meshes.VertexAttributeFormat;
using EngineSemantic = Waylith.Graphics.Meshes.VertexAttributeSemantic;
using EngineTopology = Waylith.Graphics.Meshes.MeshTopology;
using MeshBounds = Waylith.Graphics.Meshes.MeshBounds;
using MeshIndexFormat = Waylith.Graphics.Meshes.MeshIndexFormat;
using SubMesh = Waylith.Graphics.Meshes.SubMesh;
using VertexLayout = Waylith.Graphics.Meshes.VertexLayout;

namespace Universal_Lift_Structure;

internal static class ULS_EngineMeshWriter
{
    internal static int WriteAfterSubmitCount { get; private set; }

    private const int HasNormals = 1;
    private const int HasTangents = 2;
    private const int HasColors = 4;
    private const int HasUv = 8;
    private const int HasUv2 = 16;

    private static readonly VertexLayout[] layouts = BuildLayouts();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> recalculatedNormals = new List<Vector3>();

    internal static Mesh NewMesh(string name)
    {
        return new Mesh { name = name };
    }

    internal static void Rename(Mesh mesh, string name)
    {
        if (mesh.name != name)
        {
            mesh.name = name;
        }
    }

    internal static void WriteEmpty(Mesh mesh)
    {
        CheckNotSubmitted(mesh);
        Waylith.Graphics.Meshes.Mesh engine = mesh.EngineMesh;
        CpuMeshData storage = engine.CpuStorage;
        storage.SetVertexLayout(layouts[0], 0);
        storage.SetIndexBufferParams(0, MeshIndexFormat.UInt16);
        storage.SetSubMeshCount(0);
        storage.Bounds = default;
        engine.MarkCpuStorageChanged();
    }

    internal static void Write(Mesh mesh, List<Vector3> positions, List<int> triangles, List<Vector3> normals = null,
        bool recalculateNormals = false, List<Vector4> tangents = null, List<Color32> colors = null,
        List<Vector2> uv = null, List<Vector3> uv2 = null)
    {
        Write(mesh, CollectionsMarshal.AsSpan(positions), CollectionsMarshal.AsSpan(triangles),
            CollectionsMarshal.AsSpan(normals), recalculateNormals, CollectionsMarshal.AsSpan(tangents),
            CollectionsMarshal.AsSpan(colors), CollectionsMarshal.AsSpan(uv), CollectionsMarshal.AsSpan(uv2));
    }

    internal static void Write(Mesh mesh, ReadOnlySpan<Vector3> positions, ReadOnlySpan<int> triangles,
        ReadOnlySpan<Vector3> normals = default, bool recalculateNormals = false,
        ReadOnlySpan<Vector4> tangents = default, ReadOnlySpan<Color32> colors = default,
        ReadOnlySpan<Vector2> uv = default, ReadOnlySpan<Vector3> uv2 = default)
    {
        CheckNotSubmitted(mesh);
        int count = positions.Length;
        if (normals.IsEmpty && recalculateNormals && count > 0)
        {
            RecalculateNormals(positions, triangles);
            normals = CollectionsMarshal.AsSpan(recalculatedNormals);
        }

        bool hasNormals = Channel(normals.Length, count, "normals");
        bool hasTangents = Channel(tangents.Length, count, "tangents");
        bool hasColors = Channel(colors.Length, count, "colors");
        bool hasUv = Channel(uv.Length, count, "uv");
        bool hasUv2 = Channel(uv2.Length, count, "uv2");
        int mask = (hasNormals ? HasNormals : 0) | (hasTangents ? HasTangents : 0)
            | (hasColors ? HasColors : 0) | (hasUv ? HasUv : 0)
            | (hasUv2 ? HasUv2 : 0);
        VertexLayout layout = layouts[mask];

        Waylith.Graphics.Meshes.Mesh engine = mesh.EngineMesh;
        CpuMeshData storage = engine.CpuStorage;
        storage.SetVertexLayout(layout, count);
        Span<byte> vertexBytes = storage.GetVertexStream(0).AsSpan();
        int stride = layout.GetStreamStride(0);
        layout.TryGetAttribute(EngineSemantic.Position, out EngineAttribute position);
        layout.TryGetAttribute(EngineSemantic.Normal, out EngineAttribute normal);
        layout.TryGetAttribute(EngineSemantic.Tangent, out EngineAttribute tangent);
        layout.TryGetAttribute(EngineSemantic.Color, out EngineAttribute color);
        layout.TryGetAttribute(EngineSemantic.TexCoord0, out EngineAttribute texCoord);
        layout.TryGetAttribute(EngineSemantic.TexCoord1, out EngineAttribute texCoord2);

        float minX = float.PositiveInfinity, minY = float.PositiveInfinity, minZ = float.PositiveInfinity;
        float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity, maxZ = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            Span<byte> vertex = vertexBytes.Slice(i * stride, stride);
            Vector3 p = positions[i];
            MemoryMarshal.Write(vertex.Slice(position.OffsetBytes), in p);
            minX = Math.Min(minX, p.x);
            minY = Math.Min(minY, p.y);
            minZ = Math.Min(minZ, p.z);
            maxX = Math.Max(maxX, p.x);
            maxY = Math.Max(maxY, p.y);
            maxZ = Math.Max(maxZ, p.z);
            if (hasNormals)
            {
                Vector3 n = normals[i];
                MemoryMarshal.Write(vertex.Slice(normal.OffsetBytes), in n);
            }

            if (hasTangents)
            {
                Vector4 t = tangents[i];
                MemoryMarshal.Write(vertex.Slice(tangent.OffsetBytes), in t);
            }

            if (hasColors)
            {
                Color32 c = colors[i];
                Span<byte> rgba = vertex.Slice(color.OffsetBytes, 4);
                rgba[0] = c.r;
                rgba[1] = c.g;
                rgba[2] = c.b;
                rgba[3] = c.a;
            }

            if (hasUv)
            {
                Vector4 t = new Vector4(uv[i].x, uv[i].y, 0f, 0f);
                MemoryMarshal.Write(vertex.Slice(texCoord.OffsetBytes), in t);
            }

            if (hasUv2)
            {
                Vector4 t = new Vector4(uv2[i].x, uv2[i].y, uv2[i].z, 0f);
                MemoryMarshal.Write(vertex.Slice(texCoord2.OffsetBytes), in t);
            }
        }

        int indexCount = triangles.Length;
        MeshIndexFormat indexFormat = count > ushort.MaxValue ? MeshIndexFormat.UInt32 : MeshIndexFormat.UInt16;
        storage.SetIndexBufferParams(indexCount, indexFormat);
        Span<byte> indexBytes = storage.GetIndexBuffer().AsSpan();
        if (indexFormat == MeshIndexFormat.UInt16)
        {
            Span<ushort> indices = MemoryMarshal.Cast<byte, ushort>(indexBytes);
            for (int i = 0; i < indexCount; i++)
            {
                indices[i] = (ushort)triangles[i];
            }
        }
        else
        {
            Span<int> indices = MemoryMarshal.Cast<byte, int>(indexBytes);
            for (int i = 0; i < indexCount; i++)
            {
                indices[i] = triangles[i];
            }
        }

        MeshBounds bounds = count > 0 ? new MeshBounds(minX, minY, minZ, maxX, maxY, maxZ) : default;
        storage.SetSubMeshCount(indexCount > 0 ? 1 : 0);
        if (indexCount > 0)
        {
            storage.SetSubMesh(0, new SubMesh(0, indexCount, EngineTopology.Triangles, 0, bounds));
        }

        storage.Bounds = bounds;
        engine.MarkCpuStorageChanged();
    }

    private static void CheckNotSubmitted(Mesh mesh)
    {
        if (!ULS_MeshDraw.SubmittedThisFrame(mesh))
        {
            return;
        }

        WriteAfterSubmitCount++;
        ULS_LogText.ReportOnce("ULS_Log_Error_Visual_EngineMeshWriter_WriteAfterSubmit",
            ("ULS_WriteAfterSubmit" + mesh.name).GetHashCode(), mesh.name);
    }

    private static bool Channel(int length, int count, string channel)
    {
        if (length != 0 && length != count)
        {
            throw new ArgumentException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_EngineMeshWriter_ChannelLengthMismatch", channel,
                length, count));
        }

        return length != 0;
    }

    private static void RecalculateNormals(ReadOnlySpan<Vector3> positions, ReadOnlySpan<int> triangles)
    {
        recalculatedNormals.Clear();
        for (int i = 0; i < positions.Length; i++)
        {
            recalculatedNormals.Add(Vector3.zero);
        }

        for (int i = 0; i + 2 < triangles.Length; i += 3)
        {
            int a = triangles[i];
            int b = triangles[i + 1];
            int c = triangles[i + 2];
            Vector3 face = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
            recalculatedNormals[a] += face;
            recalculatedNormals[b] += face;
            recalculatedNormals[c] += face;
        }

        for (int i = 0; i < recalculatedNormals.Count; i++)
        {
            Vector3 n = recalculatedNormals[i];
            n.Normalize();
            recalculatedNormals[i] = n;
        }
    }

    private static VertexLayout[] BuildLayouts()
    {
        var result = new VertexLayout[32];
        var attributes = new List<EngineAttribute>(6);
        for (int mask = 0; mask < result.Length; mask++)
        {
            attributes.Clear();
            attributes.Add(new EngineAttribute(EngineSemantic.Position, EngineFormat.Float32, 3));
            if ((mask & HasNormals) != 0)
            {
                attributes.Add(new EngineAttribute(EngineSemantic.Normal, EngineFormat.Float32, 3));
            }

            if ((mask & HasTangents) != 0)
            {
                attributes.Add(new EngineAttribute(EngineSemantic.Tangent, EngineFormat.Float32, 4));
            }

            if ((mask & HasColors) != 0)
            {
                attributes.Add(new EngineAttribute(EngineSemantic.Color, EngineFormat.UNorm8, 4));
            }

            if ((mask & HasUv) != 0)
            {
                attributes.Add(new EngineAttribute(EngineSemantic.TexCoord0, EngineFormat.Float32, 4));
            }

            if ((mask & HasUv2) != 0)
            {
                attributes.Add(new EngineAttribute(EngineSemantic.TexCoord1, EngineFormat.Float32, 4));
            }

            result[mask] = new VertexLayout(attributes);
        }

        return result;
    }
}
