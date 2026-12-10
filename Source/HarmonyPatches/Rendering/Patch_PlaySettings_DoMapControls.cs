namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(PlaySettings), "DoMapControls")]
public static class Patch_PlaySettings_DoMapControls
{
    public static void Postfix(PlaySettings __instance, WidgetRow row)
    {
        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        if (settings is null)
        {
            return;
        }


        bool enableBefore = settings.showLiftOverview;
        bool enableValue = enableBefore;

        row.ToggleableIcon(
            ref enableValue,
            ULS_Textures.OverlayDisplayMasterToggle,
            "ULS_Map_LiftOverview_Toggle_Desc".Translate(),
            SoundDefOf.Mouseover_ButtonToggle);

        if (enableValue != enableBefore)
        {
            ULS_SettingsEffects.Mutate(s => s.showLiftOverview = enableValue);
            settings.Write();
        }
    }
}