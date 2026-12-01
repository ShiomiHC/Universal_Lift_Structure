using System.Runtime.InteropServices;
using Waylith.Rendering;
using EngineMaterial = Waylith.Rendering.Material;
using EngineMesh = Waylith.Graphics.Meshes.Mesh;
using Material = UnityEngine.Material;
using Mesh = UnityEngine.Mesh;
using MeshBounds = Waylith.Graphics.Meshes.MeshBounds;
using Shader = UnityEngine.Shader;

namespace Universal_Lift_Structure;

internal static class ULS_MeshDraw
{
    private static readonly Func<Material, EngineMaterial[]> ExtraPassMaterials = ResolveExtraPassMaterials();

    private static readonly HashSet<Mesh> submittedThisFrame = new HashSet<Mesh>(ReferenceEqualityComparer.Instance);
    private static int submittedFrame = -1;

    internal static bool IsSubmittedSetEmpty => submittedThisFrame.Count == 0;

    internal static void ClearSubmittedSet()
    {
        submittedThisFrame.Clear();
        submittedFrame = -1;
    }

    internal static void MarkSubmitted(Mesh mesh)
    {
        if (UniversalLiftStructureMod.Settings is not { captureDiagnostics: true })
        {
            return;
        }

        int frame = RealTime.frameCount;
        if (frame != submittedFrame)
        {
            submittedThisFrame.Clear();
            submittedFrame = frame;
        }

        submittedThisFrame.Add(mesh);
    }

    internal static bool SubmittedThisFrame(Mesh mesh)
    {
        return UniversalLiftStructureMod.Settings is { captureDiagnostics: true } &&
               submittedFrame == RealTime.frameCount && submittedThisFrame.Contains(mesh);
    }

    [ULS_ScratchBuffer]
    private static readonly List<Matrix4x4> ProjectedMatrices = new List<Matrix4x4>();

    internal static SectionLayer printInto;

    internal static int AnchorRow = -1;

    internal static bool AnchorAboveView;

    internal static void Draw(Mesh mesh, Matrix4x4 matrix, Material material)
    {
        Submit(mesh, matrix, material, 0f);
    }

    internal static void DrawSunk(Mesh mesh, Matrix4x4 matrix, Material material, float sink)
    {
        Submit(mesh, matrix, material, sink);
    }

    private static void Submit(Mesh mesh, Matrix4x4 matrix, Material material, float sink)
    {
        if (mesh == null || material == null)
        {
            return;
        }

        if (printInto != null)
        {
            ULS_LayerPrint.PrintMesh(printInto, material, mesh, Sunk(matrix, sink));
            return;
        }

        ULS_CoverDepth.Apply(ref matrix);
        if (ULS_DrawCompatHooks.ProjectMatrix != null && !ULS_DrawCompatHooks.ProjectMatrix(ref matrix))
        {
            return;
        }

        matrix = Sunk(matrix, sink);

        MarkSubmitted(mesh);
        EngineMesh engineMesh = mesh.EngineMesh;
        byte passId = LayerPassRouter.Resolve(0);
        System.Numerics.Matrix4x4 numericsMatrix = Matrix4x4.ToNumerics(matrix);
        MeshDrawSubmission.Enqueue(new MeshDrawCommand(engineMesh, material.engineMaterial, default, numericsMatrix, 0, passId, null, 0, 0));

        if (material.passCount > 1)
        {
            foreach (EngineMaterial extraPassMaterial in ExtraPassMaterials(material))
            {
                MeshDrawSubmission.Enqueue(new MeshDrawCommand(engineMesh, extraPassMaterial, default, numericsMatrix, 0, passId, null, 0, 0));
            }
        }
    }

    internal static void DrawSubmitted(Mesh mesh, Matrix4x4 matrix, Material material, int layer, int submeshIndex,
        UnityEngine.MaterialPropertyBlock properties, int renderQueue)
    {
        if (mesh == null || material == null)
        {
            return;
        }

        MarkSubmitted(mesh);
        DrawPropertyRange propertyRange = MeshDrawSubmission.CopyProperties(properties);
        InstanceStorageBinding[] storage = MeshDrawSubmission.CollectDrawStorage(properties);
        byte passId = LayerPassRouter.Resolve(layer);
        System.Numerics.Matrix4x4 numericsMatrix = Matrix4x4.ToNumerics(matrix);
        EngineMesh engineMesh = mesh.EngineMesh;
        MeshDrawSubmission.Enqueue(new MeshDrawCommand(engineMesh, material.engineMaterial, propertyRange, numericsMatrix,
            submeshIndex, passId, null, renderQueue, layer, storage));
        foreach (EngineMaterial extraPassMaterial in ExtraPassMaterials(material))
        {
            MeshDrawSubmission.Enqueue(new MeshDrawCommand(engineMesh, extraPassMaterial, propertyRange, numericsMatrix,
                submeshIndex, passId, null, renderQueue, layer, storage));
        }
    }

    internal static Matrix4x4 Sunk(Matrix4x4 matrix, float sink)
    {
        return sink == 0f ? matrix : matrix * Matrix4x4.Translate(new Vector3(0f, 0f, -sink));
    }

    internal static void Draw(Mesh mesh, Vector3 position, Quaternion rotation, Material material)
    {
        Draw(mesh, Matrix4x4.TRS(position, rotation, Vector3.one), material);
    }

    internal static void DrawInstanced(Mesh mesh, Material material, List<Matrix4x4> matrices)
    {
        if (matrices == null)
        {
            return;
        }

        DrawInstanced(mesh, material, CollectionsMarshal.AsSpan(matrices));
    }

    internal static void DrawInstanced(Mesh mesh, Material material, ReadOnlySpan<Matrix4x4> matrices)
    {
        if (mesh == null || material == null || matrices.Length == 0)
        {
            return;
        }

        ReadOnlySpan<Matrix4x4> source = matrices;
        if (ULS_DrawCompatHooks.ProjectMatrix != null || ULS_CoverDepth.Active)
        {
            ProjectedMatrices.Clear();
            foreach (Matrix4x4 matrix in matrices)
            {
                Matrix4x4 projected = matrix;
                ULS_CoverDepth.Apply(ref projected);
                if (ULS_DrawCompatHooks.ProjectMatrix == null || ULS_DrawCompatHooks.ProjectMatrix(ref projected))
                {
                    ProjectedMatrices.Add(projected);
                }
            }

            if (ProjectedMatrices.Count == 0)
            {
                return;
            }

            source = CollectionsMarshal.AsSpan(ProjectedMatrices);
        }

        MarkSubmitted(mesh);
        int count = source.Length;
        InstanceDataBuffer instanceData = MeshDrawSubmission.RentInstanceDataBuffer();
        int generation = instanceData.Write(MemoryMarshal.AsBytes(source), 64, count);
        InstanceStorageBinding[] bindings =
        {
            new InstanceStorageBinding(Shader.PropertyToID("_InstanceTransforms"), instanceData, generation)
        };

        InstancedDrawInfo instancing = InstancedDrawInfo.Direct(count, bindings,
            InstancesSortCentre(mesh.EngineMesh.Bounds, source));
        MeshDrawSubmission.Enqueue(new MeshDrawCommand(mesh.EngineMesh, material.engineMaterial, default,
            System.Numerics.Matrix4x4.Identity, 0, LayerPassRouter.Resolve(0), instancing, 0, 0));
    }

    private static Func<Material, EngineMaterial[]> ResolveExtraPassMaterials()
    {
        System.Reflection.MethodInfo getter = AccessTools.PropertyGetter(typeof(Material), "ExtraPassMaterials");
        if (getter == null)
        {
            throw new MissingMemberException(typeof(Material).FullName, "ExtraPassMaterials");
        }

        return (Func<Material, EngineMaterial[]>)getter.CreateDelegate(typeof(Func<Material, EngineMaterial[]>));
    }

    private static System.Numerics.Vector3 InstancesSortCentre(in MeshBounds bounds, ReadOnlySpan<Matrix4x4> matrices)
    {
        System.Numerics.Vector3 center = bounds.IsEmpty ? System.Numerics.Vector3.Zero : bounds.Center;
        System.Numerics.Vector3 extents = bounds.IsEmpty ? System.Numerics.Vector3.Zero : bounds.Extents;
        System.Numerics.Vector3 min = new System.Numerics.Vector3(float.PositiveInfinity);
        System.Numerics.Vector3 max = new System.Numerics.Vector3(float.NegativeInfinity);

        foreach (Matrix4x4 matrix in matrices)
        {
            System.Numerics.Vector3 transformed = new System.Numerics.Vector3(
                matrix.m00 * center.X + matrix.m01 * center.Y + matrix.m02 * center.Z + matrix.m03,
                matrix.m10 * center.X + matrix.m11 * center.Y + matrix.m12 * center.Z + matrix.m13,
                matrix.m20 * center.X + matrix.m21 * center.Y + matrix.m22 * center.Z + matrix.m23);
            System.Numerics.Vector3 transformedExtents = new System.Numerics.Vector3(
                MathF.Abs(matrix.m00) * extents.X + MathF.Abs(matrix.m01) * extents.Y + MathF.Abs(matrix.m02) * extents.Z,
                MathF.Abs(matrix.m10) * extents.X + MathF.Abs(matrix.m11) * extents.Y + MathF.Abs(matrix.m12) * extents.Z,
                MathF.Abs(matrix.m20) * extents.X + MathF.Abs(matrix.m21) * extents.Y + MathF.Abs(matrix.m22) * extents.Z);

            min = System.Numerics.Vector3.Min(min, transformed - transformedExtents);
            max = System.Numerics.Vector3.Max(max, transformed + transformedExtents);
        }

        return (min + max) * 0.5f;
    }
}

internal readonly ref struct ULS_DrawAnchorScope
{
    private readonly int was;

    internal ULS_DrawAnchorScope(IntVec3 anchor)
    {
        was = ULS_MeshDraw.AnchorRow;
        ULS_MeshDraw.AnchorRow = anchor.z;
    }

    public void Dispose()
    {
        ULS_MeshDraw.AnchorRow = was;
    }
}

internal readonly ref struct ULS_AnchorAboveViewScope
{
    private readonly bool was;

    internal ULS_AnchorAboveViewScope(bool on)
    {
        was = ULS_MeshDraw.AnchorAboveView;
        ULS_MeshDraw.AnchorAboveView = on;
    }

    public void Dispose()
    {
        ULS_MeshDraw.AnchorAboveView = was;
    }
}
