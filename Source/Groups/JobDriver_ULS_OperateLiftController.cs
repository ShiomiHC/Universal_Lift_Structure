using Verse.AI;

namespace Universal_Lift_Structure;

public class JobDriver_ULS_OperateLiftController : JobDriver
{
    public List<int> claimedGroupIds;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref claimedGroupIds, "claimedGroupIds", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            claimedGroupIds ??= new List<int>();
        }
    }

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        if (!pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed))
        {
            return false;
        }

        if (TargetA.Thing is Building_LiftController)
        {
            return true;
        }

        claimedGroupIds ??= new List<int>();
        Map.GetComponent<ULS_ControllerGroupMapComponent>()?.GetUnclaimedPendingGroups(claimedGroupIds);
        return true;
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);

        this.FailOn(delegate
        {
            Thing thing = TargetA.Thing;
            ULS_ControllerGroupMapComponent groupComp = Map.GetComponent<ULS_ControllerGroupMapComponent>();
            if (groupComp == null)
            {
                return true;
            }

            if (thing is Building_LiftController controller)
            {
                return !groupComp.Intents.IsGroupAwaitingOperator(controller.ControllerGroupId);
            }

            if (thing.TryGetComp<Comp_ULS_LiftConsole>() != null)
            {
                return !HasClaimedPendingGroup(groupComp);
            }

            return true;
        });

        this.FailOn(delegate
        {
            Thing thing = TargetA.Thing;
            if (thing is Building_LiftController controller)
            {
                return !controller.LiftPowerAvailable;
            }

            CompPowerTrader powerComp = thing?.TryGetComp<CompPowerTrader>();
            return !ULS_PowerSupplyMapComponent.AllControllersPowered && powerComp is { PowerOn: false };
        });

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        yield return Toils_General.Wait(15)
            .FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch)
            .WithProgressBarToilDelay(TargetIndex.A);

        Toil finalize = new Toil
        {
            initAction = delegate
            {
                Thing thing = TargetA.Thing;
                Pawn actor = pawn;

                if (thing is Building_LiftController controller)
                {
                    controller.Notify_OperatedBy(actor);
                }
                else if (thing.TryGetComp<Comp_ULS_LiftConsole>() is { } console)
                {
                    claimedGroupIds ??= new List<int>();
                    console.NotifyOperated(claimedGroupIds);
                }
            },
            defaultCompleteMode = ToilCompleteMode.Instant
        };
        yield return finalize;
    }

    private bool HasClaimedPendingGroup(ULS_ControllerGroupMapComponent groupComp)
    {
        if (claimedGroupIds == null)
        {
            return false;
        }

        foreach (int groupId in claimedGroupIds)
        {
            if (groupComp.Intents.IsGroupAwaitingOperator(groupId))
            {
                return true;
            }
        }

        return false;
    }
}
