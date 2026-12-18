namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    internal int ControllerGroupId
    {
        get => controllerGroupId;
        set
        {
            bool changed = controllerGroupId != value;
            bool surfaceEligibilityChanged = (controllerGroupId >= 1) != (value >= 1);
            InvalidateGizmoCache();
            controllerGroupId = value;
            if (changed)
            {
                InvalidatePassage();
            }

            InvalidateGizmoCache();

            if (changed && Spawned && surfaceEligibilityChanged)
            {
                GroupComp?.NotifyControllerSurfaceChanged();
            }
        }
    }

    internal int GetControllerGroupId() => controllerGroupId;
}
