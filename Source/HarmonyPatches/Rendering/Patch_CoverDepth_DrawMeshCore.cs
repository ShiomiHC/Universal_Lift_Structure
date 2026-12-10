namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Graphics), "DrawMeshCore")]
internal static class Patch_CoverDepth_DrawMeshCore
{
    private static bool Prefix(Mesh mesh, ref Matrix4x4 matrix, Material material)
    {
        if (ULS_DrawCapture.Active)
        {
            ULS_DrawCapture.Take(mesh, matrix, material);
            return false;
        }

        ULS_CoverDepth.Apply(ref matrix);
        return true;
    }
}
