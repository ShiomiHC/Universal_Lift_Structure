namespace Universal_Lift_Structure;

public enum ULS_LegacyLiftRequestType
{
    RaiseGroup,
    LowerGroup
}

public class ULS_LegacyLiftRequest : IExposable
{
    public ULS_LegacyLiftRequestType type;
    public Building_LiftController controller;

    public IntVec3 startCell = IntVec3.Invalid;

    public ULS_LegacyLiftRequest()
    {
    }

    public ULS_LegacyLiftRequest(ULS_LegacyLiftRequestType type, Building_LiftController controller, IntVec3 startCell)
    {
        this.type = type;
        this.controller = controller;
        this.startCell = startCell;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref type, "type");
        Scribe_References.Look(ref controller, "controller");
        Scribe_Values.Look(ref startCell, "startCell", IntVec3.Invalid);
    }
}
