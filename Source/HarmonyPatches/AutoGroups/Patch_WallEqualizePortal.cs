namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(RoomTempTracker), "RegenerateEqualizeCells")]
public static class Patch_WallEqualizePortal
{
    public static void Postfix(Map map, Room ___room, List<IntVec3> ___equalizeCells)
    {
        using var pooled = new PooledHashSet<IntVec3>(out var judged);
        foreach (Region region in ___room.Regions)
        {
            for (int i = 0; i < region.links.Count; i++)
            {
                Region beyond = region.links[i].GetOtherRegion(region);
                if (ULS_PassageRules.TryGetPortalPassage(beyond, out ULS_CellPassage passage) &&
                    judged.Add(passage.controller.Position) &&
                    passage.controller.Position.GetEdifice(map) != null)
                {
                    AddCellsAcross(map, passage.controller.Position, ___room, ___equalizeCells);
                }
            }
        }
    }

    private static void AddCellsAcross(Map map, IntVec3 portal, Room room, List<IntVec3> equalizeCells)
    {
        foreach (IntVec3 direction in GenAdj.CardinalDirections)
        {
            IntVec3 near = portal - direction;
            IntVec3 far = portal + direction;
            if (near.InBounds(map) && near.GetRoom(map) == room &&
                far.InBounds(map) && far.GetRoom(map) != room && !TouchesRoom(map, far, room))
            {
                equalizeCells.Add(far);
            }
        }
    }

    private static bool TouchesRoom(Map map, IntVec3 cell, Room room)
    {
        foreach (IntVec3 direction in GenAdj.CardinalDirections)
        {
            if ((cell + direction).GetRoom(map) == room)
            {
                return true;
            }
        }

        return false;
    }
}
