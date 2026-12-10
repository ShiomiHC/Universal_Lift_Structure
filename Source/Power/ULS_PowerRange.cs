namespace Universal_Lift_Structure;

internal static class ULS_PowerRange
{
    internal static void CollectRadiusCells(CellRect footprint, float radius, Map map, List<IntVec3> into)
    {
        CellRect outer = footprint.ExpandedBy((int)MathF.Floor(radius)).ClipInsideMap(map);
        foreach (IntVec3 cell in outer)
        {
            if (InRadius(footprint, radius, cell))
            {
                into.Add(cell);
            }
        }
    }

    internal static bool InRadius(CellRect footprint, float radius, IntVec3 cell)
    {
        if (footprint.Contains(cell))
        {
            return false;
        }

        int dx = cell.x - Math.Clamp(cell.x, footprint.minX, footprint.maxX);
        int dz = cell.z - Math.Clamp(cell.z, footprint.minZ, footprint.maxZ);
        return dx * dx + dz * dz <= radius * radius;
    }
}
