namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Graphics), "DrawMeshCore")]
internal static class Patch_CoverDepth_DrawMeshCore
{
    private static bool Prefix(ref Mesh mesh, ref Matrix4x4 matrix, Material material, int layer, int submeshIndex,
        MaterialPropertyBlock properties, int renderQueue)
    {
        if (ULS_DrawCapture.Active)
        {
            ULS_DrawCapture.Take(mesh, matrix, material);
            return false;
        }

        ULS_CoverDepth.Apply(ref matrix);
        return !ULS_PlatformPawnDraw.HasClip || ULS_PlatformPawnDraw.SubmitClipped(ref mesh, ref matrix, material,
            layer, submeshIndex, properties, renderQueue);
    }
}
