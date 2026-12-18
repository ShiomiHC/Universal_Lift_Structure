using Verse.AI;

namespace Universal_Lift_Structure;

public sealed class JobDriver_ULS_ExpandTray : JobDriver
{
    private int orderId = -1;
    private Toil choose;
    private Toil go;
    private Building_LiftController Controller => (Building_LiftController)TargetA.Thing;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref orderId, "orderId", -1);
    }

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        if (TargetA.Thing is not Building_LiftController { HasTrayExpansion: true, HasTrayRemoval: false } controller ||
            !pawn.Reserve(TargetA, job, 1, -1, ULS_TrayExpansionDefOf.ULS_TrayExpansion, errorOnFailed)) return false;
        orderId = controller.TrayExpandHeadId;
        job.targetQueueB?.RemoveAll(target => !target.HasThing || !target.Thing.Spawned || !pawn.Reserve(target, job));
        return true;
    }

    private bool Usable(Thing stack) => stack is { Spawned: true } && stack.Map == Map &&
        stack.def == Controller.TrayExpansionCost.material && !stack.IsForbidden(pawn) &&
        Map.reservationManager.ReservedBy(stack, pawn, job);

    public override void Notify_PatherFailed()
    {
        if (go != null && CurToil == go) JumpToToil(choose);
        else base.Notify_PatherFailed();
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        this.FailOn(() => Controller.HasTrayRemoval || !Controller.HasTrayExpansion || Controller.TrayExpandHeadId != orderId ||
            WorkGiver_ULS_ExpandTray.Leaving(Controller));

        Toil approach = Toils_Goto.GotoBuild(TargetIndex.A);
        choose = ToilMaker.MakeToil();
        choose.initAction = () =>
        {
            while (job.count > 0 && job.targetQueueB is { Count: > 0 } &&
                   pawn.carryTracker.AvailableStackSpace(Controller.TrayExpansionCost.material) > 0)
            {
                LocalTargetInfo target = job.targetQueueB[0];
                job.targetQueueB.RemoveAt(0);
                if (!Usable(target.Thing) || !pawn.CanReach(target, PathEndMode.ClosestTouch, Danger.Deadly)) continue;
                job.targetB = target;
                return;
            }
            if (pawn.carryTracker.CarriedThing == null && Controller.TrayMaterialMissing > 0)
                EndJobWith(JobCondition.Incompletable);
            else JumpToToil(approach);
        };
        yield return choose;
        go = ToilMaker.MakeToil();
        go.defaultCompleteMode = ToilCompleteMode.PatherArrival;
        go.initAction = () => pawn.pather.StartPath(TargetB, PathEndMode.ClosestTouch);
        go.AddPreTickAction(() =>
        {
            if (!Usable(TargetB.Thing))
            {
                pawn.pather.StopDead();
                JumpToToil(choose);
            }
        });
        yield return go;
        Toil take = ToilMaker.MakeToil();
        take.initAction = () =>
        {
            if (Usable(TargetB.Thing) && pawn.CanReachImmediate(TargetB, PathEndMode.ClosestTouch))
                job.count -= pawn.carryTracker.TryStartCarry(TargetB.Thing, job.count);
        };
        yield return take;
        yield return Toils_Jump.Jump(choose);
        yield return approach;
        Toil deposit = ToilMaker.MakeToil();
        deposit.initAction = () =>
        {
            Thing stack = pawn.carryTracker.CarriedThing;
            if (stack != null && stack.def == Controller.TrayExpansionCost.material)
            {
                int accepted = Controller.DepositTrayMaterial(stack.stackCount);
                if (accepted > 0) stack.SplitOff(accepted).Destroy();
            }
            if (Controller.TrayMaterialMissing > 0) EndJobWith(JobCondition.Succeeded);
        };
        yield return deposit.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);

        Toil build = ToilMaker.MakeToil();
        build.initAction = () => GenClamor.DoClamor(pawn, 15f, ClamorDefOf.Construction);
        build.tickIntervalAction = Build;
        build.defaultCompleteMode = ToilCompleteMode.Delay;
        build.defaultDuration = 5000;
        build.handlingFacing = true;
        build.activeSkill = () => SkillDefOf.Construction;
        build.WithEffect(() => Controller.TrayExpansionCost.material.stuffProps.constructEffect, TargetIndex.A);
        build.WithProgressBar(TargetIndex.A, () => Controller.TrayWorkProgress);
        build.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        build.FailOnBurningImmobile(TargetIndex.A);
        build.FailOn(() => Controller.TrayMaterialMissing > 0);
        yield return build;
    }

    private void Build(int delta)
    {
        if (Controller.DoTrayExpandWork(0f))
        {
            ReadyForNextToil();
            return;
        }
        pawn.skills?.Learn(SkillDefOf.Construction, 0.25f * delta);
        pawn.rotationTracker.FaceTarget(Controller);
        float work = pawn.GetStatValue(StatDefOf.ConstructionSpeed) * 1.7f * delta;
        if (pawn.Faction == Faction.OfPlayer && !TutorSystem.TutorialMode &&
            Rand.Value < 1f - MathF.Pow(pawn.GetStatValue(StatDefOf.ConstructSuccessChance), work / Controller.TrayExpandWork))
        {
            Controller.FailTrayExpansion();
            MoteMaker.ThrowText(Controller.DrawPos, Map, "TextMote_ConstructionFail".Translate());
            ReadyForNextToil();
        }
        else if (Controller.DoTrayExpandWork(work)) ReadyForNextToil();
    }
}
