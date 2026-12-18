using System.Runtime.InteropServices;
using BitOperations = System.Numerics.BitOperations;

namespace Universal_Lift_Structure;

internal static class ULS_LiftMergedMesh
{
    private readonly record struct Key(int sources, int instances, ulong hash);

    private static readonly ULS_FrameMeshCache<Key> meshes = new ULS_FrameMeshCache<Key>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> sourcePositions = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> sourceNormals = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector4> sourceTangents = new List<Vector4>();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> sourceColors = new List<Color32>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector2> sourceUv = new List<Vector2>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> sourceUv2 = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<int> sourceTriangles = new List<int>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> positions = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> normals = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector4> tangents = new List<Vector4>();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> colors = new List<Color32>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector2> uv = new List<Vector2>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> uv2 = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<int> triangles = new List<int>();

    [ULS_ScratchBuffer]
    private static readonly List<Matrix4x4> relativeMatrices = new List<Matrix4x4>();

    [ULS_ScratchBuffer]
    private static readonly List<Matrix4x4> instanceMatrices = new List<Matrix4x4>();

    internal static bool IsEmpty => meshes.IsEmpty;

    internal static void ClearCache()
    {
        meshes.Clear();
    }

    internal readonly record struct Source(Mesh mesh, int start, int count);

    internal static void Draw(List<Source> sources, List<Matrix4x4> matrices, Material material, Material companion,
        float sink, List<ULS_LiftClipLines> lines)
    {
        if (sources.Count == 0 || material == null || matrices.Count == 0)
        {
            return;
        }

        Material instanced = InstancedMaterial(material, companion);
        if (instanced != null)
        {
            foreach (Source source in sources)
            {
                instanceMatrices.Clear();
                for (int m = source.start; m < source.start + source.count; m++)
                {
                    instanceMatrices.Add(ULS_MeshDraw.Sunk(matrices[m], sink));
                }

                ULS_ClipBuffer clip = lines.Count == 0 ? ULS_ClipBuffer.None
                    : ULS_ClipBuffer.ForInstances(lines, source.start, source.count);
                ULS_MeshDraw.DrawInstanced(source.mesh, instanced, instanceMatrices, clip);
            }

            return;
        }

        Mesh mesh = For(sources, matrices, out Matrix4x4 matrix);
        Submit(mesh, matrix, material, sink);
        if (companion != null)
        {
            Submit(mesh, matrix, companion, sink);
        }
    }

    private static Material InstancedMaterial(Material material, Material companion)
    {
        if (ULS_MeshDraw.printInto != null || companion != null || material.passCount > 1 ||
            ULS_DrawCompatHooks.View3DActive?.Invoke() == true)
        {
            return null;
        }

        return ULS_InstancedShaders.MaterialFor(material);
    }

    private static void Submit(Mesh mesh, Matrix4x4 matrix, Material material, float sink)
    {
        if (sink == 0f)
        {
            ULS_MeshDraw.Draw(mesh, matrix, material, ULS_ClipBuffer.None);
        }
        else
        {
            ULS_MeshDraw.DrawSunk(mesh, matrix, material, sink, ULS_ClipBuffer.None);
        }
    }

    private static Mesh For(List<Source> sources, List<Matrix4x4> matrices, out Matrix4x4 matrix)
    {
        Matrix4x4 first = matrices[0];
        if (matrices.Count == 1)
        {
            matrix = first;
            return sources[0].mesh;
        }

        Vector3 anchor = new Vector3(first.m03, first.m13, first.m23);
        matrix = Matrix4x4.Translate(anchor);
        relativeMatrices.Clear();
        foreach (Matrix4x4 instance in matrices)
        {
            Matrix4x4 relative = instance;
            relative.m03 -= anchor.x;
            relative.m13 -= anchor.y;
            relative.m23 -= anchor.z;
            relativeMatrices.Add(relative);
        }

        var key = new Key(sources.Count, relativeMatrices.Count, Hash(sources, relativeMatrices));
        if (meshes.TryGet(key, out Mesh cached))
        {
            return cached;
        }

        Mesh mesh = meshes.Rent(sources[0].mesh.name);
        Fill(mesh, sources, relativeMatrices);
        meshes.Add(key, mesh);
        return mesh;
    }

    private static void Fill(Mesh mesh, List<Source> sources, List<Matrix4x4> matrices)
    {
        positions.Clear();
        normals.Clear();
        tangents.Clear();
        colors.Clear();
        uv.Clear();
        uv2.Clear();
        triangles.Clear();
        bool hasNormals = false;
        bool hasTangents = false;
        bool hasColors = false;
        bool hasUv = false;
        bool hasUv2 = false;
        for (int s = 0; s < sources.Count; s++)
        {
            Source source = sources[s];
            ULS_EngineMeshReader.Positions(source.mesh, sourcePositions);
            ULS_EngineMeshReader.Normals(source.mesh, sourceNormals);
            ULS_EngineMeshReader.Tangents(source.mesh, sourceTangents);
            ULS_EngineMeshReader.Colors(source.mesh, sourceColors);
            ULS_EngineMeshReader.Uv0(source.mesh, sourceUv);
            ULS_EngineMeshReader.Uv1(source.mesh, sourceUv2);
            ULS_EngineMeshReader.Triangles(source.mesh, sourceTriangles);
            int count = sourcePositions.Count;
            if (s == 0)
            {
                hasNormals = sourceNormals.Count == count;
                hasTangents = sourceTangents.Count == count;
                hasColors = sourceColors.Count == count;
                hasUv = sourceUv.Count == count;
                hasUv2 = sourceUv2.Count == count;
            }
            else if (hasNormals != (sourceNormals.Count == count) || hasTangents != (sourceTangents.Count == count) ||
                     hasColors != (sourceColors.Count == count) || hasUv != (sourceUv.Count == count) ||
                     hasUv2 != (sourceUv2.Count == count))
            {
                throw new InvalidOperationException(ULS_LogText.ThrowText(
                    "ULS_Log_Throw_Visual_MergedMesh_ChannelMismatch", sources[0].mesh.name + " / " + source.mesh.name));
            }

            for (int m = source.start; m < source.start + source.count; m++)
            {
                AppendInstance(matrices[m], count, hasNormals, hasTangents, hasColors, hasUv, hasUv2);
            }
        }

        ULS_EngineMeshWriter.Write(mesh, positions, triangles, hasNormals ? normals : null, recalculateNormals: false,
            hasTangents ? tangents : null, hasColors ? colors : null, hasUv ? uv : null, hasUv2 ? uv2 : null);
    }

    private static void AppendInstance(Matrix4x4 instance, int count, bool hasNormals,
        bool hasTangents, bool hasColors, bool hasUv, bool hasUv2)
    {
        int start = positions.Count;
        if (IsTranslation(instance))
        {
            Vector3 offset = new Vector3(instance.m03, instance.m13, instance.m23);
            for (int i = 0; i < count; i++)
            {
                positions.Add(sourcePositions[i] + offset);
            }

            if (hasNormals)
            {
                normals.AddRange(sourceNormals);
            }

            if (hasTangents)
            {
                tangents.AddRange(sourceTangents);
            }
        }
        else
        {
            for (int i = 0; i < count; i++)
            {
                positions.Add(instance.MultiplyPoint3x4(sourcePositions[i]));
                if (hasNormals)
                {
                    normals.Add(Direction(instance, sourceNormals[i]));
                }

                if (hasTangents)
                {
                    Vector4 t = sourceTangents[i];
                    Vector3 xyz = Direction(instance, new Vector3(t.x, t.y, t.z));
                    tangents.Add(new Vector4(xyz.x, xyz.y, xyz.z, t.w));
                }
            }
        }

        if (hasColors)
        {
            colors.AddRange(sourceColors);
        }

        if (hasUv)
        {
            uv.AddRange(sourceUv);
        }

        if (hasUv2)
        {
            uv2.AddRange(sourceUv2);
        }

        foreach (int index in sourceTriangles)
        {
            triangles.Add(start + index);
        }
    }

    private static bool IsTranslation(in Matrix4x4 m)
    {
        return m.m00 == 1f && m.m11 == 1f && m.m22 == 1f && m.m01 == 0f && m.m02 == 0f && m.m10 == 0f &&
               m.m12 == 0f && m.m20 == 0f && m.m21 == 0f;
    }

    private static Vector3 Direction(Matrix4x4 matrix, Vector3 direction)
    {
        Vector3 result = matrix.MultiplyVector(direction);
        return result.sqrMagnitude > 1e-12f ? result.normalized : result;
    }

    private static ulong Hash(List<Source> sources, List<Matrix4x4> matrices)
    {
        ulong hash = 14695981039346656037UL;
        foreach (Source source in sources)
        {
            long version = source.mesh.EngineMesh.Version;
            hash = Mix(hash, source.mesh.GetInstanceID());
            hash = Mix(hash, (int)version);
            hash = Mix(hash, (int)(version >> 32));
            hash = Mix(hash, source.start);
            hash = Mix(hash, source.count);
        }

        ReadOnlySpan<ulong> words = MemoryMarshal.Cast<Matrix4x4, ulong>(CollectionsMarshal.AsSpan(matrices));
        ulong a = hash, b = hash ^ Lane1, c = hash ^ Lane2, d = hash ^ Lane3;
        int i = 0;
        for (; i + 4 <= words.Length; i += 4)
        {
            a = Lane(a, words[i]);
            b = Lane(b, words[i + 1]);
            c = Lane(c, words[i + 2]);
            d = Lane(d, words[i + 3]);
        }

        for (; i < words.Length; i++)
        {
            a = Lane(a, words[i]);
        }

        return Avalanche(a) ^ BitOperations.RotateLeft(Avalanche(b), 16) ^ BitOperations.RotateLeft(Avalanche(c), 32) ^
               BitOperations.RotateLeft(Avalanche(d), 48);
    }

    private const ulong Lane1 = 0x9E3779B97F4A7C15UL;
    private const ulong Lane2 = 0xC2B2AE3D27D4EB4FUL;
    private const ulong Lane3 = 0x165667B19E3779F9UL;

    private static ulong Lane(ulong hash, ulong value)
    {
        unchecked
        {
            return BitOperations.RotateLeft(hash ^ (value * Lane2), 31) * Lane1;
        }
    }

    private static ulong Avalanche(ulong hash)
    {
        unchecked
        {
            hash ^= hash >> 33;
            hash *= 0xFF51AFD7ED558CCDUL;
            hash ^= hash >> 33;
            hash *= 0xC4CEB9FE1A85EC53UL;
            hash ^= hash >> 33;
        }

        return hash;
    }

    private static ulong Mix(ulong hash, int value)
    {
        unchecked
        {
            hash ^= (uint)value;
            hash *= 1099511628211UL;
        }

        return hash;
    }
}
