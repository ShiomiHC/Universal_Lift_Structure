namespace Universal_Lift_Structure;

public class Command_ULS_DetectionTarget : Command_ULS_MenuButton
{
    private readonly Color? backColor;

    public Command_ULS_DetectionTarget(Color front, Color? back)
    {
        icon = back == null ? ULS_GizmoTextures.FilterCard : ULS_GizmoTextures.FilterCardFront;
        defaultIconColor = front;
        backColor = back;
    }

    public override void DrawIcon(Rect rect, Material buttonMat, GizmoRenderParms parms)
    {
        if (backColor is Color back)
        {
            Rect backRect = rect;
            backRect.position += new Vector2(iconOffset.x * rect.size.x, iconOffset.y * rect.size.y);
            Color color = disabled && !parms.lowLight ? back.SaturationChanged(0f) : back;
            GUI.color = parms.lowLight ? color.ToTransparent(0.6f) : color;
            Widgets.DrawTextureFitted(backRect, ULS_GizmoTextures.FilterCardBack, iconDrawScale * 0.85f,
                iconProportions, iconTexCoords, iconAngle, overrideMaterial ?? buttonMat);
            GUI.color = Color.white;
        }

        base.DrawIcon(rect, buttonMat, parms);
    }
}
