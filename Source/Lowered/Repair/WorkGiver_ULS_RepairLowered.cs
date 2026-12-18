using Verse.AI;

namespace Universal_Lift_Structure;

public class WorkGiver_ULS_RepairLowered : WorkGiver_Scanner
{
    public override PathEndMode PathEndMode => PathEndMode.Touch;

    public override Danger MaxPathDanger(Pawn pawn) => Danger.Deadly;

    public override bool ShouldSkip(Pawn pawn, bool forced = false) =>
        ULS_ControllerContainerMapComponent.For(pawn.Map).Damaged.Count == 0;

    public override IEnumerable<IntVec3> PotentialWorkCellsGlobal(Pawn pawn)
    {
        var component = ULS_ControllerContainerMapComponent.For(pawn.Map);
        bool floatMenu = FloatMenuMakerMap.makingFor == pawn;
        if (floatMenu)
        {
            component.RefreshRepairs();
        }

        HashSet<IntVec3> seen = new();
        foreach (ULS_LoweredRecord record in component.Damaged)
        {
            if (!Candidate(pawn, record.thing))
            {
                continue;
            }

            if (!floatMenu)
            {
                IntVec3 anchor = ULS_LoweredPlacement.Anchor(record);
                if (seen.Add(anchor))
                {
                    yield return anchor;
                }
                continue;
            }

            foreach (IntVec3 cell in ULS_LoweredPlacement.Footprint(record))
            {
                if (seen.Add(cell))
                {
                    yield return cell;
                }
            }
        }
    }

    public override bool HasJobOnCell(Pawn pawn, IntVec3 c, bool forced = false) =>
        TargetAt(pawn, c, forced) != null;

    public override Job JobOnCell(Pawn pawn, IntVec3 cell, bool forced = false)
    {
        Building building = TargetAt(pawn, cell, forced);
        return building == null ? null : JobMaker.MakeJob(JobDefOf.Repair, building);
    }

    private static bool Candidate(Pawn pawn, Thing thing) => !thing.Destroyed &&
        RepairUtility.PawnCanRepairEver(pawn, thing) && thing.HitPoints < thing.MaxHitPoints;

    internal static IEnumerable<ULS_LoweredRecord> DamagedAt(Map map, IntVec3 cell)
    {
        var component = ULS_ControllerContainerMapComponent.For(map);
        if (component.CoveringAt(cell) is { } current)
        {
            foreach (var record in current)
            {
                if (component.Damaged.Contains(record) && ULS_LoweredPlacement.Footprint(record).Contains(cell))
                {
                    yield return record;
                }
            }
        }

        if (component.StowedAt(cell) is { } stowed)
        {
            foreach (var record in stowed.OrderBy(r => r.stowedTray))
            {
                if (component.Damaged.Contains(record) && ULS_LoweredPlacement.Footprint(record).Contains(cell))
                {
                    yield return record;
                }
            }
        }
    }

    internal static IEnumerable<ULS_LoweredRecord> CandidatesAt(Pawn pawn, IntVec3 cell) =>
        DamagedAt(pawn.Map, cell).Where(record => Candidate(pawn, record.thing));

    internal static bool IsAttachment(Building building) =>
        GenConstruct.BuiltDefOf(building.def) is ThingDef { building.isAttachment: true };

    internal Building TargetAt(Pawn pawn, IntVec3 cell, bool forced)
    {
        Map map = pawn.Map;
        foreach (ULS_LoweredRecord record in CandidatesAt(pawn, cell))
        {
            Building building = (Building)record.thing;
            IntVec3 anchor = ULS_LoweredPlacement.Anchor(record);
            if (pawn.Faction == Faction.OfPlayer && !map.areaManager.Home[anchor])
            {
                JobFailReason.Is(WorkGiver_FixBrokenDownBuilding.NotInHomeAreaTrans);
                continue;
            }

            if (building.IsForbidden(pawn) || !pawn.CanReserve(building, 1, -1, null, forced)
                || map.designationManager.DesignationOn(building, DesignationDefOf.Deconstruct) != null)
            {
                continue;
            }

            if (IsAttachment(building) && !pawn.CanReach(anchor, PathEndMode.OnCell, MaxPathDanger(pawn)))
            {
                continue;
            }

            return building;
        }

        return null;
    }

    internal static string LoweredLabel(Building building) => "ULS_Map_Repair_Lowered".Translate(building.Label);
}
