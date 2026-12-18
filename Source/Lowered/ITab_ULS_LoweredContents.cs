using Verse.Sound;

namespace Universal_Lift_Structure;

public partial class ITab_ULS_LoweredContents : ITab
{
    private const float Width = 424f;
    private const float Height = 410f;
    private static readonly Rect View = new(10f, 30f, 440f, Height);
    private Vector2 ruinScroll;
    private ULS_TrayTabState previousUi;

    public ITab_ULS_LoweredContents()
    {
        labelKey = "TabCasketContents";
        size = new(460f, 450f);
    }

    public override bool IsVisible => SelThing is IULS_ListedContentsHost;

    public override void TabUpdate()
    {
        if (SelThing is not Building_LiftController { Spawned: true } selected) return;
        var cache = selected.Map.GetComponent<ULS_ControllerGroupMapComponent>().TrayTab;
        if (cache.hover?.Valid(selected) == true) cache.hover.Draw(selected);
        else cache.hover = null;
    }

    internal static List<Thing> RuinContents(Building_ULS_ControllerRuin ruin)
    {
        List<Thing> items = new();
        ((IULS_ListedContentsHost)ruin).CollectListedContents(items);
        return items;
    }

    protected override void FillTab()
    {
        Text.Font = GameFont.Small;
        if (SelThing is Building_ULS_ControllerRuin ruin)
        {
            if (previousUi != null) previousUi.editing = false;
            previousUi = null;
            var items = RuinContents(ruin);
            Widgets.BeginScrollView(View, ref ruinScroll, new Rect(0f, 0f, Width, Math.Max(Height, 25f + items.Count * 28f)));
            float y = 0f;
            Widgets.ListSeparator(ref y, Width, "ContainedItems".Translate());
            foreach (var item in items)
            {
                if (y + 28f > ruinScroll.y && y < ruinScroll.y + Height) RuinRow(item, y);
                y += 28f;
            }
            if (items.Count == 0) Widgets.NoneLabel(y, Width);
            Widgets.EndScrollView();
            return;
        }
        if (SelThing is not Building_LiftController { Spawned: true } selected) return;
        var cache = selected.Map.GetComponent<ULS_ControllerGroupMapComponent>().TrayTab;
        var tab = cache.Read(selected);
        cache.hover = null;
        if (previousUi != null && previousUi != tab.ui) previousUi.editing = false;
        previousUi = tab.ui;
        if (tab.Writable && !tab.layout.Single)
        {
            Rect edit = new(379f, 4f, 50f, 22f);
            if (!tab.ui.editing) TooltipHandler.TipRegion(edit, "ULS_Inspect_TrayTab_Edit_Desc".Translate());
            if (Button(edit, tab.ui.editing ? "ULS_Inspect_TrayTab_EditDone".Translate() : "ULS_Inspect_TrayTab_Edit".Translate(), true))
            {
                tab.ui.editing = !tab.ui.editing;
                tab = cache.Read(selected);
            }
        }
        if (tab.Developer && Button(new(10f, 4f, 115f, 22f), "ULS_Dev_Group_TrayMenu".Translate(), true))
            Find.WindowStack.Add(new FloatMenu(tab.DevOptions()));

        var layout = tab.layout;
        var expansion = tab.Expansion(null, out string tip);
        float height = expansion == null ? layout.sections[^1].bottom : layout.newTrayY + 30f;
        tab.ui.scroll.y = Math.Clamp(tab.ui.scroll.y, 0f, Math.Max(0f, height - Height));
        Widgets.BeginScrollView(View, ref tab.ui.scroll, new Rect(0f, 0f, Width, Math.Max(height, Height)));
        float scroll = tab.ui.scroll.y;
        if (tab.ui.editing && Event.current.type == EventType.Repaint)
            tab.ui.dragGroup = ReorderableWidget.NewGroup(tab.Move, ReorderableDirection.Vertical,
                new Rect(0f, 0f, Width, height), drawLineExactlyBetween_space: 4f);
        var sticky = layout.Sticky(scroll);
        float pinned = sticky == null ? 0f : Math.Min(30f, sticky.bottom + 4f - scroll);
        bool covered = sticky != null && Mouse.IsOver(new Rect(0f, scroll, Width, pinned));
        if (layout.Single)
        {
            float y = 0f;
            Widgets.ListSeparator(ref y, Width, "ContainedItems".Translate());
        }
        for (int i = 0; i < layout.sections.Count; i++)
        {
            var section = layout.sections[i];
            if (tab.ui.editing)
            {
                Header(tab, section, tab.Stats(section.tray), section.top, i);
                continue;
            }
            if (section.bottom <= scroll || section.top >= scroll + Height) continue;
            if (!layout.Single && section != sticky && section.top + 30f > scroll)
                Header(tab, section, tab.Stats(section.tray), section.top);
            if (!section.open) continue;
            if (section.rows.Count == 0)
                Widgets.NoneLabel(section.RowY(0), Width, section.raised ? "ULS_Inspect_TrayTab_Raised".Translate().ToString() : null);
            for (int j = Math.Max(0, (int)((scroll - section.RowY(0)) / 28f)); j < section.rows.Count; j++)
            {
                float y = section.RowY(j);
                if (y >= scroll + Height) break;
                var record = section.rows[j];
                DrawRow(record.thing, y, tab, record, section.tray, covered);
            }
        }
        if (expansion.HasValue && layout.newTrayY < scroll + Height)
            NewTray(tab, layout.newTrayY, expansion == ULS_TrayExpandBlock.None, tip);
        Widgets.EndScrollView();
        if (sticky != null)
        {
            Widgets.BeginGroup(new(View.x, View.y, Width, pinned));
            Widgets.DrawBoxSolid(new(0f, 0f, Width, pinned), Widgets.WindowBGFillColor);
            Header(tab, sticky, tab.Stats(sticky.tray), pinned - 30f);
            Widgets.DrawBoxSolid(new(0f, pinned - 1f, Width, 1f), new Color(0f, 0f, 0f, 0.5f));
            Widgets.EndGroup();
        }
        if (height <= Height) return;
        float last = -3f;
        foreach (float y in layout.BrightRows(selected.Position))
        {
            float mark = Math.Clamp(MathF.Round((y + 14f) * Height / height - 1.5f), 0f, Height - 3f);
            if (mark - last < 3f) continue;
            Widgets.DrawBoxSolid(new(View.xMax - 3f, View.y + mark, 3f, 3f), Color.white);
            last = mark;
        }
    }

    private static void DrawRow(Thing item, float y, ULS_TrayTab tab, ULS_LoweredRecord record, int tray, bool covered)
    {
        float indent = tab.layout.Single ? 0f : 10f;
        Rect row = new(indent, y, Width - indent - 24f, 28f);
        bool bright = ULS_TraySection.Bright(record, tab.selected.Position);
        if (bright)
        {
            Widgets.DrawBoxSolid(row, White(0.07f));
            Widgets.DrawBoxSolid(new(indent, y, 2f, 28f), White(0.6f));
        }
        GUI.color = White(bright ? 1f : 0.55f);
        if (covered) GUI.DrawTexture(new Rect(Width - 24f, y, 24f, 24f), TexButton.Info);
        else Widgets.InfoCardButton(Width - 24f, y, item);
        GUI.color = Color.white;
        string label = item.LabelCap;
        if (!covered && Mouse.IsOver(row))
        {
            Widgets.DrawBoxSolid(row, White(0.05f));
            string tip = label;
            if (tab.state != null)
            {
                var cache = tab.groups.TrayTab;
                cache.hover = new(tab.id, tray, record);
                var anchor = ULS_LoweredPlacement.Anchor(record);
                if (anchor != tab.selected.Position)
                {
                    tip += "\n\n" + "ULS_Inspect_TrayTab_Row_Desc".Translate().Colorize(Color.gray);
                    if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && Event.current.clickCount < 2 &&
                        ULS_Utility.TryGetControllerAt(tab.selected.Map, anchor, out var controller))
                    {
                        cache.rowJump = controller;
                        CameraJumper.TryJumpAndSelect(controller);
                        Event.current.Use();
                    }
                }
            }
            TooltipHandler.TipRegion(row, tip);
        }
        Widgets.ThingIcon(new(indent + 4f, y, 28f, 28f), item, alpha: bright ? 1f : 0.5f);
        Label(new(indent + 36f, y, row.width - 36f, 28f), label.StripTags(), Gray(bright ? 0.9f : 0.5f), tooltip: false);
    }

    private static void RuinRow(Thing thing, float y)
    {
        Rect rect = new(0f, y, Width, 28f);
        Widgets.InfoCardButton(rect.width - 24f, y, thing);
        rect.width -= 24f;
        if (Mouse.IsOver(rect))
        {
            GUI.color = ITab_Pawn_Gear.HighlightColor;
            GUI.DrawTexture(rect, TexUI.HighlightTex);
            TargetHighlighter.Highlight(thing);
        }
        if (thing.def.DrawMatSingle != null && thing.def.DrawMatSingle.mainTexture != null)
            Widgets.ThingIcon(new Rect(4f, y, 28f, 28f), thing);
        string label = thing.LabelCap;
        Label(new(36f, y, rect.width - 36f, 28f), label.StripTags(), ITab_Pawn_Gear.ThingLabelColor, tooltip: false);
        TooltipHandler.TipRegion(rect, label);
    }

    private static Color White(float alpha) => new(1f, 1f, 1f, alpha);
    private static Color Gray(float value) => new(value, value, value);

    private static void Label(Rect rect, string text, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, bool tooltip = true)
    {
        if (rect.width <= 0) return;
        string shown = text.Truncate(rect.width);
        if (tooltip && shown != text && !ReorderableWidget.Dragging) TooltipHandler.TipRegion(rect, text);
        Text.Anchor = anchor;
        Text.WordWrap = false;
        GUI.color = color;
        Widgets.Label(rect, shown);
        GUI.color = Color.white;
        Text.WordWrap = true;
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private static bool Button(Rect rect, string text, bool enabled)
    {
        if (!enabled)
        {
            ULS_DisabledButton.Text(rect, text);
            return false;
        }
        if (!Widgets.ButtonText(rect, text)) return false;
        SoundDefOf.Click.PlayOneShotOnCamera();
        return true;
    }
}
