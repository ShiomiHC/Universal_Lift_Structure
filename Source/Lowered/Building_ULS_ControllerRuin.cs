using System.Text;

namespace Universal_Lift_Structure;

internal enum ULS_RuinClearBlock
{
    None = 0,

    Blocked = 1,

    Unsupported = 2
}

public class Building_ULS_ControllerRuin : Building, IThingHolder, IThingHolderTickable, ISearchableContents,
    IULS_LoweredRecordHost, IULS_ListedContentsHost, IThingHolderEvents<Thing>
{
    private ThingOwner<Thing> innerContainer;

    internal List<ULS_LoweredRecord> records = new();

    private bool internalDestroy;

    private bool forceClearConfirmed;

    public Building_ULS_ControllerRuin()
    {
        innerContainer = new ThingOwner<Thing>(this, oneStackOnly: false);
    }

    internal bool IsMultiCell => def.size != IntVec2.One;

    internal const float LooseClearWork = 50f;

    internal float ClearWork
    {
        get
        {
            float work = 0f;
            for (int i = 0; i < innerContainer.Count; i++)
            {
                Thing thing = innerContainer[i];
                work += thing is Building ? thing.def.building.uninstallWork : LooseClearWork;
            }

            return work;
        }
    }

    public ThingOwner GetDirectlyHeldThings()
    {
        return innerContainer;
    }

    public void GetChildHolders(List<IThingHolder> outChildren)
    {
        ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, innerContainer);
    }

    public ThingOwner SearchableContents => innerContainer;

    void IULS_ListedContentsHost.CollectListedContents(List<Thing> outThings)
    {
        ULS_ListedContents.AppendEdificeFirst(records, outThings);
    }

    public bool ShouldTickContents => false;

    IntVec3 IULS_LoweredRecordHost.AnchorOf(ULS_LoweredRecord loweredRecord) => ULS_LoweredPlacement.Anchor(loweredRecord);

    Rot4 IULS_LoweredRecordHost.RotationOf(ULS_LoweredRecord loweredRecord) => ULS_LoweredPlacement.Rotation(loweredRecord);

    CellRect IULS_LoweredRecordHost.FootprintOf(ULS_LoweredRecord loweredRecord) => ULS_LoweredPlacement.Footprint(loweredRecord);

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        if (!respawningAfterLoad)
        {
            List<Thing> plans = new List<Thing>();
            foreach (IntVec3 cell in this.OccupiedRect())
            {
                List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is Blueprint or Frame && !plans.Contains(things[i]))
                    {
                        plans.Add(things[i]);
                    }
                }
            }

            for (int i = 0; i < plans.Count; i++)
            {
                if (!plans[i].Destroyed)
                {
                    plans[i].Destroy(DestroyMode.Cancel);
                }
            }
        }

        ULS_RuinPrint.DirtyAround(map, this.OccupiedRect());
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        Map map = Map;
        CellRect rect = this.OccupiedRect();
        base.DeSpawn(mode);
        ULS_RuinPrint.DirtyAround(map, rect);
    }

    public override void Print(SectionLayer layer)
    {
        float altitude = def.altitudeLayer.AltitudeFor();
        foreach (IntVec3 cell in this.OccupiedRect())
        {
            if (ULS_RuinPrint.OwnerAt(Map, cell) == this && !ULS_LiftPresenter.RuinCellTaken(Map, cell))
            {
                ULS_RuinPrint.PrintCell(layer, Map, cell, altitude);
            }
        }
    }

    public override void PostSwapMap()
    {
        base.PostSwapMap();
        int deltaInt = ULS_LoweredRecordShip.LandingDelta();
        for (int i = 0; i < records.Count; i++)
        {
            ULS_LoweredRecord record = records[i];
            if (record.thing == null)
            {
                continue;
            }

            record.thing.Position = Position;
            if (IsMultiCell)
            {
                record.rotation = Rotation;
                ULS_LoweredRecordShip.RotateDrawPose(record, deltaInt);
            }
            else
            {
                ULS_LoweredRecordShip.RotateRecord(record, deltaInt);
            }
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Deep.Look(ref innerContainer, "innerContainer", this);
        Scribe_Collections.Look(ref records, "records", LookMode.Deep, this);
        Scribe_Values.Look(ref forceClearConfirmed, "forceClearConfirmed");
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            innerContainer ??= new ThingOwner<Thing>(this, oneStackOnly: false);
            records ??= new List<ULS_LoweredRecord>();
            records.RemoveAll(record => record == null);
        }
    }

    internal void SetForceClearConfirmed(bool value)
    {
        forceClearConfirmed = value;
    }

    internal bool Accept(Thing thing, ULS_LoweredRecord newRecord)
    {
        if (IsMultiCell && (innerContainer.Count > 0 || records.Count > 0))
        {
            ULS_LogText.Report("ULS_Log_Error_Loss_ControllerRuin_MultiCellNotEmpty", this, thing.LabelCap);
            return false;
        }

        if (thing.Position != Position)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_ControllerRuin_PlacementMismatch", thing.LabelCap, thing.Position, Position);
            return false;
        }

        if (!innerContainer.TryAdd(thing, canMergeWithExistingStacks: false))
        {
            ULS_LogText.Report("ULS_Log_Error_Loss_ControllerRuin_ContainerRejected", this, thing.LabelCap);
            return false;
        }

        newRecord.SetHolder(this);
        records.Add(newRecord);
        return true;
    }

    public void Notify_ItemRemoved(Thing item)
    {
        records.RemoveAll(record => ReferenceEquals(record.thing, item));
    }

    public void Notify_ItemAdded(Thing item)
    {
    }

    private void DisposeAll(Map map, ULS_HostLeaveMode leaveMode)
    {
        using var attachmentBatch = new ULS_StructureTransit.AttachmentBatch();
        bool clearCompleted = leaveMode == ULS_HostLeaveMode.Deconstruct;
        ULS_LoweredDisposition disposition = clearCompleted
            ? ULS_LoweredDisposition.RaiseOutAtRecord
            : ULS_LoweredDisposition.RefundInPlace;
        List<ULS_LoweredRecord> snapshot = new List<ULS_LoweredRecord>(records);
        records.Clear();
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < snapshot.Count; i++)
            {
                ULS_LoweredRecord record = snapshot[i];
                Thing thing = record.thing;
                if (thing == null || thing.Destroyed || thing.holdingOwner != innerContainer ||
                    ULS_TransitHost.Dependent(thing) != (pass == 1))
                {
                    continue;
                }

                innerContainer.Remove(thing);
                IULS_LoweredRecordHost host = this;
                IntVec3 anchor = host.AnchorOf(record);
                Rot4 rotation = host.RotationOf(record);
                if (clearCompleted && RecordBlock(record, out _) != ULS_RuinClearBlock.None)
                {
                    ULS_LoweredDisposal.DestroyUnspawnedRefunded(thing, map, anchor, rotation);
                    continue;
                }

                if (!ULS_LoweredDisposal.DisposeThing(thing, record, map, anchor, rotation, disposition,
                        ignoreLooseItems: true))
                {
                    ULS_LogText.Report("ULS_Log_Error_Loss_ControllerRuin_NoSpace", this, thing.LabelCap);
                }
            }
        }
    }

    public override AcceptanceReport DeconstructibleBy(Faction faction)
    {
        AcceptanceReport baseReport = base.DeconstructibleBy(faction);
        if (!baseReport.Accepted || !Spawned)
        {
            return baseReport;
        }

        if (!forceClearConfirmed && Map.designationManager.DesignationOn(this, DesignationDefOf.Deconstruct) != null &&
            IsClearBlocked(out TaggedString reason))
        {
            return reason;
        }

        return baseReport;
    }

    public override void TickRare()
    {
        base.TickRare();
        if (!Spawned || forceClearConfirmed)
        {
            return;
        }

        Designation designation = Map.designationManager.DesignationOn(this, DesignationDefOf.Deconstruct);
        if (designation == null || !IsClearBlocked(out TaggedString reason))
        {
            return;
        }

        Map.designationManager.RemoveDesignation(designation);
        Messages.Message("ULS_Message_Ruin_ClearCancelled".Translate(reason), this, MessageTypeDefOf.RejectInput,
            historical: false);
    }

    internal bool IsClearBlocked(out TaggedString reason)
    {
        for (int i = 0; i < records.Count; i++)
        {
            if (RecordBlock(records[i], out reason) != ULS_RuinClearBlock.None)
            {
                return true;
            }
        }

        reason = default;
        return false;
    }

    private ULS_RuinClearBlock RecordBlock(ULS_LoweredRecord record, out TaggedString reason)
    {
        reason = default;
        Thing thing = record.thing;
        if (thing == null || thing.Destroyed || !ULS_LoweredContents.IsStructure(thing))
        {
            return ULS_RuinClearBlock.None;
        }

        IULS_LoweredRecordHost host = this;
        IntVec3 anchor = host.AnchorOf(record);
        Rot4 rotation = host.RotationOf(record);
        CellRect footprint = ULS_LoweredPlacement.FootprintAt(thing, anchor, rotation);
        Thing blocker = ULS_LandingConflict.FirstBlockerIn(Map, footprint, thing.def, false,
            ignoreItems: true);
        if (blocker != null)
        {
            reason = "ULS_Message_Ruin_Blocked".Translate(thing.LabelNoParenthesis, blocker.LabelNoParenthesis);
            return ULS_RuinClearBlock.Blocked;
        }

        if (!GenConstruct.CanBuildOnTerrain(thing.def, anchor, Map, rotation, null, thing.Stuff))
        {
            reason = "ULS_Message_Ruin_Unsupported".Translate(thing.LabelNoParenthesis);
            return ULS_RuinClearBlock.Unsupported;
        }

        return ULS_RuinClearBlock.None;
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        if (Destroyed)
        {
            return;
        }

        if (internalDestroy || (innerContainer.Count == 0 && records.Count == 0))
        {
            base.Destroy(mode);
            return;
        }

        Map map = Map;
        if (map == null)
        {
            ULS_LogText.Report("ULS_Log_Error_Loss_ControllerRuin_DestroyedOffMap", this);
            base.Destroy(mode);
            return;
        }

        DisposeAll(map, ULS_LinkedRange.LeaveModeOf(mode));
        internalDestroy = true;
        base.Destroy(mode);
    }

    public override string GetInspectString()
    {
        StringBuilder sb = new StringBuilder();
        string baseText = base.GetInspectString();
        if (!baseText.NullOrEmpty())
        {
            sb.Append(baseText);
        }

        if (ULS_ListedContents.InspectSummary(this) is { } buried)
        {
            if (sb.Length > 0)
            {
                sb.AppendLine();
            }

            sb.Append("ULS_Inspect_Ruin_Contents".Translate(buried));
        }

        return sb.ToString();
    }
}
