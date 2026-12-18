namespace Universal_Lift_Structure;

internal sealed class ULS_TrayOrder : IExposable
{
    internal List<int> values = new();
    internal ULS_TrayOrder Copy() => new() { values = new(values) };

    public void ExposeData()
    {
        Scribe_Collections.Look(ref values, "values", LookMode.Value);
        values ??= new();
    }
}

internal sealed class ULS_TrayNames : IExposable
{
    internal Dictionary<int, string> values = new();
    internal ULS_TrayNames Copy() => new() { values = new(values) };

    public void ExposeData()
    {
        Scribe_Collections.Look(ref values, "values", LookMode.Value, LookMode.Value);
        values ??= new();
    }
}

public partial class ULS_ControllerGroupMapComponent
{
    internal Dictionary<int, ULS_TrayOrder> trayOrderByGroupId = new();
    internal Dictionary<int, ULS_TrayNames> trayNamesByGroupId = new();

    internal void CopyTrayLabels(int from, int to)
    {
        ApplyRow(ULS_GroupKeyedOp.Copy, trayOrderByGroupId, from, to, null, row => row.Copy());
        ApplyRow(ULS_GroupKeyedOp.Copy, trayNamesByGroupId, from, to, null, row => row.Copy());
    }

    internal string TrayName(int id, int tray) => trayNamesByGroupId.GetValueOrDefault(id)?.values.GetValueOrDefault(tray);

    internal void ForgetTray(int id, int tray)
    {
        trayNamesByGroupId.GetValueOrDefault(id)?.values.Remove(tray);
        trayOrderByGroupId.GetValueOrDefault(id)?.values.RemoveAll(t => t == tray);
    }

    internal void InvalidateTrayViews(int id)
    {
        TrayTab.Invalidate();
        if (!TryGetGroupControllerCells(id, out var cells)) return;
        foreach (var cell in cells)
            if (ULS_Utility.TryGetControllerAt(map, cell, out var controller)) controller.InvalidateGizmoCache();
    }
}

internal static partial class ULS_GroupTrays
{
    internal static void PrepareNewTray(Map map, int id, ULS_GroupTrayState state, int tray)
    {
        if (state.Contains(tray)) return;
        var groups = map.GetComponent<ULS_ControllerGroupMapComponent>();
        groups.ForgetTray(id, tray);
        if (state.trays.Count > 0 && tray < state.trays[^1])
            groups.trayOrderByGroupId[id] = new() { values = new(state.display) };
    }

    internal static string DefaultName(int tray) => "ULS_Inspect_TrayTab_DefaultName".Translate(tray + 1);

    internal static string DisplayName(Map map, int id, int tray) =>
        map.GetComponent<ULS_ControllerGroupMapComponent>().TrayName(id, tray) ?? DefaultName(tray);

    internal static void Rename(Map map, int id, int tray, string name)
    {
        if (!TryGetState(map, id, out var state) || !state.Contains(tray))
        {
            ULS_LogText.Report("ULS_Log_Warning_Gameplay_GroupTrays_RenameMissing", map, id, tray);
            return;
        }
        var groups = map.GetComponent<ULS_ControllerGroupMapComponent>();
        var names = groups.trayNamesByGroupId;
        name = name.Trim();
        if (name.Length == 0 || name == DefaultName(tray)) names.GetValueOrDefault(id)?.values.Remove(tray);
        else
        {
            if (!names.TryGetValue(id, out var row)) names[id] = row = new();
            row.values[tray] = name;
        }
        groups.InvalidateTrayViews(id);
    }

    internal static void Reorder(Map map, int id, List<int> displayed, int from, int to)
    {
        if (!TryGetState(map, id, out var state) || !state.display.SequenceEqual(displayed)) return;
        var groups = map.GetComponent<ULS_ControllerGroupMapComponent>();
        var order = state.display;
        order.Insert(to, order[from]);
        order.RemoveAt(from < to ? from : from + 1);
        groups.trayOrderByGroupId[id] = new() { values = order };
        groups.InvalidateTrayViews(id);
    }
}
