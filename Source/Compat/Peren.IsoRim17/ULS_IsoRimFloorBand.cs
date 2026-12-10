using System;
using IsoRim;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimFloorBand
{
    internal static int GroundRows(Map map)
    {
        return Floors.GroundRowsOf(map);
    }

    internal static bool OnGround(int groundRows, int z)
    {
        return groundRows <= 0 || z < groundRows;
    }

    internal static bool IsUpper(Map map, IntVec3 c)
    {
        Func<Map, IntVec3, bool, IntVec3> stacked = ULS_FloorCompatHooks.StackedCell;
        return stacked != null && stacked(map, c, false).IsValid;
    }
}
