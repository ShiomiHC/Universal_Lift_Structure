namespace Universal_Lift_Structure;

public partial class UniversalLiftStructureMod
{
    private const float TableRowHeight = 30f;

    private static Rect TableCell(Rect row, int column, int columnCount, float nameWidthFraction)
    {
        float nameWidth = row.width * nameWidthFraction;
        float colWidth = (row.width - nameWidth) / columnCount;
        return column < 0
            ? new Rect(row.x, row.y, nameWidth, row.height)
            : new Rect(row.x + nameWidth + colWidth * column, row.y, colWidth, row.height);
    }

    private static void DrawTableHeaderCell(Rect cell, string key)
    {
        Text.Anchor = TextAnchor.LowerCenter;
        Widgets.Label(cell, key.Translate());
        Text.Anchor = TextAnchor.UpperLeft;
        TooltipHandler.TipRegion(cell, (key + "_Desc").Translate());
    }

    private static void DrawTableRowName(Rect row, Rect name, int index, string key)
    {
        if (index % 2 == 1)
        {
            Widgets.DrawLightHighlight(row);
        }

        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(name.x + 4f, name.y, name.width - 4f, name.height), key.Translate());
        Text.Anchor = TextAnchor.UpperLeft;
        TooltipHandler.TipRegion(name, (key + "_Desc").Translate());
    }

    private static void DrawTableCheckbox(Rect cell, ref bool value, bool disabled = false)
    {
        Widgets.Checkbox(cell.center.x - 12f, cell.y + (cell.height - 24f) / 2f, ref value, 24f,
            disabled: disabled, paintable: true);
    }
}
