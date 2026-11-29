namespace Universal_Lift_Structure;

public partial class UniversalLiftStructureMod
{
    private static void DrawDiagnosticsGroup(Listing_Standard listing)
    {
        listing.CheckboxLabeled("ULS_Settings_Diagnostics_Capture".Translate(), ref Settings.captureDiagnostics,
            "ULS_Settings_Diagnostics_Capture_Desc".Translate());
    }
}
