namespace Universal_Lift_Structure;

public class CompProperties_ULS_LiftConsole : CompProperties
{
    public CompProperties_ULS_LiftConsole()
    {
        compClass = typeof(Comp_ULS_LiftConsole);
    }
}

public class Comp_ULS_LiftConsole : ThingComp
{
    private CompPowerTrader cachedPowerComp;

    public CompProperties_ULS_LiftConsole Props => (CompProperties_ULS_LiftConsole)props;

    public CompPowerTrader PowerTraderComp
    {
        get
        {
            cachedPowerComp ??= parent.GetComp<CompPowerTrader>();

            return cachedPowerComp;
        }
    }

    public void NotifyOperated(List<int> groupIds)
    {
        Map map = parent?.Map;
        if (map == null)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null)
        {
            return;
        }

        using var _ = new PooledList<(int groupId, ULS_GroupLiftVerdict verdict)>(out var rejected);
        using var _2 = new PooledList<(int groupId, (IntVec3 cell, Thing blocker) firstHit)>(out var mayHold);
        foreach (int groupId in groupIds)
        {
            if (!groupComp.Intents.IsGroupAwaitingOperator(groupId))
            {
                continue;
            }

            groupComp.Intents.AuthorizeGroupIntent(groupId);
            if (!groupComp.Intents.TryExecuteGroupIntentWithVerdict(groupId, showMessage: false, out ULS_GroupLiftVerdict verdict))
            {
                if (verdict != null)
                {
                    rejected.Add((groupId, verdict));
                }

                continue;
            }

            if (!groupComp.LiftRuns.HasActiveLiftInGroup(groupId, ULS_LiftActionRequest.Raise))
            {
                continue;
            }

            TmpConsoleHoldHits.Clear();
            groupComp.Commands.CollectRaiseHoldPreview(groupId, TmpConsoleHoldHits);
            if (TmpConsoleHoldHits.Count > 0)
            {
                mayHold.Add((groupId, TmpConsoleHoldHits[0]));
            }

            TmpConsoleHoldHits.Clear();
        }

        ReportRejections(groupComp, rejected);
        ReportMayHold(groupComp, mayHold);
    }

    [ULS_ScratchBuffer]
    private static readonly List<(IntVec3 cell, Thing blocker)> TmpConsoleHoldHits = new();

    private static void ReportRejections(ULS_ControllerGroupMapComponent groupComp,
        List<(int groupId, ULS_GroupLiftVerdict verdict)> rejected)
    {
        if (rejected.Count == 0)
        {
            return;
        }

        if (rejected.Count == 1)
        {
            groupComp.Commands.ReportVerdict(rejected[0].groupId, rejected[0].verdict);
            return;
        }

        List<Thing> targets = new List<Thing>();
        foreach ((int groupId, _) in rejected)
        {
            if (!groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
            {
                continue;
            }

            foreach (IntVec3 cell in cells)
            {
                if (ULS_Utility.TryGetControllerAt(groupComp.map, cell, out Building_LiftController controller))
                {
                    targets.Add(controller);
                    break;
                }
            }
        }

        Messages.Message("ULS_Message_Console_GroupsRejected".Translate(rejected.Count),
            new LookTargets(targets), MessageTypeDefOf.RejectInput, historical: false);
    }

    private static void ReportMayHold(ULS_ControllerGroupMapComponent groupComp,
        List<(int groupId, (IntVec3 cell, Thing blocker) firstHit)> mayHold)
    {
        if (mayHold.Count == 0)
        {
            return;
        }

        if (mayHold.Count == 1)
        {
            groupComp.Commands.ReportRaiseMayHold(mayHold[0].firstHit);
            return;
        }

        List<TargetInfo> targets = new List<TargetInfo>();
        foreach (var entry in mayHold)
        {
            targets.Add(new TargetInfo(entry.firstHit.cell, groupComp.map));
        }

        Messages.Message("ULS_Message_Console_GroupsRaiseIncomplete".Translate(mayHold.Count),
            new LookTargets(targets), MessageTypeDefOf.CautionInput, historical: false);
    }
}
