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
    private static readonly Func<Material, EngineMaterial[]> ExtraPassMaterials =
        ULS_VisualBinding.Delegate<Func<Material, EngineMaterial[]>>(
            AccessTools.PropertyGetter(typeof(Material), "ExtraPassMaterials"),
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_MeshDraw_ExtraPassMissing",
                ULS_LogLocate.VanillaMember("UnityEngine.Material.ExtraPassMaterials")));

    internal delegate System.Numerics.Vector3 SortCentreFn(in MeshBounds bounds, ReadOnlySpan<Matrix4x4> matrices);

    private static readonly SortCentreFn InstancesSortCentre = ULS_VisualBinding.Delegate<SortCentreFn>(
        AccessTools.Method(typeof(UnityEngine.Graphics), "InstancesSortCentre",
            new[] { typeof(MeshBounds).MakeByRefType(), typeof(ReadOnlySpan<Matrix4x4>) }),
        () => ULS_LogText.Report("ULS_Log_Warning_Visual_MeshDraw_SortCentreMissing",
            ULS_LogLocate.VanillaMember("UnityEngine.Graphics.InstancesSortCentre")));

    private const int OpaqueQueueMax = 2500;

    [ULS_ScratchBuffer]
    private static readonly List<Matrix4x4> ProjectedMatrices = new List<Matrix4x4>();

    [ULS_ScratchBuffer]
    internal static SectionLayer printInto;

    internal static int AnchorRow = -1;

    internal static bool AnchorAboveView;

    internal static void Draw(Mesh mesh, Matrix4x4 matrix, Material material, ULS_ClipBuffer clip)
    {
        Submit(mesh, matrix, material, 0f, clip);
    }

    internal static void DrawSunk(Mesh mesh, Matrix4x4 matrix, Material material, float sink, ULS_ClipBuffer clip)
    {
        Submit(mesh, matrix, material, sink, clip);
    }

    internal static bool TryProject(ref Matrix4x4 matrix)
    {
        ULS_CoverDepth.Apply(ref matrix);
        return ULS_DrawCompatHooks.ProjectMatrix == null || ULS_DrawCompatHooks.ProjectMatrix(ref matrix);
    }

    private static void Submit(Mesh mesh, Matrix4x4 matrix, Material material, float sink, ULS_ClipBuffer clip)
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

        if (!TryProject(ref matrix))
        {
            return;
        }

        matrix = Sunk(matrix, sink);

        EngineMesh engineMesh = mesh.EngineMesh;
        byte passId = LayerPassRouter.Resolve(0);
        System.Numerics.Matrix4x4 numericsMatrix = Matrix4x4.ToNumerics(matrix);
        MeshDrawSubmission.Enqueue(new MeshDrawCommand(engineMesh, material.engineMaterial, default, numericsMatrix, 0, passId, null, 0, 0,
            clip.Bind(material, null)));

        if (material.passCount > 1 && ExtraPassMaterials != null)
        {
            foreach (EngineMaterial extraPassMaterial in ExtraPassMaterials(material))
            {
                MeshDrawSubmission.Enqueue(new MeshDrawCommand(engineMesh, extraPassMaterial, default, numericsMatrix, 0, passId, null, 0, 0));
            }
        }
    }

    internal static void DrawSubmitted(Mesh mesh, Matrix4x4 matrix, Material material, int layer, int submeshIndex,
        UnityEngine.MaterialPropertyBlock properties, int renderQueue, ULS_ClipBuffer clip)
    {
        ThrowIfPrinting();
        if (mesh == null || material == null)
        {
            return;
        }

        DrawPropertyRange propertyRange = MeshDrawSubmission.CopyProperties(properties);
        InstanceStorageBinding[] storage = clip.Bind(material, MeshDrawSubmission.CollectDrawStorage(properties));
        byte passId = LayerPassRouter.Resolve(layer);
        System.Numerics.Matrix4x4 numericsMatrix = Matrix4x4.ToNumerics(matrix);
        EngineMesh engineMesh = mesh.EngineMesh;
        MeshDrawSubmission.Enqueue(new MeshDrawCommand(engineMesh, material.engineMaterial, propertyRange, numericsMatrix,
            submeshIndex, passId, null, renderQueue, layer, storage));
        if (ExtraPassMaterials == null)
        {
            return;
        }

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

    internal static void Draw(Mesh mesh, Vector3 position, Quaternion rotation, Material material, ULS_ClipBuffer clip)
    {
        Draw(mesh, Matrix4x4.TRS(position, rotation, Vector3.one), material, clip);
    }

    private static void ThrowIfPrinting()
    {
        if (printInto != null)
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Visual_MeshDraw_RawSubmitDuringPrint"));
        }
    }

    internal static void DrawInstanced(Mesh mesh, Material material, List<Matrix4x4> matrices, ULS_ClipBuffer clip)
    {
        ThrowIfPrinting();
        if (matrices == null)
        {
            return;
        }

        DrawInstanced(mesh, material, CollectionsMarshal.AsSpan(matrices), clip);
    }

    internal static void DrawInstanced(Mesh mesh, Material material, ReadOnlySpan<Matrix4x4> matrices, ULS_ClipBuffer clip)
    {
        ThrowIfPrinting();
        if (mesh == null || material == null || matrices.Length == 0)
        {
            return;
        }

        using var rentedLines = new PooledList<ULS_LiftClipLines>(out var kept);
        ReadOnlySpan<Matrix4x4> source = matrices;
        if (ULS_DrawCompatHooks.ProjectMatrix != null || ULS_CoverDepth.Active)
        {
            ProjectedMatrices.Clear();
            int index = 0;
            foreach (Matrix4x4 matrix in matrices)
            {
                Matrix4x4 projected = matrix;
                ULS_CoverDepth.Apply(ref projected);
                if (ULS_DrawCompatHooks.ProjectMatrix == null || ULS_DrawCompatHooks.ProjectMatrix(ref projected))
                {
                    ProjectedMatrices.Add(projected);
                    if (clip.Instances)
                    {
                        kept.Add(clip[index]);
                    }
                }
                index++;
            }

            if (ProjectedMatrices.Count == 0)
            {
                return;
            }

            source = CollectionsMarshal.AsSpan(ProjectedMatrices);
            if (clip.Instances)
            {
                clip = ULS_ClipBuffer.ForInstances(kept, 0, kept.Count);
            }
        }

        int count = source.Length;
        InstanceDataBuffer instanceData = MeshDrawSubmission.RentInstanceDataBuffer();
        int generation = instanceData.Write(MemoryMarshal.AsBytes(source), 64, count);
        using var rented = new PooledList<InstanceStorageBinding>(out var bindings);
        bindings.Add(new InstanceStorageBinding(Shader.PropertyToID("_InstanceTransforms"), instanceData, generation));
        clip.BindInstances(material, bindings);

        EngineMaterial engineMaterial = material.engineMaterial;
        System.Numerics.Vector3? sortCentre = engineMaterial.RenderQueue > OpaqueQueueMax && InstancesSortCentre != null
            ? InstancesSortCentre(mesh.EngineMesh.Bounds, source)
            : null;
        InstancedDrawInfo instancing = MeshDrawSubmission.RentInstancedDirect(count, bindings, sortCentre);
        MeshDrawSubmission.Enqueue(new MeshDrawCommand(mesh.EngineMesh, engineMaterial, default,
            System.Numerics.Matrix4x4.Identity, 0, LayerPassRouter.Resolve(0), instancing, 0, 0));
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
