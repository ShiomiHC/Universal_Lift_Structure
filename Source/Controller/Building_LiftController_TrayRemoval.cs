namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    private List<ULS_TrayWorkOrder> trayRemovalQueue = new();
    private float trayRemovalWorkDone;
    internal bool HasTrayRemoval => trayRemovalQueue.Count != 0;
    internal int TrayRemovalHeadId => HasTrayRemoval ? trayRemovalQueue[0].id : -1;
    internal ULS_ReadOnlyListView<ULS_TrayWorkOrder> TrayRemovalOrders => new(trayRemovalQueue);
    internal float TrayRemovalProgress => Math.Min(1f, trayRemovalWorkDone / TrayExpansionCost.WorkForLayer(TrayLayers));

    private void NormalizeTrayRemoval()
    {
        trayRemovalQueue ??= new();
        var head = trayRemovalQueue.FirstOrDefault();
        HashSet<int> seen = new();
        HashSet<int> ids = new();
        trayRemovalQueue.RemoveAll(order =>
        {
            if (order != null && HasTray(order.tray) && seen.Add(order.tray)) return false;
            ULS_LogText.Report("ULS_Log_Warning_Save_TrayRemoval_Dropped", this, order?.tray ?? -1);
            return true;
        });
        foreach (var order in trayRemovalQueue)
        {
            trayWorkOrderNextId = Math.Max(trayWorkOrderNextId, order.id + 1);
            if (order.id >= 0 && ids.Add(order.id)) continue;
            order.id = trayWorkOrderNextId++;
            ids.Add(order.id);
            ULS_LogText.Report("ULS_Log_Warning_Save_TrayRemoval_DuplicateId", this, order.tray, order.id);
        }
        if ((!HasTrayRemoval || head != trayRemovalQueue[0]) && trayRemovalWorkDone != 0f)
        {
            trayRemovalWorkDone = 0f;
            ULS_LogText.Report("ULS_Log_Warning_Save_TrayRemoval_WorkCleared", this);
        }
    }

    internal bool HasContentOnTray(int tray)
    {
        List<ULS_LoweredRecord> records = new();
        ULS_ControllerContainers.RecordsCovering(Map, Position, ULS_TrayScope.All, records);
        return records.Exists(r => (r.stowedTray < 0 ? CurrentTray : r.stowedTray) == tray);
    }

    internal void OrderTrayRemoval(int tray)
    {
        if (!HasTray(tray)) CancelTrayExpansion(tray);
        else
        {
            trayRemovalQueue.Add(new() { tray = tray, id = trayWorkOrderNextId++ });
            SyncTrayExpansion();
        }
    }

    internal void CancelTrayRemoval(int tray)
    {
        int index = trayRemovalQueue.FindIndex(order => order.tray == tray);
        if (index < 0) return;
        trayRemovalQueue.RemoveAt(index);
        if (index == 0) trayRemovalWorkDone = 0f;
        SyncTrayExpansion();
    }

    internal bool DoTrayRemovalWork(float work)
    {
        trayRemovalWorkDone += work;
        if (trayRemovalWorkDone < TrayExpansionCost.WorkForLayer(TrayLayers)) return false;
        FinishTrayRemoval();
        return true;
    }

    internal void FinishTrayRemoval()
    {
        int tray = trayRemovalQueue[0].tray;
        CancelTrayRemoval(tray);
        RemoveLayer(tray);
        ULS_GroupTrays.FinishRemovalUpdate(Map, ControllerGroupId, tray);
    }

    private void RemoveLayer(int tray)
    {
        if (tray == CurrentTray || HasContentOnTray(tray) || !trays.Remove(tray))
        {
            ULS_LogText.Report("ULS_Log_Warning_Gameplay_TrayRemoval_Blocked", this, tray);
            return;
        }
        NotifyTraysWritten();
        NotifyLayerChanged(tray);
        int cost = TrayExpansionCost.countPerLayer;
        PlaceTrayRefund(Map, Position, Math.Min(cost, GenMath.RoundRandom(cost * def.resourcesFractionWhenDeconstructed)),
            DestroyMode.Deconstruct);
    }
}
