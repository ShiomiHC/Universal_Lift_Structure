namespace Universal_Lift_Structure;

internal static class ULS_LoweredSubtree
{
    internal static bool TryGetHost(Thing thing, out Thing host)
    {
        host = null;
        IThingHolder holder = thing?.ParentHolder;
        while (holder != null)
        {
            if (holder is ULS_LegacyControllerHolder legacy)
            {
                host = legacy.Controller;
                return true;
            }

            if (holder is Thing parent && parent is IULS_LoweredRecordHost)
            {
                host = parent;
                return true;
            }

            holder = holder.ParentHolder;
        }

        return false;
    }

    internal static Building_LiftController ControllerFor(Thing member) =>
        member?.MapHeld is { } map && ULS_Utility.TryGetControllerAt(map, member.PositionHeld, out Building_LiftController found)
            ? found
            : null;
}
