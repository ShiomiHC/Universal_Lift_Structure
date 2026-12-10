namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    private bool HasGroupIntentSource => controllerGroupId >= 1 && GroupComp != null;

    public ULS_LiftActionRequest WantedLiftAction =>
        HasGroupIntentSource ? GroupComp.Intents.GetWantedLiftAction(controllerGroupId) : ULS_LiftActionRequest.None;

    public ULS_LiftActionRequest AuthorizedLiftAction =>
        HasGroupIntentSource ? GroupComp.Intents.GetAuthorizedLiftAction(controllerGroupId) : ULS_LiftActionRequest.None;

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
            commandComp.Intents.AuthorizeGroupIntent(controllerGroupId);
            commandComp.Intents.TryExecuteGroupIntent(controllerGroupId, showMessage: true);
        }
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
