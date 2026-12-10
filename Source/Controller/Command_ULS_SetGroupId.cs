namespace Universal_Lift_Structure;

public class Command_ULS_SetGroupId : Command_Action
{
    private const float IconSpace = 128f;
    private const float Right = 116f;
    private const float Bottom = 116f;
    private const float MaxW = 78f;
    private const float MaxH = 46f;
    private const float Advance = 0.625f;
    private const float Gap = 0.1f;

    private const int MaxDigits = 4;

    private const float GlyphH = 160f;
    private const float CellPad = 28f;

    private readonly string digits;

    public Command_ULS_SetGroupId(int groupId)
    {
        digits = groupId.ToString();
        if (digits.Length > MaxDigits)
        {
            ULS_LogText.ReportOnce("ULS_Log_Warning_Visual_SetGroupId_DigitsOverflow", 0x55534701, groupId, MaxDigits);
        }

        icon = ULS_GizmoTextures.SetGroupId;
    }

    public override void DrawIcon(Rect rect, Material buttonMat, GizmoRenderParms parms)
    {
        base.DrawIcon(rect, buttonMat, parms);
        if (Event.current.type != EventType.Repaint || digits.Length > MaxDigits)
        {
            return;
        }

        rect.position += new Vector2(iconOffset.x * rect.size.x, iconOffset.y * rect.size.y);
        float side = Math.Min(rect.width, rect.height) * iconDrawScale * 0.85f;
        Rect iconRect = new(rect.center.x - side / 2f, rect.center.y - side / 2f, side, side);
        float k = side / IconSpace;

        GUI.color = parms.lowLight ? Color.white.ToTransparent(0.6f) : Color.white;

        int n = digits.Length;
        GenUI.DrawTextureWithMaterial(iconRect, ULS_GizmoTextures.SetGroupIdTags, buttonMat,
            new Rect((n - 1) / (float)MaxDigits, 0f, 1f / MaxDigits, 1f));

        float units = n * Advance + (n - 1) * Gap;
        float h = Math.Min(MaxH, MaxW / units);
        float x0 = Right - h * units;
        float pad = CellPad / GlyphH * h;
        for (int row = 0; row < 2; row++)
        {
            for (int j = 0; j < n; j++)
            {
                float gx = x0 + j * h * (Advance + Gap);
                Rect cell = new(iconRect.x + (gx - pad) * k, iconRect.y + (Bottom - h - pad) * k,
                    (h * Advance + 2f * pad) * k, (h + 2f * pad) * k);
                Rect uv = new((digits[j] - '0') / 10f, row == 0 ? 0.5f : 0f, 0.1f, 0.5f);
                GenUI.DrawTextureWithMaterial(cell, ULS_GizmoTextures.SetGroupIdDigits, buttonMat, uv);
            }
        }

        GUI.color = Color.white;
    }
}
