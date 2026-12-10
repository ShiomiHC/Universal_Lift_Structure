namespace Universal_Lift_Structure;

internal sealed class ULS_MapForget
{
    internal readonly Map map;

    internal ULS_MapForget(Map map)
    {
        this.map = map;
    }

    internal bool OwnsRun(ULS_GroupLiftRun run)
    {
        return run.owner.map == map;
    }

    internal bool OwnsThing(Thing thing)
    {
        return thing.Discarded || thing.MapHeld == map;
    }

    internal IEnumerable<ULS_GroupLiftRun> RunsOfMap =>
        map.GetComponent<ULS_ControllerGroupMapComponent>()?.LiftRuns.InFlightLiftRuns ?? Enumerable.Empty<ULS_GroupLiftRun>();
}
