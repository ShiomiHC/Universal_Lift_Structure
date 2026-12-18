using System.Runtime.CompilerServices;

namespace Universal_Lift_Structure;

public class ULS_ControllerContainerMapComponent : MapComponent, IThingHolder
{
    private ThingOwner<Thing_ULS_ControllerContainer> containers;

    private readonly Dictionary<IntVec3, List<ULS_LoweredRecord>> coveringIndex = new();

    private readonly Dictionary<IntVec3, List<ULS_LoweredRecord>> stowedIndex = new();

    private readonly Dictionary<ULS_LoweredRecord, (IntVec3 anchor, CellRect footprint)> indexed = new();

    internal int ContentRevision { get; private set; }
    private bool indexDirty = true;

    private readonly HashSet<ULS_LoweredRecord> damaged = new();

    private readonly HashSet<ULS_LoweredRecord> repairPending = new();

    internal IReadOnlySet<ULS_LoweredRecord> Damaged
    {
        get
        {
            EnsureIndex();
            if (repairPending.Count > 0)
            {
                foreach (ULS_LoweredRecord record in repairPending)
                {
                    CheckRepair(record, true);
                }

                repairPending.Clear();
            }

            return damaged;
        }
    }

    internal void RefreshRepairs()
    {
        EnsureIndex();
        foreach (ULS_LoweredRecord record in indexed.Keys)
        {
            if (record.thing is Building)
            {
                CheckRepair(record, true);
            }
        }

        repairPending.Clear();
    }

    internal void CheckRepair(ULS_LoweredRecord record, bool immediate)
    {
        Thing thing = record.thing;
        if (immediate)
        {
            record.repairable = thing.def.useHitPoints && thing.def.building.repairable;
            record.repairMaxHp = record.repairable ? thing.MaxHitPoints : 0;
        }

        bool needed = record.repairable && thing.HitPoints < record.repairMaxHp;
        if (needed == record.needsRepair)
        {
            return;
        }

        record.needsRepair = needed;
        if (needed)
        {
            damaged.Add(record);
        }
        else
        {
            damaged.Remove(record);
        }
    }

    private bool mapRemoved;

    internal bool LegacyCoverageDeferred { get; set; }

    private bool contentBatchOpen;
    private readonly HashSet<IntVec3> pendingAnchors = new();
    private readonly HashSet<IntVec3> pendingCoverage = new();

    public ULS_ControllerContainerMapComponent(Map map) : base(map)
    {
        containers = new ThingOwner<Thing_ULS_ControllerContainer>(this);
    }

    private static readonly ConditionalWeakTable<Map, ULS_ControllerContainerMapComponent> ByMap = new();

    internal static ULS_ControllerContainerMapComponent For(Map map)
    {
        if (map == null)
        {
            return null;
        }

        if (ByMap.TryGetValue(map, out ULS_ControllerContainerMapComponent cached))
        {
            return cached;
        }

        ULS_ControllerContainerMapComponent component = map.GetComponent<ULS_ControllerContainerMapComponent>();
        if (component != null)
        {
            ByMap.AddOrUpdate(map, component);
        }

        return component;
    }

    internal bool IsMapRemoved => mapRemoved;

    internal IReadOnlyList<Thing_ULS_ControllerContainer> AllContainers => containers.InnerListForReading;

    public IThingHolder ParentHolder => map;

    public ThingOwner GetDirectlyHeldThings() => containers;

    public void GetChildHolders(List<IThingHolder> outChildren)
    {
        ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, containers);
    }

    internal bool Add(Thing_ULS_ControllerContainer container)
    {
        if (mapRemoved || !containers.TryAdd(container))
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_ControllerContainer_ComponentRejected", map, container);
            return false;
        }

        return true;
    }

    internal void OnRecordAdded(Thing_ULS_ControllerContainer container, ULS_LoweredRecord record)
    {
        if (mapRemoved)
        {
            return;
        }

        EnsureIndex();
        if (!Index(record))
        {
            return;
        }

        ValidateCoverage(record);
        map.GetComponent<ULS_LoweredTickMapComponent>()?.RegisterThing(record.thing);
        (IntVec3 anchor, CellRect footprint) = indexed[record];
        NotifyContentChanged(anchor, footprint);
    }

    internal bool AdoptLanded(Thing_ULS_ControllerContainer container)
    {
        container.DropUnheldRecords();
        if (container.IsEmpty)
        {
            container.Destroy();
            return true;
        }

        if (!Add(container))
        {
            return false;
        }

        IReadOnlyList<ULS_LoweredRecord> records = container.Records;
        for (int i = 0; i < records.Count; i++)
        {
            OnRecordAdded(container, records[i]);
        }

        return true;
    }

    internal void Unindex(ULS_LoweredRecord record, out IntVec3 anchor, out CellRect footprint)
    {
        anchor = IntVec3.Invalid;
        footprint = CellRect.Empty;
        if (mapRemoved)
        {
            return;
        }

        EnsureIndex();
        if (!indexed.TryGetValue(record, out (IntVec3 anchor, CellRect footprint) entry))
        {
            return;
        }

        anchor = entry.anchor;
        footprint = entry.footprint;
        if (record.thing != null && record.thing.Position != anchor)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_ControllerContainer_PlacementDrift", record.thing.LabelCap, record.thing.Position,
                anchor);
        }

        if (footprint.Area > 1)
        {
            map.GetComponent<ULS_ControllerGroupMapComponent>()?.BumpLinkedRange();
        }

        indexed.Remove(record);
        ContentRevision++;
        damaged.Remove(record);
        repairPending.Remove(record);
        RemoveFrom(TableFor(record), record, footprint);
    }

    internal void NotifyContentChanged(IntVec3 anchor, CellRect footprint)
    {
        if (mapRemoved || !anchor.IsValid)
        {
            return;
        }

        if (contentBatchOpen)
        {
            pendingAnchors.Add(anchor);
            foreach (IntVec3 cell in footprint)
            {
                pendingCoverage.Add(cell);
            }

            return;
        }

        RefreshAnchor(anchor);
        ULS_RenderDirty dirty = map.GetComponent<ULS_ControllerGroupMapComponent>()?.Dirty;
        foreach (IntVec3 cell in footprint)
        {
            dirty?.Coverage(cell);
        }

        ULS_ControllerContainers.RefreshCoverage(map, footprint);
    }

    private void RefreshAnchor(IntVec3 anchor)
    {
        map.GetComponent<ULS_ControllerGroupMapComponent>()?.LoweredSettlement.MarkAt(anchor);
        if (ULS_Utility.TryGetControllerAt(map, anchor, out Building_LiftController controller))
        {
            controller.DirtyLoweredGhost();
        }
        else
        {
            SectionLayer_ULS_LoweredGhosts.DirtyAt(map, anchor);
        }
    }

    internal ContentBatchScope BeginContentBatch()
    {
        if (contentBatchOpen)
        {
            return default;
        }

        contentBatchOpen = true;
        return new ContentBatchScope(this);
    }

    private void EndContentBatch()
    {
        contentBatchOpen = false;
        if (!mapRemoved)
        {
            foreach (IntVec3 anchor in pendingAnchors)
            {
                RefreshAnchor(anchor);
            }

            ULS_RenderDirty dirty = map.GetComponent<ULS_ControllerGroupMapComponent>()?.Dirty;
            foreach (IntVec3 cell in pendingCoverage)
            {
                dirty?.Coverage(cell);
                if (cell.InBounds(map) && ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
                {
                    controller.NotifyPassageCoverageChanged();
                }
            }
        }

        pendingAnchors.Clear();
        pendingCoverage.Clear();
    }

    internal readonly struct ContentBatchScope : IDisposable
    {
        private readonly ULS_ControllerContainerMapComponent owner;

        internal ContentBatchScope(ULS_ControllerContainerMapComponent owner)
        {
            this.owner = owner;
        }

        public void Dispose()
        {
            if (owner is { contentBatchOpen: true })
            {
                owner.EndContentBatch();
            }
        }
    }

    internal List<ULS_LoweredRecord> CoveringAt(IntVec3 cell)
    {
        EnsureIndex();
        return coveringIndex.TryGetValue(cell, out List<ULS_LoweredRecord> list) ? list : null;
    }

    internal List<ULS_LoweredRecord> StowedAt(IntVec3 cell)
    {
        EnsureIndex();
        return stowedIndex.TryGetValue(cell, out List<ULS_LoweredRecord> list) ? list : null;
    }

    internal void SetStowedTray(ULS_LoweredRecord record, int tray)
    {
        if (record.stowedTray == tray)
        {
            return;
        }

        if (!mapRemoved)
        {
            EnsureIndex();
        }

        int previous = record.stowedTray;
        record.stowedTray = tray;
        ContentRevision++;
        if (mapRemoved || !indexed.TryGetValue(record, out (IntVec3 anchor, CellRect footprint) entry))
        {
            return;
        }

        bool wasStowed = previous >= 0;
        bool isStowed = tray >= 0;
        if (wasStowed == isStowed)
        {
            return;
        }

        RemoveFrom(wasStowed ? stowedIndex : coveringIndex, record, entry.footprint);
        AddTo(isStowed ? stowedIndex : coveringIndex, record, entry.footprint);
        NotifyContentChanged(entry.anchor, entry.footprint);
    }

    internal bool CoveredByMultiCell(IntVec3 cell, ULS_TrayScope scope) =>
        AnyMultiCell(CoveringAt(cell)) || (scope == ULS_TrayScope.All && AnyMultiCell(StowedAt(cell)));

    private bool AnyMultiCell(List<ULS_LoweredRecord> list)
    {
        if (list == null)
        {
            return false;
        }

        foreach (ULS_LoweredRecord record in list)
        {
            if (indexed.TryGetValue(record, out (IntVec3 anchor, CellRect footprint) entry) && entry.footprint.Area > 1)
            {
                return true;
            }
        }

        return false;
    }

    internal bool TryGetPlacement(ULS_LoweredRecord record, out IntVec3 anchor, out CellRect footprint)
    {
        EnsureIndex();
        if (indexed.TryGetValue(record, out (IntVec3 anchor, CellRect footprint) entry))
        {
            anchor = entry.anchor;
            footprint = entry.footprint;
            return true;
        }

        anchor = IntVec3.Invalid;
        footprint = CellRect.Empty;
        return false;
    }

    internal void EnsureIndex()
    {
        if (!indexDirty || mapRemoved)
        {
            return;
        }

        indexDirty = false;
        coveringIndex.Clear();
        stowedIndex.Clear();
        indexed.Clear();
        damaged.Clear();
        repairPending.Clear();
        List<Thing_ULS_ControllerContainer> all = containers.InnerListForReading;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Position.IsValid)
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_ControllerContainer_ContainerPositioned", all[i], all[i].Position);
            }

            IReadOnlyList<ULS_LoweredRecord> records = all[i].Records;
            for (int j = 0; j < records.Count; j++)
            {
                Index(records[j]);
            }
        }

        map.GetComponent<ULS_ControllerGroupMapComponent>()?.BumpLinkedRange();
    }

    private bool Index(ULS_LoweredRecord record)
    {
        if (indexed.ContainsKey(record))
        {
            return true;
        }

        IntVec3 anchor = ULS_LoweredPlacement.Anchor(record);
        if (!anchor.IsValid)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_ControllerContainer_PlacementInvalid", record.thing?.LabelCap,
                record.ParentHolder);
            return false;
        }

        CellRect footprint = ULS_LoweredPlacement.Footprint(record);
        if (footprint.Area > 1)
        {
            map.GetComponent<ULS_ControllerGroupMapComponent>()?.BumpLinkedRange();
        }

        indexed[record] = (anchor, footprint);
        ContentRevision++;
        AddTo(TableFor(record), record, footprint);
        if (record.thing is Building building)
        {
            building.Rotation = ULS_LoweredPlacement.Rotation(record);
            record.needsRepair = false;
            repairPending.Add(record);
        }

        return true;
    }

    private Dictionary<IntVec3, List<ULS_LoweredRecord>> TableFor(ULS_LoweredRecord record) =>
        record.stowedTray < 0 ? coveringIndex : stowedIndex;

    private static void AddTo(Dictionary<IntVec3, List<ULS_LoweredRecord>> table, ULS_LoweredRecord record, CellRect footprint)
    {
        foreach (IntVec3 cell in footprint)
        {
            if (!table.TryGetValue(cell, out List<ULS_LoweredRecord> list))
            {
                list = new List<ULS_LoweredRecord>();
                table[cell] = list;
            }

            list.Add(record);
        }
    }

    private static void RemoveFrom(Dictionary<IntVec3, List<ULS_LoweredRecord>> table, ULS_LoweredRecord record, CellRect footprint)
    {
        foreach (IntVec3 cell in footprint)
        {
            if (table.TryGetValue(cell, out List<ULS_LoweredRecord> list))
            {
                list.Remove(record);
                if (list.Count == 0)
                {
                    table.Remove(cell);
                }
            }
        }
    }

    private void ValidateCoverage(ULS_LoweredRecord record)
    {
        if (LegacyCoverageDeferred || !indexed.TryGetValue(record, out (IntVec3 anchor, CellRect footprint) entry))
        {
            return;
        }

        int groupId = -1;
        foreach (IntVec3 cell in entry.footprint)
        {
            if (!cell.InBounds(map) || !ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_ControllerContainer_FootprintWithoutController",
                    map, record.thing?.LabelCap, cell);
                return;
            }

            if (groupId == -1)
            {
                groupId = controller.ControllerGroupId;
            }
            else if (controller.ControllerGroupId != groupId)
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_ControllerContainer_FootprintCrossGroup",
                    map, record.thing?.LabelCap, cell);
                return;
            }
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Deep.Look(ref containers, "containers", this);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            containers ??= new ThingOwner<Thing_ULS_ControllerContainer>(this);
            indexDirty = true;
        }
    }

    public override void MapRemoved()
    {
        base.MapRemoved();
        mapRemoved = true;
        coveringIndex.Clear();
        stowedIndex.Clear();
        indexed.Clear();
        damaged.Clear();
        repairPending.Clear();
        List<Thing_ULS_ControllerContainer> snapshot = new List<Thing_ULS_ControllerContainer>(containers.InnerListForReading);
        for (int i = 0; i < snapshot.Count; i++)
        {
            snapshot[i].ClearOnMapRemoved();
        }

        containers.Clear();
    }

    public override void FinalizeInit()
    {
        base.FinalizeInit();
        List<Thing_ULS_ControllerContainer> snapshot = new List<Thing_ULS_ControllerContainer>(containers.InnerListForReading);
        for (int i = 0; i < snapshot.Count; i++)
        {
            snapshot[i].DropUnheldRecords();
            if (snapshot[i].IsEmpty)
            {
                ULS_LogText.Report("ULS_Log_Error_Save_ControllerContainer_EmptyRemoved", map, snapshot[i]);
                snapshot[i].Destroy();
            }
        }

        indexDirty = true;
        EnsureIndex();
        foreach (ULS_LoweredRecord record in indexed.Keys)
        {
            ValidateCoverage(record);
        }
    }
}
