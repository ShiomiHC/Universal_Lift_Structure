namespace Universal_Lift_Structure;

internal static class ULS_ControllerHideHelper
{
    internal static bool ShouldHideController(Building_LiftController controller,
        UniversalLiftStructureSettings settings = null)
    {
        if (controller == null)
        {
            return false;
        }

        bool hasLowered = PresentsNotRaised(controller);

        if (hasLowered && Comp_ULS_ControllerDeck.IsWaterVariant(controller))
        {
            return true;
        }

        settings ??= UniversalLiftStructureMod.Settings;
        if (settings is not { hideControllerWhenLowered: true })
        {
            return false;
        }

        return hasLowered;
    }

    internal static bool PresentsNotRaised(Building_LiftController controller)
    {
        if (controller == null)
        {
            return false;
        }

        return controller.PresentedPhase != ULS_LiftPhase.Raised;
    }
}
