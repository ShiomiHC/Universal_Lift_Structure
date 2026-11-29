using LudeonTK;

namespace Universal_Lift_Structure;

public static class ULS_DebugActions
{
    [DebugActionYielder]
    private static IEnumerable<DebugActionNode> ForceAllPoweredYielder()
    {
        yield return new DebugActionNode("ForceAllPowered", DebugActionType.Action,
            () => ULS_PowerSupplyMapComponent.SetDevPowerAll(!ULS_PowerSupplyMapComponent.DevPowerAll))
        {
            category = "ULS_Settings_Tab_Category".Translate(),
            labelGetter = () => "ULS_Dev_AllControllers_ForcePower".Translate(
                (ULS_PowerSupplyMapComponent.DevPowerAll ? "ULS_Dev_Toggle_On" : "ULS_Dev_Toggle_Off").Translate()),
            visibilityGetter = () => Current.ProgramState == ProgramState.Playing
        };
    }
}
