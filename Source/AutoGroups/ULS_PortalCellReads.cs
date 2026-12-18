namespace Universal_Lift_Structure;

public static class ULS_PortalCellReads
{
    public static bool Walkable(IntVec3 c, Map map) =>
        GenGrid.Walkable(c, map) && !Solid(c, map);

    public static bool WalkableBy(IntVec3 c, Map map, Pawn pawn) =>
        GenGrid.WalkableBy(c, map, pawn) && !Solid(c, map);

    public static bool WalkableByAny(IntVec3 c, Map map) =>
        GenGrid.WalkableByAny(c, map) && !Solid(c, map);

    public static bool StayWalkable(IntVec3 c, Map map) =>
        GenGrid.Walkable(c, map) && Stay(c, map);

    public static bool StayWalkableBy(IntVec3 c, Map map, Pawn pawn) =>
        GenGrid.WalkableBy(c, map, pawn) && Stay(c, map, forPawn: true);

    public static bool StayWalkableByFenceBlocked(IntVec3 c, Map map) =>
        GenGrid.WalkableByFenceBlocked(c, map) && Stay(c, map);

    public static bool PassableBy(IntVec3 c, Map map, Pawn pawn) =>
        GenGrid.WalkableBy(c, map, pawn) &&
        ULS_PassageRules.Evaluate(map, c).ForPawn(pawn).kind != ULS_PawnPassageKind.Blocked;

    public static Thing DoorOrPortal(IntVec3 c, Map map) =>
        (Thing)c.GetDoor(map) ?? PortalAt(c, map);

    public static bool PushFireHeat(IntVec3 c, Map map, float energy)
    {
        if (c.GetDoor(map) == null && PortalAt(c, map) != null && c.ContainsStaticFire(map))
        {
            energy *= 0.15f;
        }

        return GenTemperature.PushHeat(c, map, energy);
    }

    internal static Building_LiftController PortalAt(IntVec3 c, Map map)
    {
        ULS_CellPassage passage = ULS_PassageRules.Evaluate(map, c);
        return passage.Portal ? passage.controller : null;
    }

    private static bool Solid(IntVec3 c, Map map) => ULS_PassageRules.Evaluate(map, c).SolidInWalkable;

    private static bool Stay(IntVec3 c, Map map, bool forPawn = false)
    {
        ULS_CellPassage passage = ULS_PassageRules.Evaluate(map, c);
        return !(forPawn && passage.noStanding) && !passage.SolidInWalkable && (!passage.Portal || passage.FreePassage);
    }
}
