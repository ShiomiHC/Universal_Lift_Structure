namespace Universal_Lift_Structure;

internal sealed class Gizmo_ULS_LiftSpeedSlider : Gizmo_Slider
{
    private static bool draggingBar;

    private readonly List<Comp_ULS_LiftDrive> supplies;

    public Gizmo_ULS_LiftSpeedSlider(IReadOnlyList<Comp_ULS_LiftDrive> supplies)
    {
        this.supplies = new List<Comp_ULS_LiftDrive>(supplies);
    }

    protected override float Target
    {
        get => supplies[0].boostPercent;
        set
        {
            foreach (Comp_ULS_LiftDrive supply in supplies)
            {
                supply.SetBoostPercent(value);
            }
        }
    }

    protected override float ValuePercent => supplies[0].boostPercent;

    protected override string Title => "ULS_Gizmo_Drive_Overdrive".Translate();

    protected override bool IsDraggable => true;

    protected override bool DraggingBar
    {
        get => draggingBar;
        set => draggingBar = value;
    }

    protected override int Increments => 10;

    public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
    {
        if (draggingBar && !Input.GetMouseButton(0))
        {
            draggingBar = false;
        }

        return base.GizmoOnGUI(topLeft, maxWidth, parms);
    }

    protected override string BarLabel
    {
        get
        {
            float speed = supplies[0].TargetSpeedFactor;
            return "ULS_Gizmo_Drive_OverdriveBar".Translate(speed.ToStringByStyle(ToStringStyle.FloatMaxTwo, ToStringNumberSense.Factor),
                LiftPowerAt(speed).ToString("0"));
        }
    }

    protected override string GetTooltip()
    {
        return "ULS_Gizmo_Drive_Overdrive_Desc".Translate();
    }

    private static float LiftPowerAt(float speedFactor)
    {
        return ULS_ControllerPowerExtension.DefaultLiftPowerBase *
            MathF.Pow(speedFactor, ULS_ControllerPowerExtension.DefaultBoostPowerExponent);
    }
}
