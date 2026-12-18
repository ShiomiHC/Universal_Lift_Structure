namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    private static void DrawLiftPart(Mesh mesh, Matrix4x4 matrix, Material material, float sink = 0f,
        ULS_ClipBuffer clip = default)
    {
        ULS_MeshDraw.DrawSunk(mesh, matrix, material, sink, clip);
    }

    private static void DrawLiftPartCompanion(Mesh mesh, Matrix4x4 matrix, Material material, float sink,
        ULS_ClipBuffer clip)
    {
        ULS_MeshDraw.DrawSunk(mesh, matrix, material, sink, clip);
    }

    internal static void DrawLiftPartsMerged(ULS_LiftPartBatch.Slot slot, Mesh mesh, Material material,
        Material companion, List<Matrix4x4> matrices, float sink, ULS_LiftPartBatch immediate,
        ULS_LiftClipLines? lines)
    {
        if (immediate != null)
        {
            immediate.Add(slot, mesh, material, companion, matrices, sink, lines);
            return;
        }

        ULS_LiftPartBatch.Defer(slot, mesh, material, companion, matrices, sink, lines);
    }
}
