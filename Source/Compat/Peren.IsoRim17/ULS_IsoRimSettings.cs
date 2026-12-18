using System;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimSettings : ModSettings
{
    internal bool overhangByModel = true;

    internal bool trayShotsByModel = true;

    internal bool overhangNoticeShown;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref overhangByModel, "overhangByModel", true);
        Scribe_Values.Look(ref trayShotsByModel, "trayShotsByModel", true);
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

    internal static void SetTrayShotsByModel(bool value)
    {
        if (Settings.trayShotsByModel != value)
        {
            Settings.trayShotsByModel = value;
            ULS_IsoRimTrayShots.Invalidate();
        }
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

    private const string MechanicsRowKey = "ULS_Settings_Mechanics_ByIsoRimModel";

    internal override string Title => "IsoRim";

    internal override void DrawCompatGroup(Listing_Standard listing)
    {
        DrawOverhangByModel(UniversalLiftStructureMod.IndentedRow(listing), "ULS_Settings_Compat_OverhangByModel");
        DrawTrayShotsByModel(UniversalLiftStructureMod.IndentedRow(listing), "ULS_Settings_Compat_TrayShotsByModel");
    }

    internal override void DrawSlot(ULS_CompatSettingsSlot slot, Listing_Standard listing)
    {
        Rect rect = UniversalLiftStructureMod.IndentedRow(listing);
        rect.xMin += UniversalLiftStructureMod.SectionIndent;
        switch (slot)
        {
            case ULS_CompatSettingsSlot.OverhangSupport:
                DrawOverhangByModel(rect, MechanicsRowKey);
                break;
            case ULS_CompatSettingsSlot.WellBlocksShots:
                bool disabled = !UniversalLiftStructureMod.Settings.wellBlocksShots;
                GUI.color = disabled ? Color.gray : Color.white;
                DrawTrayShotsByModel(rect, MechanicsRowKey, disabled);
                GUI.color = Color.white;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(slot), slot, null);
        }
    }

    internal override void ResetToDefault()
    {
        ULS_IsoRimMod.SetOverhangByModel(true);
        ULS_IsoRimMod.SetTrayShotsByModel(true);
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

    private static void DrawTrayShotsByModel(Rect rect, string labelKey, bool disabled = false)
    {
        bool value = ULS_IsoRimMod.Settings.trayShotsByModel;
        Widgets.CheckboxLabeled(rect, labelKey.Translate(), ref value, disabled: disabled);
        TooltipHandler.TipRegion(rect, "ULS_Settings_Compat_TrayShotsByModel_Desc".Translate(ModelSettingKey.Translate()));
        ULS_IsoRimMod.SetTrayShotsByModel(value);
    }
}
