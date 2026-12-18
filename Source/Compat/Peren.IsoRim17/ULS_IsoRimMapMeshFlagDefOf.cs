using RimWorld;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[DefOf]
public static class ULS_IsoRimMapMeshFlagDefOf
{
    static ULS_IsoRimMapMeshFlagDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(ULS_IsoRimMapMeshFlagDefOf));
    }

    public static MapMeshFlagDef ULS_LiftShaftFixtures;

    public static MapMeshFlagDef ULS_LiftShaftWalls;
    public static MapMeshFlagDef ULS_RuinPits;
}
