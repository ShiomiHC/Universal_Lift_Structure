namespace Universal_Lift_Structure;

public partial class UniversalLiftStructureSettings
{
    private static void ReadLegacyDefaults(out bool liftSoundDefault, out bool pawnsCorpsesItemsDefault)
    {
        bool mute = false;
        bool pawnsAndItems = true;
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            Scribe_Values.Look(ref mute, "muteLiftSound", false);
            Scribe_Values.Look(ref pawnsAndItems, "lowerPlatformPawnsAndItems", true);
        }

        liftSoundDefault = !mute;
        pawnsCorpsesItemsDefault = pawnsAndItems;
    }

    private static ULS_LiftControlMode ParseLiftControlMode(string modeName)
    {
        switch (modeName)
        {
            case null:
            case "":
            case "Remote":
                return ULS_LiftControlMode.Remote;
            case "Console":
            case "Manual":
            case "Operator":
                return ULS_LiftControlMode.Operator;
            default:
                ULS_LogText.Report("ULS_Log_Warning_Save_Settings_LegacyUnknownControlMode", modeName);
                return ULS_LiftControlMode.Operator;
        }
    }
}
