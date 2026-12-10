namespace Universal_Lift_Structure;

internal sealed class FloatMenuOption_ULS_PawnFilter : FloatMenuOption
{
    private static readonly AccessTools.FieldRef<FloatMenuOption, FloatMenuSizeMode> SizeModeRef =
        ULS_VisualBinding.FieldRef<FloatMenuOption, FloatMenuSizeMode>("sizeMode",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_PawnFilter_MenuSizeModeMissing",
                ULS_LogLocate.VanillaMember("FloatMenuOption.sizeMode")));

    private readonly List<(Texture2D icon, string tipKey)> marks;
    private readonly int slots;
    private readonly ULS_ChoiceMark choice;
    private readonly string padding;

    internal FloatMenuOption_ULS_PawnFilter(string label, Action action, Texture2D icon, Color iconColor,
        List<(Texture2D icon, string tipKey)> marks, int slots, ULS_ChoiceMark choice, string tip)
        : base(label, action, icon ?? BaseContent.ClearTex, iconColor)
    {
        this.marks = marks;
        this.slots = slots;
        this.choice = choice;
        padding = PaddingFor(ULS_PawnFilterMenuIcons.SlotWidth(slots, ULS_PawnFilterMenuIcons.MarkSize));
        Label = padding + label;
        if (!tip.NullOrEmpty())
        {
            tooltip = tip;
        }
    }

    public override bool DoGUI(Rect rect, bool colonistOrdering, FloatMenu floatMenu)
    {
        bool chosen = base.DoGUI(rect, colonistOrdering, floatMenu);
        if (SizeModeRef == null)
        {
            return chosen;
        }

        FloatMenuSizeMode mode = SizeModeRef(this);
        float iconSize = mode == FloatMenuSizeMode.Tiny ? 16f : 27f;
        Rect hoverRect = rect;
        hoverRect.height--;
        float hoverShift = !Disabled && Mouse.IsOver(hoverRect) ? 4f : 0f;

        if (choice != ULS_ChoiceMark.None)
        {
            Rect iconRect = new(rect.x + 4f + hoverShift, rect.y + 4f, iconSize - 4f, iconSize - 4f);
            float markSize = Math.Min(ULS_PawnFilterMenuIcons.MarkSize, iconRect.width);
            GUI.DrawTexture(new Rect(iconRect.center.x - markSize / 2f, iconRect.center.y - markSize / 2f,
                markSize, markSize), ULS_PawnFilterMenuIcons.ChoiceIconOf(choice));
        }

        if (marks.Count == 0)
        {
            return chosen;
        }

        float x = rect.x + (mode == FloatMenuSizeMode.Normal ? 6f : 3f) + iconSize + hoverShift;
        float size = Math.Min(ULS_PawnFilterMenuIcons.MarkSize, MeasureSpaces(padding) / slots - 2f);
        ULS_PawnFilterMenuIcons.DrawMarks(x, rect, marks, size, tooltips: false);
        return chosen;
    }

    private static string PaddingFor(float width)
    {
        using (new TextBlock(GameFont.Small))
        {
            string padding = " ";
            while (MeasureSpaces(padding) < width)
            {
                padding += " ";
            }

            return padding;
        }
    }

    private static float MeasureSpaces(string spaces) => Text.CalcSize(spaces + "|").x - Text.CalcSize("|").x;
}
