namespace Universal_Lift_Structure;

internal static class ULS_DrawCapture
{
    [ULS_ScratchBuffer]
    private static List<(Mesh mesh, Matrix4x4 matrix, Material material)> sink;

    internal static bool Active => sink != null;

    internal static void Take(Mesh mesh, in Matrix4x4 matrix, Material material)
    {
        if (mesh != null && material != null)
        {
            sink.Add((mesh, matrix, material));
        }
    }

    private static bool sourceMaterials;

    internal static bool UsesSourceMaterials => sourceMaterials;

    internal static SourceMaterialScope SourceMaterials()
    {
        var scope = new SourceMaterialScope(sourceMaterials);
        sourceMaterials = true;
        return scope;
    }

    internal readonly ref struct SourceMaterialScope
    {
        private readonly bool was;

        internal SourceMaterialScope(bool was)
        {
            this.was = was;
        }

        public void Dispose()
        {
            sourceMaterials = was;
        }
    }

    internal readonly ref struct Scope
    {
        private readonly List<(Mesh mesh, Matrix4x4 matrix, Material material)> was;

        internal Scope(List<(Mesh mesh, Matrix4x4 matrix, Material material)> into)
        {
            was = sink;
            sink = into;
        }

        public void Dispose()
        {
            sink = was;
        }
    }
}
