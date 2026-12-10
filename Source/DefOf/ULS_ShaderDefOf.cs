namespace Universal_Lift_Structure;

[DefOf]
public static class ULS_ShaderDefOf
{
    static ULS_ShaderDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(ULS_ShaderDefOf));
    }

    public static ShaderDef ULS_OverhangFlash;
    public static ShaderDef ULS_ScanStripe;
    public static ShaderDef ULS_LiftSunShadowGpu;
    public static ShaderDef ULS_LiftNeighborShadowGpu;
}
