using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimSettings : ModSettings
{
    internal bool overhangByModel = true;

    internal bool overhangNoticeShown;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref overhangByModel, "overhangByModel", true);
        Scribe_Values.Look(ref overhangNoticeShown, "overhangNoticeShown");
    }
}

internal sealed class ULS_IsoRimMod : Mod
{
    internal static ULS_IsoRimSettings Settings;

    public ULS_IsoRimMod(ModContentPack content) : base(content)
    {
        Settings = GetSettings<ULS_IsoRimSettings>();
        ULS_CompatSettings.Register(new ULS_IsoRimSettingsSection());
    }

    internal static void SetOverhangByModel(bool value)
    {
        if (Settings.overhangByModel == value)
        {
            return;
        }

        Settings.overhangByModel = value;
        ULS_SettingsEffects.InvalidateGizmoCachesForAllControllers();
    }
}

internal sealed class ULS_IsoRimSettingsSection : ULS_CompatSettingsSection
{
    internal const string ModelSettingKey = "R3D_Settings_Models3D";

    internal override string Title => "IsoRim";

    internal override void DrawCompatGroup(Listing_Standard listing)
    {
        DrawOverhangByModel(UniversalLiftStructureMod.IndentedRow(listing), "ULS_Settings_Compat_OverhangByModel");
    }

    internal override void DrawSlot(ULS_CompatSettingsSlot slot, Listing_Standard listing)
    {
        if (slot == ULS_CompatSettingsSlot.OverhangSupport)
        {
            Rect rect = UniversalLiftStructureMod.IndentedRow(listing);
            rect.xMin += UniversalLiftStructureMod.SectionIndent;
            DrawOverhangByModel(rect, "ULS_Settings_Lowering_OverhangByModel");
        }
    }

    internal override void ResetToDefault()
    {
        ULS_IsoRimMod.SetOverhangByModel(true);
    }

    internal override void Write()
    {
        ULS_IsoRimMod.Settings.Write();
    }

    private static void DrawOverhangByModel(Rect rect, string labelKey)
    {
        bool value = ULS_IsoRimMod.Settings.overhangByModel;
        Widgets.CheckboxLabeled(rect, labelKey.Translate(), ref value);
        TooltipHandler.TipRegion(rect, "ULS_Settings_Compat_OverhangByModel_Desc".Translate(ModelSettingKey.Translate()));
        ULS_IsoRimMod.SetOverhangByModel(value);
    }
}
