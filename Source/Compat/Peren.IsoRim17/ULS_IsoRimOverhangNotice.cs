using HarmonyLib;
using RimWorld;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimOverhangNotice
{
    internal static void ShowOnce()
    {
        ULS_IsoRimSettings settings = ULS_IsoRimMod.Settings;
        if (settings.overhangNoticeShown)
        {
            return;
        }

        settings.overhangNoticeShown = true;
        settings.Write();
        Find.WindowStack.Add(new Dialog_MessageBox(
            "ULS_Dialog_OverhangByModel_Notice".Translate(ULS_IsoRimSettingsSection.ModelSettingKey.Translate())));
    }
}

[HarmonyPatch(typeof(MainMenuDrawer), nameof(MainMenuDrawer.Init))]
internal static class Patch_IsoRimMainMenuNotice
{
    private static void Postfix()
    {
        ULS_IsoRimOverhangNotice.ShowOnce();
    }
}
