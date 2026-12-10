namespace Universal_Lift_Structure;

public class Command_ULS_MenuButton : Command_Action
{
    protected override bool DoTooltip => base.DoTooltip && ULS_FloatMenuTips.Allowed;
}
