using System.Runtime.CompilerServices;
using Universal_Lift_Structure;
using Verse;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

internal static class ULS_VehiclePortalSnapshot
{
    private static readonly ConditionalWeakTable<Map, bool[]> PortalsByMap = new();

    internal static bool IsPortal(Map map, IntVec3 cell)
    {
        return PortalsByMap.TryGetValue(map, out bool[] portals) &&
               portals[map.cellIndices.CellToIndex(cell)];
    }

    internal static bool Stale(Map map, IntVec3 cell)
    {
        return !PortalsByMap.TryGetValue(map, out bool[] portals) ||
               portals[map.cellIndices.CellToIndex(cell)] != ULS_PassageRules.EvaluateAsWall(map, cell).Portal;
    }

    internal static string Describe(Map map, IntVec3 cell)
    {
        return PortalsByMap.TryGetValue(map, out bool[] portals)
            ? portals[map.cellIndices.CellToIndex(cell)].ToString()
            : ULS_LogText.Format("ULS_Log_Frag_Vehicle_PortalNotBuilt");
    }

    internal static void Refresh(Map map, IntVec3 cell)
    {
        if (!PortalsByMap.TryGetValue(map, out bool[] portals))
        {
            Build(map);
            return;
        }

        portals[map.cellIndices.CellToIndex(cell)] = ULS_PassageRules.EvaluateAsWall(map, cell).Portal;
    }

    internal static void Build(Map map)
    {
        var portals = new bool[map.cellIndices.NumGridCells];
        foreach (IntVec3 cell in map.AllCells)
        {
            portals[map.cellIndices.CellToIndex(cell)] = ULS_PassageRules.EvaluateAsWall(map, cell).Portal;
        }

        PortalsByMap.AddOrUpdate(map, portals);
    }
}
