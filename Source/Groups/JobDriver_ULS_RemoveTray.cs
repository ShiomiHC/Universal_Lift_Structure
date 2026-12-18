using Verse.AI;

namespace Universal_Lift_Structure;

public sealed class JobDriver_ULS_RemoveTray : JobDriver
{
    private int orderId = -1;
    private Building_LiftController Controller => (Building_LiftController)TargetA.Thing;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref orderId, "orderId", -1);
    }

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        if (TargetA.Thing is not Building_LiftController { HasTrayRemoval: true } controller ||
            !pawn.Reserve(TargetA, job, 1, -1, ULS_TrayExpansionDefOf.ULS_TrayExpansion, errorOnFailed)) return false;
        orderId = controller.TrayRemovalHeadId;
        return true;
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        this.FailOn(() => !Controller.HasTrayRemoval || Controller.TrayRemovalHeadId != orderId ||
            WorkGiver_ULS_TrayWork.Leaving(Controller));
        yield return Toils_Goto.GotoBuild(TargetIndex.A);
        Toil remove = ToilMaker.MakeToil();
        remove.initAction = () => GenClamor.DoClamor(pawn, 15f, ClamorDefOf.Construction);
        remove.tickIntervalAction = delta =>
        {
            pawn.skills?.Learn(SkillDefOf.Construction, 0.25f * delta);
            pawn.rotationTracker.FaceTarget(Controller);
            if (Controller.DoTrayRemovalWork(pawn.GetStatValue(StatDefOf.ConstructionSpeed) * 1.7f * delta))
                ReadyForNextToil();
        };
        remove.defaultCompleteMode = ToilCompleteMode.Delay;
        remove.defaultDuration = 5000;
        remove.handlingFacing = true;
        remove.activeSkill = () => SkillDefOf.Construction;
        remove.WithEffect(() => Controller.TrayExpansionCost.material.stuffProps.constructEffect, TargetIndex.A);
        remove.WithProgressBar(TargetIndex.A, () => Controller.TrayRemovalProgress);
        remove.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        remove.FailOnBurningImmobile(TargetIndex.A);
        yield return remove;
    }
}
