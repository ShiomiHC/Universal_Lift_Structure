namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Graphics), "DrawMeshCore")]
internal static class Patch_CoverDepth_DrawMeshCore
{
    private static void Prefix(ref Matrix4x4 matrix)
    {
        ULS_CoverDepth.Apply(ref matrix);
    }
}
