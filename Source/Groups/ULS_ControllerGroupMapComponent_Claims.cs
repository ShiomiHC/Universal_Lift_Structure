using Verse.AI;

namespace Universal_Lift_Structure;

public partial class ULS_ControllerGroupMapComponent
{
    public bool IsGroupClaimed(int groupId)
    {
        if (groupId < 1 || map == null)
        {
            return false;
        }

        foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
        {
            if (TryGetClaims(pawn, out int controllerGroupId, out List<int> consoleGroupIds) &&
                (controllerGroupId == groupId || consoleGroupIds != null && consoleGroupIds.Contains(groupId)))
            {
                return true;
            }
        }

        return false;
    }

    private void CollectClaimedGroupIds(HashSet<int> into)
    {
        into.Clear();
        if (map == null)
        {
            return;
        }

        foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
        {
            if (!TryGetClaims(pawn, out int controllerGroupId, out List<int> consoleGroupIds))
            {
                continue;
            }

            if (consoleGroupIds != null)
            {
                into.UnionWith(consoleGroupIds);
            }
            else
            {
                into.Add(controllerGroupId);
            }
        }
    }

    private static bool TryGetClaims(Pawn pawn, out int controllerGroupId, out List<int> consoleGroupIds)
    {
        controllerGroupId = 0;
        consoleGroupIds = null;
        Job job = pawn.CurJob;
        if (job?.def != ULS_JobDefOf.ULS_OperateLiftController)
        {
            return false;
        }

        if (job.targetA.Thing is Building_LiftController controller)
        {
            controllerGroupId = controller.ControllerGroupId;
            return true;
        }

        if (pawn.jobs.curDriver is JobDriver_ULS_OperateLiftController driver && driver.claimedGroupIds != null)
        {
            consoleGroupIds = driver.claimedGroupIds;
            return true;
        }

        return false;
    }

    public bool HasUnclaimedPendingGroup()
    {
        using var _ = new PooledList<int>(out var groupIds);
        GetUnclaimedPendingGroups(groupIds);
        return groupIds.Count > 0;
    }

    public void GetUnclaimedPendingGroups(List<int> outGroupIds)
    {
        GetPendingGroups(outGroupIds, null, null);
    }

    internal void GetPendingGroups(List<int> outUnclaimedIds, List<int> outBlockedIds,
        List<ULS_GroupLiftVerdict> outBlockedVerdicts)
    {
        outUnclaimedIds?.Clear();
        outBlockedIds?.Clear();
        outBlockedVerdicts?.Clear();
        using var _wanted = new PooledList<int>(out var wantedGroupIds);
        Intents.CollectWantedGroupIds(wantedGroupIds);
        using var _ = new PooledHashSet<int>(out var claimedGroupIds);
        bool claimsCollected = false;
        foreach (int groupId in wantedGroupIds)
        {
            ULS_GroupPendingState state = Intents.GetGroupPendingState(groupId, out ULS_GroupLiftVerdict verdict);
            if (state == ULS_GroupPendingState.Awaiting)
            {
                if (outUnclaimedIds == null)
                {
                    continue;
                }

                if (!claimsCollected)
                {
                    CollectClaimedGroupIds(claimedGroupIds);
                    claimsCollected = true;
                }

                if (!claimedGroupIds.Contains(groupId))
                {
                    outUnclaimedIds.Add(groupId);
                }

                continue;
            }

            if (state == ULS_GroupPendingState.Blocked && outBlockedIds != null)
            {
                outBlockedIds.Add(groupId);
                outBlockedVerdicts?.Add(verdict);
            }
        }
    }
}
