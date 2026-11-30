namespace Universal_Lift_Structure;

public partial class UniversalLiftStructureMod
{
    private static void DrawDebugGroup(Listing_Standard listing)
    {
        listing.CheckboxLabeled("ULS_Settings_Debug_PowerWithoutDrive".Translate(), ref Settings.liftPowerWithoutDrive,
            "ULS_Settings_Debug_PowerWithoutDrive_Desc".Translate());
        listing.CheckboxLabeled("ULS_Settings_Diagnostics_Capture".Translate(), ref Settings.captureDiagnostics,
            "ULS_Settings_Diagnostics_Capture_Desc".Translate());
    }
}
