namespace Universal_Lift_Structure;

internal static class ULS_LoweredGhostEpoch
{
    internal static int value;

    internal static void Bump()
    {
        value = unchecked(value + 1);
    }
}

internal sealed class ULS_LoweredGhostIndex
{
    private readonly ULS_RefreshGate gate = new();
    private int epoch = -1;
    internal readonly List<Building_LiftController> controllers = new();

    internal void Refresh(ULS_ControllerGroupMapComponent groupComp)
    {
        if (epoch != ULS_LoweredGhostEpoch.value)
        {
            epoch = ULS_LoweredGhostEpoch.value;
            gate.Expire();
        }

        if (!gate.Due(fast: false))
        {
            return;
        }

        controllers.Clear();
        foreach (Building_LiftController controller in groupComp.GetAllControllers())
        {
            if (controller.HasLoweredGhostContent)
            {
                controllers.Add(controller);
            }
        }
    }
}
