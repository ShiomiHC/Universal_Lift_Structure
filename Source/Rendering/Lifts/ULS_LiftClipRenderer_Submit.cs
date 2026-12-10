namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    private static void DrawLiftPart(Mesh mesh, Matrix4x4 matrix, Material material)
    {
        ULS_MeshDraw.Draw(mesh, matrix, material);
    }

    private static void DrawLiftPartCompanion(Mesh mesh, Matrix4x4 matrix, Material material)
    {
        ULS_MeshDraw.Draw(mesh, matrix, material);
    }

    internal static void DrawLiftPartsMerged(ULS_LiftPartBatch.Slot slot, Mesh mesh, Material material,
        Material companion, List<Matrix4x4> matrices, float sink, ULS_LiftPartBatch immediate)
    {
        if (immediate != null)
        {
            immediate.Add(slot, mesh, material, companion, matrices, sink);
            return;
        }

        ULS_LiftPartBatch.Defer(slot, mesh, material, companion, matrices, sink);
    }
}
