namespace Universal_Lift_Structure;

internal sealed class ULS_LegacyControllerHolder : IThingHolder
{
    internal ULS_LegacyControllerHolder(Building_LiftController controller)
    {
        Controller = controller;
    }

    internal Building_LiftController Controller { get; }

    public IThingHolder ParentHolder => Controller.ParentHolder;

    public ThingOwner GetDirectlyHeldThings() => Controller.LegacyContainer;

    public void GetChildHolders(List<IThingHolder> outChildren)
    {
        if (Controller.LegacyContainer is { } container)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, container);
        }
    }
}
