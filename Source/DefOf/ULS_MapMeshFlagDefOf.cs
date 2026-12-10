namespace Universal_Lift_Structure;

[DefOf]
public static class ULS_MapMeshFlagDefOf
{
    static ULS_MapMeshFlagDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(ULS_MapMeshFlagDefOf));
    }

    public static MapMeshFlagDef ULS_ControllerGlow;
    public static MapMeshFlagDef ULS_LoweredGhosts;
    public static MapMeshFlagDef ULS_ControllerLook;
}
