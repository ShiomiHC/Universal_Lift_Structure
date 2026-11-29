namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    [ULS_ScratchBuffer]
    private static readonly List<string> TmpLoweredLabels = new();

    private const int InspectLoweredLabelLimit = 6;

    internal bool RaiseOutRecord(ULS_LoweredRecord record, Map map)
    {
        if (ULS_ControllerContainers.ContainerOf(record) is { } container)
        {
            return container.RaiseOutRecord(record, map);
        }

        ULS_LogText.Report("ULS_Log_Error_Internal_LiftController_RecordWithoutContainer", map, this, record.thing?.LabelCap);
        return false;
    }

    private const int LoweredSettleIntervalTicks = GenTicks.TickLongInterval;

    internal bool HasLoweredSettlementWork => Spawned && Map != null && ULS_ControllerContainers.AnyRecordAnchoredAt(Map, Position);

    internal int LoweredSettleEarliestDueTick => loweredSettleGate?.EarliestSlowDueTick ?? int.MinValue;

    internal float LoweredSettleSlotOpensAt => loweredSettleGate?.SlowSlotOpensAt ?? float.NegativeInfinity;

    internal void TickLoweredSettlement(bool selected)
    {
        loweredSettleGate ??= new ULS_RefreshGate(thingIDNumber, LoweredSettleIntervalTicks);
        if (loweredSettleGate.Due(fast: selected))
        {
            MaterializeLowered();
        }
    }

    internal bool MaterializeLowered()
    {
        int now = Find.TickManager.TicksGame;
        bool changed = false;
        using var _anchored = new PooledList<ULS_LoweredRecord>(out var anchored);
        CollectAnchoredRecords(anchored);
        for (int i = 0; i < anchored.Count; i++)
        {
            ULS_LoweredRecord record = anchored[i];
            Thing thing = record.thing;
            if (thing == null || thing.Destroyed || thing.holdingOwner?.Owner is not Thing_ULS_ControllerContainer)
            {
                continue;
            }

            if (thing is Pawn pawn)
            {
                ULS_LoweredElapsed.ExpireStun(pawn, record, now);
            }
            else if (ULS_LoweredElapsed.Settle(record, thing, now))
            {
                thing.Destroy();
                changed = true;
            }
        }

        if (changed)
        {
            DirtyLoweredGhost();
            InvalidateGizmoCache();
        }

        return changed;
    }

    internal void RaiseOutLowered(Map map, bool buildings)
    {
        MaterializeLowered();
        using var _ = new PooledList<ULS_LoweredRecord>(out var anchored);
        ULS_ControllerContainers.RecordsAnchoredAt(map, Position, anchored);
        for (int i = 0; i < anchored.Count; i++)
        {
            if (anchored[i].thing is { } content && ULS_LoweredContents.IsStructure(content) == buildings)
            {
                RaiseOutRecord(anchored[i], map);
            }
        }

        InvalidateGizmoCache();
    }

    internal void CollectRaiseOutRecords(List<(Building_LiftController holder, ULS_LoweredRecord record)> outRecords)
    {
        MaterializeLowered();
        using var _ = new PooledList<ULS_LoweredRecord>(out var anchored);
        CollectAnchoredRecords(anchored);
        for (int i = 0; i < anchored.Count; i++)
        {
            outRecords.Add((this, anchored[i]));
        }
    }

    internal void DisposeRecord(ULS_LoweredRecord record, Map map,
        ULS_LoweredDisposition disposition = ULS_LoweredDisposition.RefundInPlace)
    {
        if (ULS_ControllerContainers.ContainerOf(record) is not { } container)
        {
            ULS_LogText.Report("ULS_Log_Error_Internal_LiftController_RecordWithoutContainer", map, this, record.thing?.LabelCap);
            return;
        }

        map ??= container.MapHeld;
        if (map == null)
        {
            ULS_LogText.Report("ULS_Log_Error_Loss_LiftController_DisposeOffMapContainer", this, container);
            return;
        }

        container.DisposeRecord(record, map, disposition);
    }

    internal void CollectLoweredBuildingRecords(List<ULS_LoweredRecord> outRecords)
    {
        using var _ = new PooledList<ULS_LoweredRecord>(out var anchored);
        CollectAnchoredRecords(anchored);
        for (int i = 0; i < anchored.Count; i++)
        {
            if (anchored[i].thing is { } content && ULS_LoweredContents.IsStructure(content))
            {
                outRecords.Add(anchored[i]);
            }
        }
    }

    private void CollectLoweredLabels(List<string> outLabels)
    {
        if (!Spawned || Map == null)
        {
            return;
        }

        using var _ = new PooledList<ULS_LoweredRecord>(out var covering);
        ULS_ControllerContainers.RecordsCovering(Map, Position, covering);
        for (int i = 0; i < covering.Count; i++)
        {
            if (covering[i].thing is { } content && ULS_LoweredContents.IsEdificeThing(content))
            {
                outLabels.Add(content.LabelCap);
            }
        }

        for (int i = 0; i < covering.Count; i++)
        {
            if (covering[i].thing is { } content && !ULS_LoweredContents.IsEdificeThing(content))
            {
                outLabels.Add(content.LabelCap);
            }
        }
    }
}
