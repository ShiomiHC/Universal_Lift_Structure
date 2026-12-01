namespace Universal_Lift_Structure;

public sealed class ULS_ShipContainerCargo : IThingHolder, IExposable
{
    private readonly Building_LiftController carrier;

    private ThingOwner<Thing_ULS_ControllerContainer> containers;

    private IntVec3 takeoffOrigin = IntVec3.Invalid;

    public ULS_ShipContainerCargo(Building_LiftController carrier)
    {
        this.carrier = carrier;
        containers = new ThingOwner<Thing_ULS_ControllerContainer>(this);
    }

    internal Building_LiftController Carrier => carrier;

    internal IntVec3 TakeoffOrigin => takeoffOrigin;

    internal bool IsEmpty => containers.Count == 0;

    internal IReadOnlyList<Thing_ULS_ControllerContainer> Containers => containers.InnerListForReading;

    public IThingHolder ParentHolder => carrier.ParentHolder;

    public ThingOwner GetDirectlyHeldThings() => containers;

    public void GetChildHolders(List<IThingHolder> outChildren)
    {
        ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, containers);
    }

    internal bool Add(Thing_ULS_ControllerContainer container, IntVec3 origin)
    {
        if (!IsEmpty && takeoffOrigin != origin)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_ShipContainerCargo_StaleContents", carrier, containers.Count);
        }

        takeoffOrigin = origin;
        if (!containers.TryAdd(container))
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_ShipContainerCargo_Rejected", container, carrier);
            return false;
        }

        return true;
    }

    internal bool Remove(Thing_ULS_ControllerContainer container) => containers.Remove(container);

    internal void DisposeAll()
    {
        List<Thing_ULS_ControllerContainer> snapshot =
            new List<Thing_ULS_ControllerContainer>(containers.InnerListForReading);
        for (int i = 0; i < snapshot.Count; i++)
        {
            snapshot[i].Destroy();
        }
    }

    public void ExposeData()
    {
        Scribe_Deep.Look(ref containers, "containers", this);
        Scribe_Values.Look(ref takeoffOrigin, "takeoffOrigin", IntVec3.Invalid);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            containers ??= new ThingOwner<Thing_ULS_ControllerContainer>(this);
        }
    }
}
