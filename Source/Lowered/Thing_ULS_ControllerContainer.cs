namespace Universal_Lift_Structure;

public class Thing_ULS_ControllerContainer : ThingWithComps, IThingHolder, IThingHolderTickable,
    IULS_LoweredRecordHost, IThingHolderEvents<Thing>
{
    private ThingOwner<Thing> innerContainer;

    private List<ULS_LoweredRecord> records = new();

    private Thing releasing;

    private int holdOpen;

    private bool internalDestroy;

    private readonly List<Pawn> dying = new();

    private readonly Dictionary<Pawn, ULS_LoweredRecord> awaitingCorpse = new();

    public Thing_ULS_ControllerContainer()
    {
        innerContainer = new ThingOwner<Thing>(this, oneStackOnly: false);
    }

    internal static Thing_ULS_ControllerContainer Create() =>
        (Thing_ULS_ControllerContainer)ThingMaker.MakeThing(ULS_ThingDefOf.ULS_ControllerContainer);

    internal IReadOnlyList<ULS_LoweredRecord> Records => records;

    internal bool IsEmpty => records.Count == 0 && innerContainer.Count == 0;

    internal ULS_ControllerContainerMapComponent Component => holdingOwner?.Owner as ULS_ControllerContainerMapComponent;

    internal bool Holds(ULS_LoweredRecord record) => records.Contains(record);

    internal ULS_LoweredRecord RecordOf(Thing thing)
    {
        for (int i = 0; i < records.Count; i++)
        {
            if (records[i].thing == thing)
            {
                return records[i];
            }
        }

        return null;
    }

    internal ULS_LoweredRecord AwaitingCorpseRecordOf(Pawn pawn) =>
        awaitingCorpse.TryGetValue(pawn, out ULS_LoweredRecord record) ? record : null;

    IntVec3 IULS_LoweredRecordHost.AnchorOf(ULS_LoweredRecord record) => ULS_LoweredPlacement.Anchor(record);

    Rot4 IULS_LoweredRecordHost.RotationOf(ULS_LoweredRecord record) => ULS_LoweredPlacement.Rotation(record);

    CellRect IULS_LoweredRecordHost.FootprintOf(ULS_LoweredRecord record) => ULS_LoweredPlacement.Footprint(record);

    public ThingOwner GetDirectlyHeldThings() => innerContainer;

    public void GetChildHolders(List<IThingHolder> outChildren)
    {
        ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, innerContainer);
    }

    public bool ShouldTickContents => false;

    internal bool Accept(Thing thing, ULS_LoweredRecord record, Map map, bool reportRejected = true)
    {
        if (!CanAccept(thing) || !JoinComponent(map))
        {
            return false;
        }

        if (!innerContainer.TryAdd(thing, canMergeWithExistingStacks: false))
        {
            if (reportRejected)
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_ControllerContainer_AddRejected", this, thing.LabelCap);
            }

            DestroyIfEmpty();
            return false;
        }

        Attach(record);
        return true;
    }

    internal bool AcceptFrom(ThingOwner source, ULS_LoweredRecord record, Map map)
    {
        Thing thing = record.thing;
        if (thing == null || thing.holdingOwner != source || !CanAccept(thing) || !JoinComponent(map))
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_ControllerContainer_TransferRejected", thing?.LabelCap, this);
            DestroyIfEmpty();
            return false;
        }

        source.Remove(thing);
        if (!innerContainer.TryAdd(thing, canMergeWithExistingStacks: false))
        {
            if (!source.TryAdd(thing, canMergeWithExistingStacks: false))
            {
                ULS_LogText.Report("ULS_Log_Error_Loss_LiftController_LowerInRejectedNotBackToOwner", map,
                    thing.LabelCap, source.Owner);
            }

            ULS_LogText.Report("ULS_Log_Error_Gameplay_ControllerContainer_TransferRejected", thing.LabelCap, this);
            DestroyIfEmpty();
            return false;
        }

        Attach(record);
        return true;
    }

    private bool CanAccept(Thing thing)
    {
        if (Position.IsValid)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_ControllerContainer_ContainerPositioned", this, Position);
            return false;
        }

        if (!thing.Position.IsValid)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_ControllerContainer_PlacementInvalid", thing.LabelCap, this);
            return false;
        }

        return true;
    }

    private bool JoinComponent(Map map)
    {
        if (holdingOwner != null)
        {
            return true;
        }

        return ULS_ControllerContainerMapComponent.For(map) is { } component && component.Add(this);
    }

    private void Attach(ULS_LoweredRecord record)
    {
        record.SetHolder(this);
        records.Add(record);
        Component?.OnRecordAdded(this, record);
    }

    internal Thing Release(ULS_LoweredRecord record)
    {
        Thing released = Take(record);
        ULS_PlatformContentDraw.RetireRecordCapture(record);
        return released;
    }

    private Thing Take(ULS_LoweredRecord record)
    {
        using HoldOpenScope _ = HoldOpen();
        int index = records.IndexOf(record);
        if (index < 0)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_ControllerContainer_ReleaseUnknownRecord", this, record.thing?.LabelCap);
            return null;
        }

        ULS_ControllerContainerMapComponent component = Component;
        IntVec3 anchor = IntVec3.Invalid;
        CellRect footprint = CellRect.Empty;
        component?.Unindex(record, out anchor, out footprint);
        records.RemoveAt(index);
        Thing thing = record.thing;
        Thing released = null;
        if (thing != null && innerContainer.InnerListForReading.Contains(thing))
        {
            releasing = thing;
            try
            {
                innerContainer.Remove(thing);
            }
            finally
            {
                releasing = null;
            }

            released = thing;
        }
        else if (thing is { Destroyed: false })
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_ControllerContainer_RecordThingElsewhere", this, thing.LabelCap,
                thing.ParentHolder);
        }

        component?.NotifyContentChanged(anchor, footprint);
        return released;
    }

    public void Notify_ItemRemoved(Thing item)
    {
        ULS_LoweredRecord record = ReferenceEquals(item, releasing) ? null : RecordOf(item);
        if (record != null)
        {
            ULS_ControllerContainerMapComponent component = Component;
            IntVec3 anchor = IntVec3.Invalid;
            CellRect footprint = CellRect.Empty;
            component?.Unindex(record, out anchor, out footprint);
            records.Remove(record);
            ULS_PlatformContentDraw.RetireRecordCapture(record);
            if (item is Pawn pawn && dying.Contains(pawn))
            {
                awaitingCorpse[pawn] = record;
            }

            component?.NotifyContentChanged(anchor, footprint);
        }

        DestroyIfEmpty();
    }

    public void Notify_ItemAdded(Thing item)
    {
        if (item is not Corpse corpse || corpse.InnerPawn is not { } pawn ||
            !awaitingCorpse.Remove(pawn, out ULS_LoweredRecord record))
        {
            return;
        }

        corpse.Position = pawn.Position;
        record.thing = corpse;
        records.Add(record);
        Component?.OnRecordAdded(this, record);
    }

    internal void BeginDeath(Pawn pawn)
    {
        dying.Add(pawn);
        holdOpen++;
    }

    internal void EndDeath(Pawn pawn)
    {
        if (!dying.Remove(pawn))
        {
            return;
        }

        awaitingCorpse.Remove(pawn);
        holdOpen--;
        DestroyIfEmpty();
    }

    internal bool RaiseOutRecord(ULS_LoweredRecord record, Map map, bool originalCellOnly = false)
    {
        IntVec3 anchor = ULS_LoweredPlacement.Anchor(record);
        Rot4 rotation = ULS_LoweredPlacement.Rotation(record);
        using HoldOpenScope _ = HoldOpen();
        Thing thing = Take(record);
        if (thing == null || thing.Destroyed)
        {
            ULS_PlatformContentDraw.RetireRecordCapture(record);
            return true;
        }

        if (ULS_LoweredContents.IsStructure(thing))
        {
            ULS_StructureTransit.RaiseOut(thing, record, anchor, map, rotation, WipeMode.VanishOrMoveAside);
            return true;
        }

        if (ULS_StructureTransit.RaiseOutLoose(thing, record, anchor, map, originalCellOnly))
        {
            return true;
        }

        thing.Position = anchor;
        if (!Accept(thing, record, map))
        {
            ULS_LogText.Report("ULS_Log_Error_Loss_ControllerContainer_RaiseOutAndReaddRejected", anchor, thing.LabelCap,
                ULS_LoweredContents.DescribeOrphanState(thing));
            return false;
        }

        if (!originalCellOnly)
        {
            ULS_LogText.Report("ULS_Log_Warning_Gameplay_ControllerContainer_RaiseOutKeptInContainer", anchor, thing.LabelCap);
        }

        return false;
    }

    internal void DisposeRecord(ULS_LoweredRecord record, Map map, ULS_LoweredDisposition disposition)
    {
        IntVec3 anchor = ULS_LoweredPlacement.Anchor(record);
        Rot4 rotation = ULS_LoweredPlacement.Rotation(record);
        if (record.stowedTray < 0 && record.thing is { } content && ULS_LoweredContents.IsEdificeThing(content) &&
            ULS_Utility.TryGetControllerAt(map, anchor, out Building_LiftController anchorController))
        {
            map.GetComponent<ULS_ControllerGroupMapComponent>()?.LiftDriver.DetachHolderFromRun(anchorController);
        }

        Thing thing = Release(record);
        if (thing == null || thing.Destroyed)
        {
            return;
        }

        if (!ULS_LoweredDisposal.DisposeThing(thing, record, map, anchor, rotation, disposition))
        {
            ULS_LogText.Report("ULS_Log_Error_Loss_ControllerContainer_DisposedNoSpace", anchor, thing.LabelCap);
        }
    }

    internal HoldOpenScope HoldOpen()
    {
        holdOpen++;
        return new HoldOpenScope(this);
    }

    internal readonly struct HoldOpenScope : IDisposable
    {
        private readonly Thing_ULS_ControllerContainer container;

        internal HoldOpenScope(Thing_ULS_ControllerContainer container)
        {
            this.container = container;
        }

        public void Dispose()
        {
            container.holdOpen--;
            container.DestroyIfEmpty();
        }
    }

    private void DestroyIfEmpty()
    {
        if (holdOpen > 0 || !IsEmpty || Destroyed || Component is { IsMapRemoved: true })
        {
            return;
        }

        internalDestroy = true;
        Destroy(DestroyMode.Vanish);
    }

    internal void ClearOnMapRemoved()
    {
        for (int i = 0; i < records.Count; i++)
        {
            ULS_PlatformContentDraw.RetireRecordCapture(records[i]);
        }

        records.Clear();
        innerContainer.Clear();
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        if (Destroyed)
        {
            return;
        }

        if (internalDestroy || IsEmpty)
        {
            base.Destroy(mode);
            return;
        }

        Map map = MapHeld;
        if (map == null || Component is { IsMapRemoved: true })
        {
            if (map == null)
            {
                ULS_LogText.Report("ULS_Log_Error_Loss_ControllerContainer_DestroyedOffMap", this, records.Count);
            }

            holdOpen++;
            ClearOnMapRemoved();
            holdOpen--;
            internalDestroy = true;
            base.Destroy(mode);
            return;
        }

        using (HoldOpen())
        {
            List<ULS_LoweredRecord> snapshot = new List<ULS_LoweredRecord>(records);
            for (int i = 0; i < snapshot.Count; i++)
            {
                DisposeRecord(snapshot[i], map, ULS_LoweredDisposition.RefundInPlace);
            }
        }

        if (!Destroyed)
        {
            internalDestroy = true;
            base.Destroy(mode);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Deep.Look(ref innerContainer, "innerContainer", this);
        Scribe_Collections.Look(ref records, "records", LookMode.Deep, this);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            innerContainer ??= new ThingOwner<Thing>(this, oneStackOnly: false);
            records ??= new List<ULS_LoweredRecord>();
            int dropped = records.RemoveAll(record => record == null || record.thing == null);
            if (dropped > 0)
            {
                ULS_LogText.Report("ULS_Log_Error_Save_ControllerContainer_UnresolvedRecordsDropped", this, dropped);
            }
        }
    }

    internal void DropUnheldRecords()
    {
        List<Thing> held = innerContainer.InnerListForReading;
        int dropped = records.RemoveAll(record => !held.Contains(record.thing));
        if (dropped > 0)
        {
            ULS_LogText.Report("ULS_Log_Error_Save_ControllerContainer_UnresolvedRecordsDropped", this, dropped);
        }
    }
}
