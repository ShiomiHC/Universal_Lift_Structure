using Verse.Profile;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(MemoryUtility), nameof(MemoryUtility.ClearAllMapsAndWorld))]
public static class Patch_MemoryUtility_ClearAllMapsAndWorld
{
    public static void Postfix()
    {
        ULS_LiftClipRenderer.ClearMeshCache();
        Patch_SelectionDrawer_DrawSelectionOverlays.ClearStaticCaches();
    }
}
