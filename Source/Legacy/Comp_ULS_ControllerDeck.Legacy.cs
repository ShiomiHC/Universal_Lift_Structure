namespace Universal_Lift_Structure;

public partial class Comp_ULS_ControllerDeck
{
    internal bool BackfillAfterLoad()
    {
        return BackfillAfterLoad(parent.Map);
    }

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
}
