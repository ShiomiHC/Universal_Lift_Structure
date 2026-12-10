namespace Universal_Lift_Structure;

[ULS_PresentationPatch]
[HarmonyPatch(typeof(Graphic), nameof(Graphic.TryGetTextureAtlasReplacementInfo))]
internal static class Patch_DrawCapture_AtlasReplacement
{
    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(Graphic), nameof(Graphic.TryGetTextureAtlasReplacementInfo)) == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_OwnDraw_AtlasMissing",
                ULS_LogLocate.VanillaMember("Graphic.TryGetTextureAtlasReplacementInfo"));
            return false;
        }

        return true;
    }

    private static bool Prefix(Material mat, ref Material material, ref Vector2[] uvs, ref Color32 vertexColor,
        ref bool __result)
    {
        if (!ULS_DrawCapture.UsesSourceMaterials)
        {
            return true;
        }

        material = mat;
        uvs = null;
        vertexColor = new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue);
        __result = false;
        return false;
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(OverlayDrawer), nameof(OverlayDrawer.DrawOverlay))]
internal static class Patch_DrawCapture_StatusOverlay
{
    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(OverlayDrawer), nameof(OverlayDrawer.DrawOverlay)) == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_OwnDraw_OverlayMissing",
                ULS_LogLocate.VanillaMember("OverlayDrawer.DrawOverlay"));
            return false;
        }

        return true;
    }

    private static bool Prefix() => !ULS_DrawCapture.Active;
}
