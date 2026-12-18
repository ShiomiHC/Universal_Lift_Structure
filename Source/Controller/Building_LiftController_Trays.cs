namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    private List<int> trays = new List<int> { 0 };

    private int currentTray;

    internal ULS_ReadOnlyListView<int> Trays => new ULS_ReadOnlyListView<int>(trays);

    internal int TrayLayers => trays.Count;

    internal int CurrentTray => currentTray;

    internal bool HasTray(int tray) => trays.BinarySearch(tray) >= 0;

    internal void AddTray(int tray)
    {
        int index = trays.BinarySearch(tray);
        if (index >= 0)
        {
            return;
        }

        trays.Insert(~index, tray);
        NotifyTraysWritten();
        if (HasTrayExpansion) CancelTrayExpansion(tray);
        NotifyLayerChanged(tray);
    }

    private void NotifyTraysWritten()
    {
        if (Spawned)
        {
            GroupComp.NotifyTraysChanged();
        }
    }

    private void NotifyLayerChanged(int tray)
    {
        InvalidateGizmoCache();
        if (!Spawned || controllerGroupId < 1 || !GroupComp.TryGetGroupControllerCells(controllerGroupId, out var cells))
        {
            return;
        }

        foreach (var cell in cells)
        {
            if (cell != Position && ULS_Utility.TryGetControllerAt(Map, cell, out var member) && member.HasTray(tray))
            {
                return;
            }
        }

        GroupComp.RefreshGroupPassageFacts(controllerGroupId);
        ULS_AutoGroupPathing.NotifyPassageChanged(Map, controllerGroupId);
    }

    private void NormalizeTraysAfterLoad()
    {
        trays ??= new List<int>();
        if (trays.Exists(tray => tray < 0))
        {
            string dropped = trays.Where(tray => tray < 0).Distinct().OrderBy(tray => tray).Select(tray => tray.ToString()).ToCommaList();
            trays.RemoveAll(tray => tray < 0);
            ULS_LogText.Report("ULS_Log_Warning_Save_LiftController_NegativeTrayDropped", this, dropped);
        }

        if (trays.Count == 0)
        {
            trays.Add(0);
        }

        trays.Sort();
        for (int i = trays.Count - 1; i > 0; i--)
        {
            if (trays[i] == trays[i - 1])
            {
                trays.RemoveAt(i);
            }
        }

        if (currentTray >= 0 && HasTray(currentTray))
        {
            return;
        }

        if (currentTray < 0)
        {
            int loaded = currentTray;
            currentTray = trays[0];
            ULS_LogText.Report("ULS_Log_Warning_Save_LiftController_CurrentTrayNegative", this, loaded, currentTray);
        }
        else
        {
            trays.Insert(~trays.BinarySearch(currentTray), currentTray);
            ULS_LogText.Report("ULS_Log_Warning_Save_LiftController_CurrentTrayMissing", this, currentTray);
        }
    }

    internal void SwitchCurrentTrayTo(int tray)
    {
        currentTray = tray;
        restPlatformDepth = -1f;
        DirtyLoweredGhost();
        InvalidateGizmoCache();
    }

    internal void StowLinkMaskInto(ULS_LoweredRecord record)
    {
        record.stowedLinkMaskOffsets = loweredLinkMaskOffsets ?? new List<IntVec3>();
        record.stowedLinkMaskValues = loweredLinkMaskValues ?? new List<byte>();
        loweredLinkMaskOffsets = new List<IntVec3>();
        loweredLinkMaskValues = new List<byte>();
    }

    internal void TakeLinkMaskFrom(ULS_LoweredRecord record)
    {
        loweredLinkMaskOffsets = record.stowedLinkMaskOffsets ?? new List<IntVec3>();
        loweredLinkMaskValues = record.stowedLinkMaskValues ?? new List<byte>();
        record.stowedLinkMaskOffsets = null;
        record.stowedLinkMaskValues = null;
    }

    internal void ReplaceTrays(List<int> sortedTrays, int current)
    {
        trays = sortedTrays;
        NotifyTraysWritten();
        if (HasTrayExpansion)
        {
            foreach (int tray in trays) CancelTrayExpansion(tray);
        }
        currentTray = current;
        InvalidateGizmoCache();
    }

    private void TransferTraysTo(Building_LiftController target)
    {
        target.trays = new List<int>(trays);
        target.NotifyTraysWritten();
        target.currentTray = currentTray;
    }

    private void ResetTraysForLeave()
    {
        trayRemovalQueue.Clear();
        trayRemovalWorkDone = 0f;
        int layers = TrayLayers;
        trays.Clear();
        for (int i = 0; i < layers; i++)
        {
            trays.Add(i);
        }

        NotifyTraysWritten();
        currentTray = 0;
    }
}
