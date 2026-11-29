namespace Universal_Lift_Structure;

[DefOf]
public static class ULS_TerrainDefOf
{
    static ULS_TerrainDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(ULS_TerrainDefOf));
    }

    public static TerrainDef ULS_LiftBase;
}
