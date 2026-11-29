using Verse.AI;

namespace Universal_Lift_Structure;

public class WorkGiver_ULS_OperateLiftController : WorkGiver_Scanner
{
    public override bool ShouldSkip(Pawn pawn, bool forced = false)
    {
        if (UniversalLiftStructureMod.Settings?.liftControlMode == ULS_LiftControlMode.Remote)
        {
            return true;
        }

        ULS_ControllerGroupMapComponent groupComp =
            pawn.Map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null)
        {
            return true;
        }

        if (!forced)
        {
            return !groupComp.HasUnclaimedPendingGroup();
        }

        using var _1 = new PooledList<int>(out var unclaimedIds);
        using var _2 = new PooledList<int>(out var blockedIds);
        groupComp.GetPendingGroups(unclaimedIds, blockedIds, null);
        return unclaimedIds.Count == 0 && blockedIds.Count == 0;
    }

    public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
    {
        ULS_ControllerGroupMapComponent groupComp =
            pawn.Map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null)
        {
            yield break;
        }

        List<int> pendingGroupIds = new List<int>();
        List<int> blockedGroupIds = FloatMenuMakerMap.makingFor == pawn ? new List<int>() : null;
        groupComp.GetPendingGroups(pendingGroupIds, blockedGroupIds, null);
        bool anyController = false;
        foreach (Building_LiftController controller in GroupControllers(pawn.Map, groupComp, pendingGroupIds))
        {
            anyController = true;
            yield return controller;
        }

        if (blockedGroupIds != null)
        {
            foreach (Building_LiftController controller in GroupControllers(pawn.Map, groupComp, blockedGroupIds))
            {
                anyController = true;
                yield return controller;
            }
        }

        if (!anyController)
        {
            yield break;
        }

        ThingDef consoleDef = ULS_ThingDefOf.ULS_LiftConsole;
        if (consoleDef == null)
        {
            yield break;
        }

        foreach (Thing thing in pawn.Map.listerThings.ThingsOfDef(consoleDef))
        {
            if (thing.Faction == Faction.OfPlayer)
            {
                yield return thing;
            }
        }
    }

    private static IEnumerable<Building_LiftController> GroupControllers(Map map,
        ULS_ControllerGroupMapComponent groupComp, List<int> groupIds)
    {
        foreach (int groupId in groupIds)
        {
            if (!groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells) ||
                cells is not { Count: > 0 })
            {
                continue;
            }

            foreach (IntVec3 cell in cells)
            {
                if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
                {
                    yield return controller;
                }
            }
        }
    }

    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        ULS_ControllerGroupMapComponent groupComp =
            pawn.Map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null)
        {
            return false;
        }

        if (t is Building_LiftController controller)
        {
            int groupId = controller.ControllerGroupId;
            ULS_ControllerGroupMapComponent.GroupPendingState state =
                groupComp.GetGroupPendingState(groupId, out ULS_GroupLiftVerdict verdict);
            if (state == ULS_ControllerGroupMapComponent.GroupPendingState.Blocked)
            {
                if (forced)
                {
                    JobFailReason.Is(Building_LiftController.GetDisableReasonString(verdict));
                }

                return false;
            }

            if (state != ULS_ControllerGroupMapComponent.GroupPendingState.Awaiting ||
                groupComp.IsGroupClaimed(groupId))
            {
                return false;
            }

            if (!controller.LiftPowerAvailable)
            {
                return false;
            }

            return pawn.CanReserve(t, 1, -1, null, forced);
        }

        if (t.TryGetComp<Comp_ULS_LiftConsole>() is { } console)
        {
            if (t.Faction != Faction.OfPlayer)
            {
                return false;
            }

            using var _1 = new PooledList<int>(out var unclaimedIds);
            using var _2 = new PooledList<int>(out var blockedIds);
            using var _3 = new PooledList<ULS_GroupLiftVerdict>(out var blockedVerdicts);
            groupComp.GetPendingGroups(unclaimedIds, blockedIds, blockedVerdicts);
            if (unclaimedIds.Count == 0 && blockedIds.Count == 0)
            {
                return false;
            }

            if (!ULS_PowerSupplyMapComponent.DevPowerAll && console.PowerTraderComp is { PowerOn: false })
            {
                if (forced)
                {
                    JobFailReason.Is("NoPower".Translate());
                }

                return false;
            }

            if (unclaimedIds.Count == 0)
            {
                if (forced)
                {
                    JobFailReason.Is(blockedIds.Count == 1
                        ? Building_LiftController.GetDisableReasonString(blockedVerdicts[0])
                        : "ULS_Reason_Console_GroupsCannotLift".Translate(blockedIds.Count).Resolve());
                }

                return false;
            }

            return pawn.CanReserve(t, 1, -1, null, forced);
        }

        return false;
    }

    public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        return JobMaker.MakeJob(ULS_JobDefOf.ULS_OperateLiftController, t);
    }
}
