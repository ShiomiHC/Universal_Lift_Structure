namespace Universal_Lift_Structure;

internal sealed class ULS_TrayTabState
{
    internal Vector2 scroll;
    internal bool editing;
    internal int dragGroup = -1;
    internal readonly Dictionary<int, bool> expanded = new();
    internal readonly Dictionary<int, int> cycle = new();
    private int lastCurrent = -1;
    private float flashStart = float.NegativeInfinity;
    internal float Flash => Math.Clamp(1f - (Time.realtimeSinceStartup - flashStart) / 0.9f, 0f, 1f);

    internal void Observe(ULS_GroupTrayState state)
    {
        foreach (int tray in expanded.Keys)
            if (!state.Contains(tray)) expanded.Remove(tray);
        foreach (int tray in cycle.Keys)
            if (!state.Contains(tray)) cycle.Remove(tray);
        if (lastCurrent >= 0 && lastCurrent != state.currentTray) flashStart = Time.realtimeSinceStartup;
        lastCurrent = state.currentTray;
    }

    internal bool Open(int tray) => !editing && expanded.GetValueOrDefault(tray, tray == lastCurrent);
}

internal sealed class ULS_TraySection(int tray)
{
    internal readonly int tray = tray;
    internal readonly List<ULS_LoweredRecord> rows = new();
    internal float top, bottom;
    internal bool raised, open;
    internal bool Expandable => rows.Count > 0 || raised;
    internal float RowY(int index) => top + 30f + index * 28f;
    internal static bool Bright(ULS_LoweredRecord record, IntVec3 cell) => ULS_LoweredPlacement.Footprint(record).Contains(cell);

    internal void Sort()
    {
        Dictionary<IntVec3, IntVec3> owners = new();
        foreach (var record in rows)
        {
            if (!ULS_LoweredContents.IsEdificeThing(record.thing)) continue;
            foreach (var cell in ULS_LoweredPlacement.Footprint(record)) owners[cell] = ULS_LoweredPlacement.Anchor(record);
        }

        var order = Comparer<IntVec3>.Create(ULS_GroupTrays.ReadingOrder);
        var sorted = rows.OrderBy(r =>
        {
            var anchor = ULS_LoweredPlacement.Anchor(r);
            return owners.GetValueOrDefault(anchor, anchor);
        }, order).ThenByDescending(r => ULS_LoweredContents.IsEdificeThing(r.thing))
            .ThenBy(ULS_LoweredPlacement.Anchor, order).ToArray();
        rows.Clear();
        rows.AddRange(sorted);
    }

    internal List<(Thing thing, int count)> Kinds() => rows.Select(r => r.thing.GetInnerIfMinified())
        .GroupBy(t => (t.def, t.Stuff, pawn: t as Pawn)).OrderByDescending(g => g.Key.pawn != null)
        .ThenByDescending(g => g.Count()).Select(g => (g.First(), g.Count())).ToList();
}

internal sealed class ULS_TrayLayout
{
    internal readonly List<ULS_TraySection> sections = new();
    internal bool Single => sections.Count == 1;
    internal float newTrayY;
    private readonly int membership, content, current;
    private readonly bool raised, consistent;

    internal bool Matches(int members, int revision, ULS_GroupTrayState state, ULS_TrayTabState ui, bool up)
    {
        if (membership != members || content != revision || current != state.currentTray || raised != up ||
            !consistent || !state.consistent || sections.Count != state.display.Count) return false;
        for (int i = 0; i < sections.Count; i++)
        {
            var section = sections[i];
            if (section.tray != state.display[i] || section.open != (Single || section.Expandable && ui.Open(section.tray))) return false;
        }
        return true;
    }

    internal ULS_TrayLayout(Building_LiftController selected, ULS_GroupTrayState state, ULS_TrayTabState ui,
        int members, int revision, bool up)
    {
        membership = members;
        content = revision;
        current = state?.currentTray ?? selected.CurrentTray;
        raised = up;
        consistent = state?.consistent == true;
        var map = selected.Map;
        if (state == null)
        {
            sections.Add(new(current));
            ULS_ControllerContainers.RecordsAnchoredAt(map, selected.Position, ULS_TrayScope.Current, sections[0].rows);
        }
        else
        {
            foreach (int tray in state.display) sections.Add(new(tray));
            var byTray = sections.ToDictionary(s => s.tray);
            List<Building_LiftController> group = new();
            List<ULS_LoweredRecord> records = new();
            ULS_GroupTrays.CollectMembers(map, map.GetComponent<ULS_ControllerGroupMapComponent>(), selected.ControllerGroupId, group);
            foreach (var member in group)
            {
                records.Clear();
                ULS_ControllerContainers.RecordsAnchoredAt(map, member.Position, ULS_TrayScope.All, records);
                foreach (var record in records)
                {
                    if (record.stowedTray < 0) byTray[member.CurrentTray].rows.Add(record);
                    else if (byTray.TryGetValue(record.stowedTray, out var section)) section.rows.Add(record);
                }
            }
        }

        float y = Single ? -5f : 0f;
        foreach (var section in sections)
        {
            section.Sort();
            section.top = y;
            section.raised = !Single && up && section.tray == current && section.rows.Count == 0;
            section.open = Single || section.Expandable && ui.Open(section.tray);
            y += 30f;
            if (section.open) y += section.rows.Count == 0 ? 25f : section.rows.Count * 28f;
            section.bottom = y;
            y += Single ? 6f : 4f;
        }
        newTrayY = y;
    }

    internal ULS_TraySection Sticky(float scroll) => Single ? null :
        sections.Find(s => s.open && s.top < scroll && s.bottom + 4f > scroll);

    internal IEnumerable<float> BrightRows(IntVec3 cell)
    {
        foreach (var section in sections)
        {
            if (!section.open) continue;
            for (int i = 0; i < section.rows.Count; i++)
                if (ULS_TraySection.Bright(section.rows[i], cell)) yield return section.RowY(i);
        }
    }
}

internal sealed class ULS_TrayTabCache
{
    private readonly Dictionary<int, ULS_TrayTabState> states = new();
    private int lastGroup = -1, lastFrame = -1, statsFrame = -1;
    private Building_LiftController previous;
    internal Building_LiftController rowJump;
    internal ULS_TrayHover hover;
    private ULS_TrayLayout layout;
    private readonly List<ULS_TrayStats> stats = new();

    internal void Discard(int id)
    {
        states.Remove(id);
        if (id != lastGroup) return;
        layout = null;
        hover = null;
        previous = rowJump = null;
        lastGroup = statsFrame = -1;
    }

    internal void Invalidate()
    {
        statsFrame = -1;
        layout = null;
    }

    internal void ExitEdit()
    {
        if (states.TryGetValue(lastGroup, out var ui)) ui.editing = false;
    }

    internal ULS_TrayTab Read(Building_LiftController selected)
    {
        Map map = selected.Map;
        int id = selected.ControllerGroupId;
        var groups = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (id != lastGroup) ExitEdit();
        if (!ULS_GroupTrays.TryGetState(map, id, out var state))
        {
            ExitEdit();
            ULS_LogText.ReportOnce("ULS_Log_Error_Visual_GroupTrays_TabMissing", id, id);
            return new(selected, null, new(), new(selected, null, null, 0, 0, false), []);
        }

        int frame = RealTime.frameCount;
        if (lastGroup != id || lastFrame != frame && lastFrame != frame - 1)
        {
            groups.TrayExpansion.ExpireReach(id);
            hover = null;
            Invalidate();
        }
        if (!states.TryGetValue(id, out var ui)) states[id] = ui = new();
        if (state.display.Count <= 1 || selected.Faction != Faction.OfPlayer) ui.editing = false;
        ui.Observe(state);
        int membership = groups.GetMembershipRevision(id);
        var containers = ULS_ControllerContainerMapComponent.For(map);
        containers.EnsureIndex();
        bool up = groups.GetGroupRestState(id, out var rest) == ULS_GroupRestState.Uniform && rest == ULS_RestPosition.Raised;
        if (lastGroup != id || layout == null || !layout.Matches(membership, containers.ContentRevision, state, ui, up))
            layout = new(selected, state, ui, membership, containers.ContentRevision, up);
        if (statsFrame != frame || stats.Count != state.display.Count || stats.Where((t, i) => t.tray != state.display[i]).Any())
        {
            ULS_GroupTrayExpansion.CollectTrayStats(map, id, stats);
            statsFrame = frame;
        }

        if (previous != selected && rowJump != selected)
        {
            float y = layout.BrightRows(selected.Position).FirstOrDefault(-1f);
            float scroll = ui.scroll.y;
            float pinned = layout.Sticky(scroll) is { } sticky ? Math.Min(30f, sticky.bottom + 4f - scroll) : 0f;
            if (y >= 0f && (y < scroll + pinned || y + 28f > scroll + 410f)) ui.scroll.y = Math.Max(0f, y - 410f / 3f);
        }
        previous = selected;
        rowJump = null;
        lastFrame = frame;
        lastGroup = id;
        return new(selected, state, ui, layout, stats);
    }
}
