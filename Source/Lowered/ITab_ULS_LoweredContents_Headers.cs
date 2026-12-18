using Verse.Sound;

namespace Universal_Lift_Structure;

[StaticConstructorOnStartup]
public partial class ITab_ULS_LoweredContents
{
    private static readonly Texture2D Locked = ContentFinder<Texture2D>.Get("UI/Overlays/Locked");
    private static readonly Color Warning = new(0.96f, 0.80f, 0.22f);
    private static readonly Color OrderLine = new(0.2f, 0.8f, 0.85f);

    private static void NewTray(ULS_TrayTab tab, float y, bool enabled, string tip)
    {
        Rect rect = new(0f, y, Width, 30f);
        bool over = Mouse.IsOver(rect);
        Widgets.DrawBoxSolid(rect, White(0.03f));
        if (over && enabled) Widgets.DrawLightHighlight(rect);
        GUI.color = White(0.14f);
        Widgets.DrawBox(rect);
        GUI.color = White(enabled ? over ? 1f : 0.8f : 0.3f);
        GUI.DrawTexture(new Rect(Width / 2f - 8f, y + 7f, 16f, 16f), TexButton.Plus);
        GUI.color = Color.white;
        TooltipHandler.TipRegion(rect, tip);
        if (!enabled)
        {
            ULS_DisabledButton.RejectClick(rect);
            return;
        }
        if (!Widgets.ButtonInvisible(rect)) return;
        SoundDefOf.Click.PlayOneShotOnCamera();
        tab.Order(null);
    }

    private static void Header(ULS_TrayTab tab, ULS_TraySection section, ULS_TrayStats stats, float y, int index = -1)
    {
        int tray = section.tray;
        bool current = tray == tab.state.currentTray;
        bool editing = tab.ui.editing;
        bool removing = tab.state.removing.TryGetValue(tray, out int remaining);
        Rect bar = new(0f, y, Width, 30f);
        bool over = Mouse.IsOver(bar);
        Widgets.DrawBoxSolid(bar, !current && (removing || !stats.Ready) ? new Color(0f, 0f, 0f, 0.3f) : White(0.06f));
        if (current) Widgets.DrawHighlight(bar);
        if (tray == tab.target)
        {
            float progress = tab.groups.Intents.TraySwitchProgress(tab.id, tab.state.trayCount);
            if (!editing && progress > 0f) Widgets.DrawBoxSolid(new(0f, y, Width * progress, 30f), White(0.1f));
            GUI.color = White(0.85f);
            Widgets.DrawBox(bar);
            GUI.color = Color.white;
        }
        float right = Width - 5f;
        var button = tab.Button(stats);
        string name = ULS_GroupTrays.DisplayName(tab.selected.Map, tab.id, tray);
        float nameWidth = Text.CalcSize(name.Truncate(120f)).x + 1f;
        string suffix = removing ? "ULS_Inspect_TrayTab_Removing".Translate() : string.Empty;
        float suffixWidth = removing ? Text.CalcSize(suffix).x + 1f : 0f;
        float left = 28f + nameWidth + suffixWidth + 9f;
        bool dragged = false;
        bool control = false;
        if (editing)
        {
            dragged = EditControls(tab, bar, index, left - 3f);
            left += 26f;
            right -= 66f;
        }
        else
        {
            if (removing)
            {
                string pending = "ULS_Inspect_TrayTab_RemovalRemaining".Translate(remaining);
                if (tab.Writable)
                {
                    right -= 50f;
                    Rect cancel = new(right, y + 4f, 50f, 22f);
                    control = Mouse.IsOver(cancel);
                    TooltipHandler.TipRegion(cancel, "ULS_Inspect_TrayTab_CancelRemoval_Desc".Translate());
                    if (Button(cancel, "CancelButton".Translate(), true))
                        ULS_GroupTrays.CancelRemoval(tab.selected.Map, tab.id, tray);
                }
                if (over && !control) TooltipHandler.TipRegion(bar, pending);
            }
            else if (button == ULS_TrayButton.Locked) DrawOrders(tab, stats, y, ref right);
            else if (button != ULS_TrayButton.None)
            {
                right -= 50f;
                DrawSwitch(tab, tray, button, new(right, y + 4f, 50f, 22f));
            }
            control |= over && Event.current.mousePosition.x >= right && button != ULS_TrayButton.None;
            if (over && !control && section.Expandable) Widgets.DrawLightHighlight(bar);
            GUI.color = White(section.Expandable ? 0.9f : 0.22f);
            GUI.DrawTexture(new Rect(5f, y + 6f, 18f, 18f), section.open ? TexButton.Collapse : TexButton.Reveal);
            GUI.color = Color.white;
        }
        Label(new(28f, y, nameWidth, 30f), name, Gray(removing ? 0.5f : current ? 1f : stats.Ready ? 0.78f : 0.5f));
        if (removing) Label(new(28f + nameWidth, y, suffixWidth, 30f), suffix, Gray(0.5f));
        right -= 8f;
        Text.Font = GameFont.Tiny;
        int n = section.rows.Count;
        if (n > 0 || !removing && stats.Ready && !section.raised)
        {
            string count = n == 0 ? "NoneLower".Translate() : "ULS_Inspect_TrayTab_Count".Translate(n);
            float width = Text.CalcSize(count).x + 1f;
            Label(new(right - width, y, width, 30f), count, Gray(0.62f), TextAnchor.MiddleRight);
            right -= width + 8f;
        }
        if (!editing && tray == tab.target)
        {
            string status = tab.Status(out bool blocked);
            float width = Math.Min(right - left, Text.CalcSize(status).x + 1f);
            Label(new(left, y, width, 30f), status, blocked ? new Color(0.94f, 0.32f, 0.28f) : Gray(0.62f));
            left += width + 8f;
        }
        if (!section.open && n > 0 && right - left >= 44f) Icons(section, y, right, right - left, stats.Ready);
        Text.Font = GameFont.Small;
        if (current && tab.ui.Flash > 0)
        {
            GUI.color = White(tab.ui.Flash);
            Widgets.DrawBox(bar);
            GUI.color = Color.white;
        }
        if (dragged)
        {
            Color shade = Widgets.WindowBGFillColor;
            shade.a = 0.5f;
            Widgets.DrawBoxSolid(bar, shade);
        }
        if (!editing && section.Expandable && !control && Widgets.ButtonInvisible(bar, false))
        {
            tab.ui.expanded[tray] = !section.open;
            (section.open ? SoundDefOf.TabClose : SoundDefOf.TabOpen).PlayOneShotOnCamera();
        }
    }

    private static bool EditControls(ULS_TrayTab tab, Rect bar, int index, float renameX)
    {
        float y = bar.y;
        int tray = tab.state.display[index];
        Rect drag = new(6f, y + 7f, 16f, 16f);
        Rect rename = new(renameX, y + 5f, 20f, 20f);
        Rect up = new(Width - 71f, y + 6f, 18f, 18f);
        Rect down = new(Width - 51f, y + 6f, 18f, 18f);
        Rect remove = new(Width - 25f, y + 5f, 20f, 20f);
        bool button = Mouse.IsOver(rename) || Mouse.IsOver(up) || Mouse.IsOver(down) || Mouse.IsOver(remove);
        bool dragged = (Event.current.type != EventType.MouseDown || !button) &&
            ReorderableWidget.Reorderable(tab.ui.dragGroup, bar, highlightDragged: false);
        if (!ReorderableWidget.Dragging)
        {
            if (!button && Mouse.IsOver(bar)) Widgets.DrawLightHighlight(bar);
            TooltipHandler.TipRegion(drag, "ULS_Inspect_TrayTab_Drag_Desc".Translate());
        }
        GUI.color = White(0.8f);
        GUI.DrawTexture(drag, TexButton.DragHash);
        GUI.color = Color.white;
        if (IconButton(rename, TexButton.Rename, "Rename".Translate(), true))
            Find.WindowStack.Add(new Dialog_ULS_RenameTray(new(tab.selected.Map, tab.id, tray)));
        if (IconButton(up, TexButton.ReorderUp, "ULS_Inspect_TrayTab_MoveUp_Desc".Translate(), index > 0)) tab.Move(index, index - 1);
        if (IconButton(down, TexButton.ReorderDown, "ULS_Inspect_TrayTab_MoveDown_Desc".Translate(), index + 1 < tab.state.display.Count))
            tab.Move(index, index + 2);
        string block = ULS_GroupTrays.RemovalBlock(tab.state, tray, tab.target, tab.occupied.Contains(tray));
        if (IconButton(remove, TexButton.Delete, block?.Translate() ?? ULS_TrayTab.RemoveTip(tab.Stats(tray)), block == null))
            ULS_GroupTrays.OrderRemoval(tab.selected.Map, tab.id, tray);
        return dragged;
    }

    private static void Icons(ULS_TraySection section, float y, float right, float width, bool ready)
    {
        var kinds = section.Kinds();
        int slots = (int)(width / 22f);
        int drawn = kinds.Count <= slots ? kinds.Count : slots - 1;
        string more = string.Empty;
        float suffix = 0f;
        while (drawn < kinds.Count)
        {
            more = "ULS_Inspect_TrayTab_MoreKinds".Translate(kinds.Count - drawn);
            suffix = Text.CalcSize(more).x + 2f;
            if (drawn * 22f + suffix <= width) break;
            if (--drawn == 0) return;
        }
        float x = right - drawn * 22f - suffix;
        for (int i = 0; i < drawn; i++)
            Widgets.ThingIcon(new(x + 22f * i, y + 5f, 20f, 20f), kinds[i].thing, ready ? 0.9f : 0.6f);
        if (suffix > 0f) Label(new(right - suffix, y, suffix, 30f), more, Gray(0.62f));
        Rect rect = new(x, y, right - x, 30f);
        if (ReorderableWidget.Dragging || !Mouse.IsOver(rect)) return;
        string tip = string.Join("\n", kinds.Take(10).Select(k => "ULS_Inspect_TrayTab_SummaryLine".Translate(k.thing.LabelNoCount, k.count)));
        if (kinds.Count > 10) tip += "\n" + "Etc".Translate();
        TooltipHandler.TipRegion(rect, tip);
    }

    private static void DrawSwitch(ULS_TrayTab tab, int tray, ULS_TrayButton button, Rect rect)
    {
        bool cancel = button == ULS_TrayButton.Cancel;
        bool enabled = cancel || button == ULS_TrayButton.Switch;
        if (Mouse.IsOver(rect))
        {
            string tip = button switch
            {
                ULS_TrayButton.Cancel => "ULS_Inspect_TrayTab_CancelSwitch_Desc".Translate(),
                ULS_TrayButton.Current => "ULS_Inspect_TrayTab_Current_Desc".Translate(),
                ULS_TrayButton.Disabled => "ULS_Inspect_TrayTab_SwitchRejected".Translate(
                    ULS_GroupLiftVerdictText.ReasonText(tab.groups.Commands.EvaluateGroupIdentity(tab.id))),
                _ => "ULS_Inspect_TrayTab_Switch_Desc".Translate()
            };
            TooltipHandler.TipRegion(rect, tip);
            if (button == ULS_TrayButton.Switch && tab.Preview) tab.groups.TrayTab.hover = new(tab.id, tray);
        }
        if (!Button(rect, cancel ? "CancelButton".Translate() : "ULS_Inspect_TrayTab_Switch".Translate(), enabled)) return;
        if (cancel) tab.Request(tab.state.currentTray, false);
        else tab.Switch(tray);
    }

    private static void DrawOrders(ULS_TrayTab tab, ULS_TrayStats stats, float y, ref float right)
    {
        int tray = stats.tray;
        right -= 20f;
        Rect locked = new(right, y + 5f, 20f, 20f);
        GUI.color = White(0.9f);
        GUI.DrawTexture(locked, Locked);
        GUI.color = Color.white;
        TooltipHandler.TipRegion(locked, "ULS_Inspect_TrayTab_Locked_Desc".Translate(stats.Missing));
        if (tab.Expansion(stats, out string tip) is { } fill)
        {
            right -= 54f;
            Rect rect = new(right, y + 4f, 50f, 22f);
            TooltipHandler.TipRegion(rect, tip);
            if (Button(rect, "ULS_Inspect_TrayTab_Fill".Translate(), fill == ULS_TrayExpandBlock.None)) tab.Order(tray);
        }
        if (tab.Writable && stats.ordered > 0)
        {
            right -= 54f;
            Rect rect = new(right, y + 4f, 50f, 22f);
            TooltipHandler.TipRegion(rect, "ULS_Inspect_TrayTab_CancelOrders_Desc".Translate());
            if (Button(rect, "CancelButton".Translate(), true)) tab.CancelOrders(tray);
        }
        right -= 80f;
        Rect count = new(right, y + 7f, 76f, 16f);
        Widgets.DrawBoxSolid(count, new Color(0f, 0f, 0f, 0.55f));
        Widgets.DrawBoxSolid(new(right, y + 7f, 76f * stats.owned / stats.total, 16f), new Color(0.12f, 0.38f, 0.41f));
        if (Mouse.IsOver(count)) Widgets.DrawHighlight(count);
        Text.Font = GameFont.Tiny;
        Label(count, "ULS_Inspect_TrayTab_BuildCount".Translate(stats.owned, stats.total), stats.Warning ? Warning : Color.white, TextAnchor.MiddleCenter);
        Text.Font = GameFont.Small;
        if (!Mouse.IsOver(count)) return;
        TooltipHandler.TipRegion(count, tab.CountTip(stats));
        tab.groups.TrayTab.hover = new(tab.id, tray, outline: stats.Warning ? Warning : OrderLine);
        if (Event.current.type == EventType.MouseDown && Event.current.button is 0 or 1)
        {
            tab.Cycle(tray, Event.current.button == 1);
            Event.current.Use();
        }
    }

    private static bool IconButton(Rect rect, Texture2D texture, string tip, bool enabled)
    {
        bool dragging = ReorderableWidget.Dragging;
        if (!dragging) TooltipHandler.TipRegion(rect, tip);
        GUI.color = !enabled ? Gray(0.45f) : !dragging && Mouse.IsOver(rect) ? GenUI.MouseoverColor : White(0.85f);
        GUI.DrawTexture(rect, texture);
        GUI.color = Color.white;
        if (dragging) return false;
        if (!enabled)
        {
            ULS_DisabledButton.RejectClick(rect);
            return false;
        }
        if (!Widgets.ButtonInvisible(rect)) return false;
        SoundDefOf.Click.PlayOneShotOnCamera();
        return true;
    }
}
