namespace Universal_Lift_Structure;

public sealed partial class ULS_PawnFilterGameComponent
{
    private bool legacyPowerNoticeSent;

    private void ExposeLegacyPowerNotice()
    {
        Scribe_Values.Look(ref legacyPowerNoticeSent, "legacyPowerNoticeSent", false);
    }

    public override void StartedNewGame()
    {
        base.StartedNewGame();
        legacyPowerNoticeSent = true;
    }

    public override void LoadedGame()
    {
        base.LoadedGame();
        SendLegacyPowerNoticeOnce();
    }

    private void SendLegacyPowerNoticeOnce()
    {
        if (legacyPowerNoticeSent)
        {
            return;
        }

        legacyPowerNoticeSent = true;
        foreach (Map map in Find.Maps)
        {
            foreach (Building_LiftController controller in
                     map.GetComponent<ULS_ControllerGroupMapComponent>().GetAllControllers())
            {
                Find.LetterStack.ReceiveLetter("ULS_Legacy_Letter_DriveRequired_Title".Translate(),
                    "ULS_Legacy_Letter_DriveRequired_Text".Translate(), LetterDefOf.NeutralEvent,
                    new LookTargets(controller));
                return;
            }
        }
    }
}
