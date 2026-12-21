namespace Universal_Lift_Structure;

internal readonly struct ULS_ControllerPaint
{
    internal readonly bool StaticPrinted;

    internal readonly bool InFlight;

    internal readonly bool PillarSinking;

    private ULS_ControllerPaint(bool staticPrinted, bool inFlight, bool pillarSinking)
    {
        StaticPrinted = staticPrinted;
        InFlight = inFlight;
        PillarSinking = pillarSinking;
    }

    internal bool Drawn => StaticPrinted || InFlight;

    internal static ULS_ControllerPaint Of(Building_LiftController controller)
    {
        if (!ULS_LiftPresentation.AnimationActive(controller.Map) || !controller.InLiftProcess)
        {
            return new ULS_ControllerPaint(!ULS_ControllerHideHelper.ShouldHideController(controller), false, false);
        }

        ULS_GroupLiftRun run = controller.AttachedLiftRun;
        bool sinking = controller.IsInPillarSegment && ULS_LiftPresenter.For(run).PillarCellSinks(run, controller);
        return new ULS_ControllerPaint(!sinking, true, sinking);
    }
}
