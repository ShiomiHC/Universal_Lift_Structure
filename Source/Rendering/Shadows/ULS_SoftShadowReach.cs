namespace Universal_Lift_Structure;

internal static class ULS_SoftShadowReach
{
    internal static readonly float CastMaxX =
        Math.Max(GenCelestial.ShadowMaxLengthDay, GenCelestial.ShadowMaxLengthNight);

    internal static readonly float CastMaxSouth = 1.5f + 2.5f * CastMaxX * CastMaxX / 100f;

    private const int CasterMargin = 3;

    internal static void DirtyAround(Map map, IntVec3 cell)
    {
        int reachX = (int)MathF.Ceiling(CastMaxX) + CasterMargin;
        int reachNorth = (int)MathF.Ceiling(CastMaxSouth) + CasterMargin;
        CellRect rect = CellRect.FromLimits(cell.x - reachX, cell.z - CasterMargin, cell.x + reachX,
            cell.z + reachNorth).ClipInsideMap(map);
        ULS_RenderDirty dirty = map.GetComponent<ULS_ControllerGroupMapComponent>()?.Dirty;
        for (int sx = rect.minX / Section.Size; sx <= rect.maxX / Section.Size; sx++)
        {
            for (int sz = rect.minZ / Section.Size; sz <= rect.maxZ / Section.Size; sz++)
            {
                IntVec3 origin = new(sx * Section.Size, 0, sz * Section.Size);
                map.mapDrawer.MapMeshDirty(origin, MapMeshFlagDefOf.Things);
                dirty?.WholeHeld(origin);
            }
        }
    }
}
