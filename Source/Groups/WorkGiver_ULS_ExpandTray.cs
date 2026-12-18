using Verse.AI;

namespace Universal_Lift_Structure;

public abstract class WorkGiver_ULS_TrayWork : WorkGiver_Scanner
{
    private protected static ULS_TrayExpansionRegistry Registry(Pawn pawn) =>
        pawn.Map.GetComponent<ULS_ControllerGroupMapComponent>().TrayExpansion;

    public override bool ShouldSkip(Pawn pawn, bool forced = false) => Registry(pawn).Candidates.Count == 0;
    public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn) => Registry(pawn).Candidates;

    public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForGroup(ThingRequestGroup.BuildingArtificial);
    public override PathEndMode PathEndMode => PathEndMode.Touch;
    public override Danger MaxPathDanger(Pawn pawn) => Danger.Deadly;
    public override ReservationLayerDef GetReservationLayer(Pawn pawn, LocalTargetInfo t) => ULS_TrayExpansionDefOf.ULS_TrayExpansion;

    internal static bool Leaving(Building_LiftController controller) =>
        controller.Map.designationManager.DesignationOn(controller, DesignationDefOf.Deconstruct) != null ||
        controller.Map.designationManager.DesignationOn(controller, DesignationDefOf.Uninstall) != null;

    protected bool CanWork(Pawn pawn, Thing t, bool forced, out IntVec3 spot)
    {
        spot = IntVec3.Invalid;
        if (t is not Building_LiftController { Spawned: true } controller ||
            t.Faction != pawn.Faction || t.Fogged() || t.IsBurning() || Leaving(controller) ||
            !pawn.CanReserve(t, 1, -1, GetReservationLayer(pawn, t), forced)) return false;

        int level = t.def.constructionSkillPrerequisite;
        if (pawn.skills?.GetSkill(SkillDefOf.Construction).Level < level ||
            pawn.IsColonyMech && pawn.RaceProps.mechFixedSkillLevel < level)
        {
            JobFailReason.Is("SkillTooLowForConstruction".Translate(SkillDefOf.Construction.LabelCap));
            return false;
        }
        if (!RCellFinder.TryFindGoodAdjacentSpotToTouch(pawn, t, out spot))
        {
            JobFailReason.Is("NoPath".Translate());
            return false;
        }
        return true;
    }
}

public sealed class WorkGiver_ULS_RemoveTray : WorkGiver_ULS_TrayWork
{
    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false) =>
        t is Building_LiftController { HasTrayRemoval: true } && CanWork(pawn, t, forced, out _);

    public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false) =>
        HasJobOnThing(pawn, t, forced) ? JobMaker.MakeJob(ULS_JobDefOf.ULS_RemoveTray, t) : null;
}

public sealed class WorkGiver_ULS_ExpandTray : WorkGiver_ULS_TrayWork
{
    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false) => CanExpand(pawn, t, forced, out _);

    public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        if (!CanExpand(pawn, t, forced, out var stacks)) return null;
        Job job = JobMaker.MakeJob(ULS_JobDefOf.ULS_ExpandTray, t);
        if (stacks != null)
        {
            job.count = ((Building_LiftController)t).TrayMaterialMissing;
            foreach (Thing stack in stacks) job.AddQueuedTarget(TargetIndex.B, stack);
        }
        return job;
    }

    private bool CanExpand(Pawn pawn, Thing t, bool forced, out List<Thing> stacks)
    {
        stacks = null;
        if (t is not Building_LiftController { HasTrayExpansion: true, HasTrayRemoval: false } controller ||
            !CanWork(pawn, t, forced, out var spot)) return false;
        int missing = controller.TrayMaterialMissing;
        if (missing == 0) return true;
        ThingDef material = controller.TrayExpansionCost.material;
        stacks = Registry(pawn).FindMaterials(pawn, material, missing, forced, spot);
        if (stacks != null) return true;
        JobFailReason.Is("MissingMaterials".Translate($"{missing}x {material.label}"));
        return false;
    }
}
