using Universal_Lift_Structure;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

internal sealed class ULS_VehicleSettings : ModSettings
{
    internal bool repairRegionUpdates = true;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref repairRegionUpdates, "repairRegionUpdates", true);
    }
}

internal sealed class ULS_VehicleMod : Mod
{
    internal static ULS_VehicleSettings Settings;

    public ULS_VehicleMod(ModContentPack content) : base(content)
    {
        Settings = GetSettings<ULS_VehicleSettings>();
        ULS_CompatSettings.Register(new ULS_VehicleSettingsSection());
    }
}

internal sealed class ULS_VehicleSettingsSection : ULS_CompatSettingsSection
{
    internal override string Title => "ULS_Settings_Compat_VehicleFramework".Translate();

    internal override void DrawCompatGroup(Listing_Standard listing)
    {
        Rect rect = UniversalLiftStructureMod.IndentedRow(listing);
        bool attachable = ULS_VehicleRegionRepair.Attachable;

        bool value = attachable && ULS_VehicleMod.Settings.repairRegionUpdates;
        Widgets.CheckboxLabeled(rect, "ULS_Settings_Compat_VehicleRegionRepair".Translate(), ref value, disabled: !attachable);
        TooltipHandler.TipRegion(rect, Tip(attachable));
        if (attachable)
        {
            ULS_VehicleMod.Settings.repairRegionUpdates = value;
        }
    }

    internal static string Tip(bool attachable)
    {
        string tip = "ULS_Settings_Compat_VehicleRegionRepair_Desc".Translate();
        return attachable ? tip : tip + "\n\n" + "ULS_Settings_Compat_VehicleRegionRepair_Unavailable".Translate();
    }

    internal override void DrawSlot(ULS_CompatSettingsSlot slot, Listing_Standard listing)
    {
    }

    internal override void ResetToDefault()
    {
        ULS_VehicleMod.Settings.repairRegionUpdates = true;
    }

    internal override void Write()
    {
        ULS_VehicleMod.Settings.Write();
    }
}
