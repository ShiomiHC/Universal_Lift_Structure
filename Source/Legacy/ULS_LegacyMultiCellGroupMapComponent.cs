namespace Universal_Lift_Structure;

public class ULS_LegacyMultiCellGroupMapComponent : MapComponent
{
    internal List<ULS_LegacyMultiCellGroupRecord> groupRecords = new();

    public ULS_LegacyMultiCellGroupMapComponent(Map map)
        : base(map)
    {
    }

    public override void ExposeData()
    {
        base.ExposeData();
        if (Scribe.mode != LoadSaveMode.Saving)
        {
            Scribe_Collections.Look(ref groupRecords, "ulsMultiCellGroups", LookMode.Deep);
        }

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            groupRecords = new List<ULS_LegacyMultiCellGroupRecord>();
        }
    }
}
