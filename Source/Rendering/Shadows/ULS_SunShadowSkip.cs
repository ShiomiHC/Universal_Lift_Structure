namespace Universal_Lift_Structure;

internal static class ULS_SunShadowSkip
{
    internal static Building NullIfInFlight(Building building)
    {
        return ULS_DrawSuppression.InFlight(building) ? null : building;
    }

    private static bool YieldsToHeld(Building building)
    {
        return ULS_DrawSuppression.Held(building) || ULS_DrawSuppression.InFlight(building);
    }

    internal static Building NullIfHeld(Building building)
    {
        return building != null && YieldsToHeld(building) ? null : building;
    }
}
