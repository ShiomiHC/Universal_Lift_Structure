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
            InvalidateGizmoCache();

            if (changed && Spawned)
            {
                if (surfaceEligibilityChanged)
                {
                    GroupComp?.NotifyControllerSurfaceChanged();
                }

                Map.mapDrawer.MapMeshDirty(Position, MapMeshFlagDefOf.Things, regenAdjacentCells: true,
                    regenAdjacentSections: false);
            }
        }
    }

    internal int GetControllerGroupId() => controllerGroupId;
}
