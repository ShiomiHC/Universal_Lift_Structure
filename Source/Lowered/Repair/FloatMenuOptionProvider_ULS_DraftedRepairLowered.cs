using Verse.AI;

namespace Universal_Lift_Structure;

public class FloatMenuOptionProvider_ULS_DraftedRepairLowered : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => false;
    protected override bool Multiselect => false;
    protected override bool MechanoidCanDo => true;
    protected override bool RequiresManipulation => true;

    protected override bool AppliesInt(FloatMenuContext context) =>
        context.FirstSelectedPawn.skills?.GetSkill(SkillDefOf.Construction).TotallyDisabled == false;

    public override IEnumerable<FloatMenuOption> GetOptions(FloatMenuContext context)
    {
        Pawn pawn = context.FirstSelectedPawn;
        ULS_ControllerContainerMapComponent.For(pawn.Map).RefreshRepairs();
        foreach (ULS_LoweredRecord record in WorkGiver_ULS_RepairLowered.CandidatesAt(pawn, context.ClickedCell))
        {
            Building building = (Building)record.thing;
            string label = WorkGiver_ULS_RepairLowered.LoweredLabel(building);
            bool reachable = WorkGiver_ULS_RepairLowered.IsAttachment(building)
                ? pawn.CanReach(ULS_LoweredPlacement.Anchor(record), PathEndMode.OnCell, Danger.Deadly)
                : pawn.CanReach(building, PathEndMode.Touch, Danger.Deadly);
            FloatMenuOption option = reachable
                ? new FloatMenuOption("RepairThing".Translate(label), () =>
                    pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Repair, building), JobTag.Misc))
                : new FloatMenuOption("CannotRepair".Translate(label) + ": " + "NoPath".Translate().CapitalizeFirst(), null);
            option = FloatMenuUtility.DecoratePrioritizedTask(option, pawn, building);
            option.targetsDespawned = true;
            option.iconThing = building;
            yield return option;
        }
    }
}
