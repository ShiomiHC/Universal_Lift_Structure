namespace Universal_Lift_Structure;

[DefOf]
public static class ULS_TerrainAffordanceDefOf
{
    static ULS_TerrainAffordanceDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(ULS_TerrainAffordanceDefOf));
    }

    public static TerrainAffordanceDef ULS_WaterOrBridgeable;
}
