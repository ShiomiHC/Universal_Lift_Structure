namespace Universal_Lift_Structure;

internal static partial class ULS_GroupTrays
{
    internal static HashSet<int> OccupiedTrays(Map map, int id)
    {
        HashSet<int> occupied = new();
        List<Building_LiftController> members = new();
        CollectMembers(map, map.GetComponent<ULS_ControllerGroupMapComponent>(), id, members);
        List<ULS_LoweredRecord> records = new();
        foreach (var member in members)
        {
            records.Clear();
            ULS_ControllerContainers.RecordsCovering(map, member.Position, ULS_TrayScope.All, records);
            foreach (var record in records)
                occupied.Add(record.stowedTray < 0 ? member.CurrentTray : record.stowedTray);
        }
        return occupied;
    }

    internal static string RemovalBlock(ULS_GroupTrayState state, int tray, int target, bool occupied)
    {
        if (!state.Contains(tray)) return "ULS_Reason_Group_TrayNotReady";
        if (occupied) return "ULS_Inspect_TrayTab_RemoveRejected_Occupied";
        if (state.currentTray == tray) return "ULS_Inspect_TrayTab_RemoveRejected_Current";
        if (target == tray) return "ULS_Inspect_TrayTab_RemoveRejected_SwitchTarget";
        return state.removing.ContainsKey(tray) ? "ULS_Reason_Group_TrayRemoving" : null;
    }

    internal static void OrderRemoval(Map map, int id, int tray)
    {
        var groups = map.GetComponent<ULS_ControllerGroupMapComponent>();
        List<Building_LiftController> members = new();
        if (!CollectMembers(map, groups, id, members)) return;
        if (!groups.Intents.TryGetTraySwitch(id, out int target, out _, out _)) target = -1;
        if (RemovalBlock(Build(members), tray, target, members.Exists(m => m.HasContentOnTray(tray))) != null) return;
        foreach (var member in members) member.OrderTrayRemoval(tray);
        FinishRemovalUpdate(map, id, tray);
    }

    internal static void FinishRemovals(Map map, int id)
    {
        List<Building_LiftController> members = new();
        CollectMembers(map, map.GetComponent<ULS_ControllerGroupMapComponent>(), id, members);
        foreach (var member in members)
            while (member.HasTrayRemoval) member.FinishTrayRemoval();
    }

    internal static void FinishRemovalUpdate(Map map, int id, int tray)
    {
        var groups = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (TryGetState(map, id, out var state) && !state.Contains(tray)) groups.ForgetTray(id, tray);
        groups.InvalidateTrayViews(id);
    }

    internal static void CancelRemoval(Map map, int id, int tray)
    {
        var groups = map.GetComponent<ULS_ControllerGroupMapComponent>();
        List<Building_LiftController> members = new();
        CollectMembers(map, groups, id, members);
        foreach (var member in members) member.CancelTrayRemoval(tray);
        groups.InvalidateTrayViews(id);
    }
}
