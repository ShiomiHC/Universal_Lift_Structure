namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    private bool HasGroupIntentSource => controllerGroupId >= 1 && GroupComp != null;

    public ULS_LiftActionRequest WantedLiftAction =>
        HasGroupIntentSource ? GroupComp.Intents.GetWantedLiftAction(controllerGroupId) : ULS_LiftActionRequest.None;

    public void Notify_OperatedBy(Pawn pawn)
    {
        ULS_LiftActionRequest action = WantedLiftAction;
        if (action == ULS_LiftActionRequest.None)
        {
            return;
        }

        ULS_ControllerGroupMapComponent commandComp = GroupComp;
        if (commandComp != null && controllerGroupId >= 1)
        {
            commandComp.Intents.AuthorizeTraySwitch(controllerGroupId);
            commandComp.Intents.TryExecuteGroupIntent(controllerGroupId, showMessage: true);
        }
    }

    internal ULS_TraySwitchRequestResult RequestTraySwitch(int targetTray, out ULS_GroupLiftVerdict rejectVerdict,
        bool devCommand = false)
    {
        if (!HasGroupIntentSource)
        {
            rejectVerdict = ULS_GroupLiftVerdict.Reject(ULS_LiftRejectReason.NoGroup);
            rejectVerdict.lowering = true;
            return ULS_TraySwitchRequestResult.Rejected;
        }

        var intents = GroupComp.Intents;
        bool changed = !intents.TryGetTraySwitch(controllerGroupId, out int previous, out _, out _) || previous != targetTray;
        var result = intents.RequestTraySwitch(controllerGroupId, targetTray, out rejectVerdict);
        if (result == ULS_TraySwitchRequestResult.Accepted)
        {
            if (devCommand || UniversalLiftStructureMod.Settings.liftControlMode == ULS_LiftControlMode.Remote)
            {
                intents.AuthorizeTraySwitch(controllerGroupId);
                intents.TryExecuteGroupIntent(controllerGroupId, showMessage: true);
            }
            else if (changed)
            {
                intents.RecordTrayIssuer(controllerGroupId, Position);
            }
        }

        return result;
    }

    public void RequestLiftAction(ULS_LiftActionRequest action)
    {
        if (action is not (ULS_LiftActionRequest.Raise or ULS_LiftActionRequest.Lower))
        {
            return;
        }

        if (UniversalLiftStructureMod.Settings?.liftControlMode == ULS_LiftControlMode.Remote)
        {
            IssueGroupCommand(action, showMessage: true);
            return;
        }

        if (!HasGroupIntentSource)
        {
            return;
        }

        GroupComp.Intents.RecordIntentIssuer(controllerGroupId, action, Position);
        GroupComp.Intents.SetWantedLiftAction(controllerGroupId, action);
        RefreshGizmoCache();
    }
}
