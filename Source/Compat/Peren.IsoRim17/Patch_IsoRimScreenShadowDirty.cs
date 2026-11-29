using HarmonyLib;
using IsoRim;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class Patch_IsoRimScreenShadowDirty
{
    private static void Prefix()
    {
        ULS_IsoRimLiftPresenter.Instance.DirtyScreenShadows();
    }
}
