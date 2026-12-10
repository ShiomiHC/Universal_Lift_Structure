namespace Universal_Lift_Structure;

internal static class ULS_DrawSuppression
{
    internal static bool Held(Thing thing)
    {
        return ULS_HeldSet.IsHeld(thing);
    }

    internal static bool InFlight(Thing thing)
    {
        if (thing is null or Pawn || !ULS_MapComps.TryGet(thing.Map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            return false;
        }

        return thing is Building building && groupComp.RenderView.IsInFlightStructure(building) ||
               groupComp.RenderView.IsPlatformContentInFlight(thing);
    }

    internal static bool PlatformContentInFlight(Thing thing)
    {
        return TryGetPlatformContentRun(thing, out _);
    }

    internal static bool TryGetPlatformContentRun(Thing thing, out ULS_GroupLiftRun run)
    {
        run = null;
        return thing is not (null or Pawn) &&
               ULS_MapComps.TryGet(thing.Map, out ULS_ControllerGroupMapComponent groupComp, out _) &&
               groupComp.RenderView.TryGetPlatformContentRun(thing, out run);
    }

    internal static bool PillarRider(Thing thing)
    {
        return TryGetPillarRiderRun(thing, out _);
    }

    internal static bool TryGetPillarRiderRun(Thing thing, out ULS_GroupLiftRun run)
    {
        run = null;
        return thing is not (null or Pawn) &&
               ULS_MapComps.TryGet(thing.Map, out ULS_ControllerGroupMapComponent groupComp, out _) &&
               groupComp.RenderView.TryGetPillarRiderRun(thing, out run);
    }
}
