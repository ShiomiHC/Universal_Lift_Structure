using Verse.Sound;

namespace Universal_Lift_Structure;

public class Command_ULS_LiftToggle : Command_Action
{
    private readonly Building_LiftController controller;
    private readonly ULS_LiftActionRequest request;
    private readonly bool withdraw;

    private HashSet<Command_ULS_LiftToggle> merged;

    [ULS_ScratchBuffer]
    private static readonly List<Building_LiftController> TmpTargets = new();

    public Command_ULS_LiftToggle(Building_LiftController controller, ULS_LiftActionRequest request, bool withdraw)
    {
        this.controller = controller;
        this.request = request;
        this.withdraw = withdraw;
        alsoClickIfOtherInGroupClicked = false;
        action = () => Issue(new List<Building_LiftController> { this.controller });
    }

    public override void ProcessInput(Event ev)
    {
        CurActivateSound?.PlayOneShotOnCamera();
    }

    public override void ProcessGroupInput(Event ev, List<Gizmo> group)
    {
        List<Building_LiftController> targets = new();
        CollectTargets(group, targets);
        Issue(targets);
    }

    public override void MergeWith(Gizmo other)
    {
        base.MergeWith(other);
        if (other is Command_ULS_LiftToggle toggle)
        {
            merged ??= new HashSet<Command_ULS_LiftToggle> { this };
            merged.Add(toggle);
            toggle.merged = merged;
        }
    }

    internal void DrawLowerRoofPreview()
    {
        TmpTargets.Clear();
        if (merged != null)
        {
            CollectTargets(merged, TmpTargets);
        }
        else if (controller.Spawned)
        {
            TmpTargets.Add(controller);
        }

        ULS_LowerRoofPreview.DrawHovered(TmpTargets);
        TmpTargets.Clear();
    }

    private static void CollectTargets(IEnumerable<Gizmo> group, List<Building_LiftController> targets)
    {
        using var _ = new PooledHashSet<int>(out var seenGroupIds);
        foreach (Gizmo gizmo in group)
        {
            if (gizmo is Command_ULS_LiftToggle { Disabled: false, controller: { Spawned: true } member } &&
                seenGroupIds.Add(member.ControllerGroupId))
            {
                targets.Add(member);
            }
        }
    }

    private void Issue(List<Building_LiftController> targets)
    {
        if (targets.Count == 0 || withdraw || request != ULS_LiftActionRequest.Lower ||
            UniversalLiftStructureMod.Settings is not { confirmLowerRoofCollapse: true })
        {
            IssueAll(targets);
            return;
        }

        Map map = targets[0].Map;
        int collapsing = ULS_RoofCollapsePrediction
            .WouldCollapse(map, ULS_LowerRoofPreview.FootprintOf(map, targets)).Count;
        if (collapsing == 0)
        {
            IssueAll(targets);
            return;
        }

        Find.WindowStack.Add(new Dialog_ULS_ConfirmWithMute("ULS_Dialog_Roof_LowerCollapse_Confirm".Translate(collapsing),
            () => IssueAll(targets),
            delegate
            {
                UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
                ULS_SettingsEffects.Mutate(s => s.confirmLowerRoofCollapse = false);
                settings.Write();
            }));
    }

    private void IssueAll(List<Building_LiftController> targets)
    {
        for (int i = 0; i < targets.Count; i++)
        {
            if (targets[i].Spawned)
            {
                targets[i].RequestLiftAction(request);
            }
        }
    }
}
