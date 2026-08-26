namespace Universal_Lift_Structure;

public class CompProperties_ULS_ControllerDraw : CompProperties
{
    public CompProperties_ULS_ControllerDraw()
    {
        compClass = typeof(Comp_ULS_ControllerDraw);
    }
}


public class Comp_ULS_ControllerDraw : ThingComp
{
    public override bool DontDrawParent()
    {
        return parent is Building_WallController controller
            && ULS_ControllerHideHelper.ShouldHideController(controller);
    }
}
