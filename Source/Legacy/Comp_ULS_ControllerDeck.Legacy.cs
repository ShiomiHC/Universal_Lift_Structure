namespace Universal_Lift_Structure;

public partial class Comp_ULS_ControllerDeck
{
    internal bool BackfillAfterLoad(Map map)
    {
        if (ExposesWaterWhenLowered || map == null)
        {
            return false;
        }

        TerrainDef foundation = map.terrainGrid.FoundationAt(parent.Position);
        if (foundation == ULS_TerrainDefOf.ULS_LiftBase || foundation is { IsSubstructure: true })
        {
            return false;
        }

        EnsureDeckLaid(map);
        return true;
    }

    private ULS_DisplacedTerrain legacyDisplaced;

    private void ExposeLegacyData()
    {
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            Scribe_Deep.Look(ref legacyDisplaced, "displaced");
        }
    }

    internal bool RefundLegacyDisplacedAfterLoad(Map map)
    {
        ULS_DisplacedTerrain record = legacyDisplaced;
        legacyDisplaced = null;
        if (record?.floor == null || map == null)
        {
            return false;
        }

        RefundTerrain(record.floor, parent.Position, map);
        return true;
    }
}

public class ULS_DisplacedTerrain : IExposable
{
    public TerrainDef floor;

    public ColorDef floorColor;

    public void ExposeData()
    {
        Scribe_Defs.Look(ref floor, "floor");
        Scribe_Defs.Look(ref floorColor, "floorColor");
    }
}
