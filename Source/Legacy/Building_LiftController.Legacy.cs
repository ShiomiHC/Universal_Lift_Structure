namespace Universal_Lift_Structure;

internal enum ULS_LegacyLiftProcessState
{
    None,
    Raising,
    Lowering
}

public partial class Building_LiftController
{
    private const int UnlimitedStacks = 999999;

    private static readonly AccessTools.FieldRef<ThingOwner, int> ContainerMaxStacksField =
        AccessTools.FieldRefAccess<ThingOwner, int>("maxStacks");

    private Rot4 loadedLoweredRotation = Rot4.North;
    private IntVec3 loadedLoweredCell = IntVec3.Invalid;
    private float loadedLoweredMarketValue;

    private List<IntVec3> legacyLinkMaskCells;

    private ULS_LegacyLiftProcessState liftProcessState;
    private int liftTicksRemaining;
    private int liftTicksTotal;
    private bool liftFinalizeOnComplete;

    private ULS_LiftActionRequest wantedLiftAction = ULS_LiftActionRequest.None;

    private ThingOwner<Thing> legacyContainer;
    private List<ULS_LoweredRecord> legacyRecords;
    private ULS_LegacyControllerHolder legacyHolder;

    internal bool HasLegacyLowered => legacyContainer is { Count: > 0 };

    internal ThingOwner<Thing> LegacyContainer => legacyContainer;

    private ULS_LegacyControllerHolder LegacyHolder => legacyHolder ??= new ULS_LegacyControllerHolder(this);

    internal ULS_LoweredRecord LegacyMultiCellRecord
    {
        get
        {
            if (!HasLegacyLowered || legacyRecords == null)
            {
                return null;
            }

            for (int i = 0; i < legacyRecords.Count; i++)
            {
                if (legacyRecords[i].thing is Building building && building.def.IsEdifice() &&
                    ULS_LoweredContents.IsMultiCell(building.def))
                {
                    return legacyRecords[i];
                }
            }

            return null;
        }
    }

    private void ExposeLegacyContents()
    {
        if (Scribe.mode == LoadSaveMode.Saving && !HasLegacyLowered)
        {
            return;
        }

        Scribe_Deep.Look(ref legacyContainer, "innerContainer", LegacyHolder);
        Scribe_Collections.Look(ref legacyRecords, "loweredRecords", LookMode.Deep, LegacyHolder);
    }

    private void LoadLegacyKeys()
    {
        Scribe_Values.Look(ref wantedLiftAction, "wantedLiftAction");
        Scribe_Values.Look(ref loadedLoweredRotation, "storedRotation", Rot4.North);
        Scribe_Values.Look(ref loadedLoweredCell, "storedCell", IntVec3.Invalid);
        Scribe_Values.Look(ref loadedLoweredMarketValue, "storedThingMarketValueIgnoreHp");
        Scribe_Collections.Look(ref legacyLinkMaskCells, "storedLinkMaskCells", LookMode.Value);

        Scribe_Values.Look(ref liftProcessState, "liftProcessState");
        Scribe_Values.Look(ref liftTicksRemaining, "liftTicksRemaining");
        Scribe_Values.Look(ref liftTicksTotal, "liftTicksTotal");
        Scribe_Values.Look(ref liftFinalizeOnComplete, "liftFinalizeOnComplete", defaultValue: false);

        bool pending = false;
        bool isRaise = false;
        Scribe_Values.Look(ref pending, "liftActionPending", false);
        Scribe_Values.Look(ref isRaise, "liftActionIsRaise", false);
        if (wantedLiftAction == ULS_LiftActionRequest.None && pending)
        {
            wantedLiftAction = isRaise ? ULS_LiftActionRequest.Raise : ULS_LiftActionRequest.Lower;
        }
    }

    private void MigrateLegacyAfterLoad()
    {
        if (legacyContainer != null)
        {
            ContainerMaxStacksField(legacyContainer) = UnlimitedStacks;
        }

        if (MigrateUnrecordedLowered())
        {
            SetRestPosition(ULS_RestPosition.Lowered);
        }

        if (loweredLinkMaskOffsets == null && legacyLinkMaskCells != null)
        {
            loweredLinkMaskOffsets = new List<IntVec3>(legacyLinkMaskCells.Count);
            foreach (IntVec3 cell in legacyLinkMaskCells)
            {
                loweredLinkMaskOffsets.Add(cell - Position);
            }
        }

        legacyLinkMaskCells = null;
        if (!HasLegacyLowered)
        {
            legacyContainer = null;
            legacyHolder = null;
        }
    }

    private bool MigrateUnrecordedLowered()
    {
        if (!HasLegacyLowered)
        {
            legacyRecords = null;
            return false;
        }

        legacyRecords?.RemoveAll(record => record?.thing == null || !legacyContainer.Contains(record.thing));
        if (legacyRecords is { Count: > 0 })
        {
            return false;
        }

        legacyRecords = new List<ULS_LoweredRecord>();
        Thing legacy = legacyContainer[0];
        if (loadedLoweredCell.IsValid && loadedLoweredCell != Position)
        {
            ULS_LogText.Report("ULS_Log_Info_Gameplay_LiftController_LegacyAnchorOutside", this, loadedLoweredCell, Position);
        }

        float marketValue = loadedLoweredMarketValue > 0f || legacy.Faction != Faction.OfPlayer
            ? loadedLoweredMarketValue
            : legacy.GetStatValue(StatDefOf.MarketValueIgnoreHp);
        legacyRecords.Add(MigratedRecord(legacy, loadedLoweredRotation, marketValue));

        for (int i = 1; i < legacyContainer.Count; i++)
        {
            Thing extra = legacyContainer[i];
            legacyRecords.Add(MigratedRecord(extra, extra.Rotation, 0f));
        }

        if (legacyContainer.Count > 1)
        {
            ULS_LogText.Report("ULS_Log_Warning_Gameplay_LiftController_LegacyMultiLowered", this, legacyContainer.Count);
        }

        return true;
    }

    private ULS_LoweredRecord MigratedRecord(Thing thing, Rot4 rotation, float marketValue)
    {
        return new ULS_LoweredRecord(LegacyHolder)
        {
            thing = thing,
            rotation = rotation,
            marketValueIgnoreHp = marketValue,
            loweredAtTick = thing.despawnedTick > 0 ? thing.despawnedTick : Find.TickManager.TicksGame,
        };
    }


    internal ULS_LegacyLiftProcessState LegacyMirrorState => liftProcessState;

    internal int LegacyMirrorTotal => liftTicksTotal;

    internal int LegacyMirrorRemaining => liftTicksRemaining;

    internal void WipeLegacyLiftMirrors()
    {
        liftProcessState = ULS_LegacyLiftProcessState.None;
        liftTicksRemaining = 0;
        liftTicksTotal = 0;
        liftFinalizeOnComplete = false;
    }

    internal ULS_LiftActionRequest LegacyWantedLiftAction => wantedLiftAction;

    internal void ClearLegacyLiftIntentFields()
    {
        wantedLiftAction = ULS_LiftActionRequest.None;
    }

    internal void DisposeLegacyOffMap()
    {
        if (legacyContainer is not { Count: > 0 })
        {
            return;
        }

        for (int i = 0; i < legacyContainer.Count; i++)
        {
            ULS_LogText.Report("ULS_Log_Error_Loss_LiftController_DisposeOffMapThing", this, legacyContainer[i].LabelCap);
        }

        legacyContainer.ClearAndDestroyContents();
        legacyRecords = null;
    }

    internal void ConvertLegacyContents(Map map, Thing_ULS_ControllerContainer target, List<ULS_LoweredRecord> outMultiCell)
    {
        if (!HasLegacyLowered)
        {
            legacyRecords = null;
            return;
        }

        using var _ = new PooledList<ULS_LoweredRecord>(out var records);
        CollectLegacyRecords(records);
        ULS_ControllerContainerMapComponent containers = ULS_ControllerContainerMapComponent.For(map);
        for (int i = 0; i < records.Count; i++)
        {
            ULS_LoweredRecord record = records[i];
            Thing thing = record.thing;
            if (thing == null || !legacyContainer.Contains(thing))
            {
                continue;
            }

            thing.Position = Position;
            bool accepted;
            containers.LegacyCoverageDeferred = true;
            try
            {
                accepted = target.AcceptFrom(legacyContainer, record, map);
            }
            finally
            {
                containers.LegacyCoverageDeferred = false;
            }

            if (accepted)
            {
                if (ULS_LoweredContents.IsMultiCell(thing.def))
                {
                    outMultiCell.Add(record);
                }

                continue;
            }

            ULS_LogText.Report("ULS_Log_Error_Gameplay_GroupMap_LegacyTransferFailed", thing.LabelCap, this, map);
            legacyContainer.Remove(thing);
            if (!ULS_LoweredDisposal.DisposeThing(thing, record, map, Position, record.rotation, ULS_LoweredDisposition.RefundInPlace))
            {
                ULS_LogText.Report("ULS_Log_Error_Loss_LiftController_DisposedThingNoSpace", Position, thing.LabelCap, this, map);
            }
        }

        legacyRecords = null;
        DirtyLoweredGhost();
        InvalidateGizmoCache();
    }

    private void CollectLegacyRecords(List<ULS_LoweredRecord> records)
    {
        if (legacyRecords != null)
        {
            records.AddRange(legacyRecords);
        }

        for (int i = 0; i < legacyContainer.Count; i++)
        {
            Thing held = legacyContainer[i];
            if (!records.Any(record => record.thing == held))
            {
                records.Add(MigratedRecord(held, held.Rotation, 0f));
            }
        }
    }

    internal void DropLegacyContents(Map map, IntVec3 cell)
    {
        if (!HasLegacyLowered)
        {
            return;
        }

        using var _ = new PooledList<ULS_LoweredRecord>(out var records);
        CollectLegacyRecords(records);
        for (int i = 0; i < records.Count; i++)
        {
            ULS_LoweredRecord record = records[i];
            Thing thing = record.thing;
            if (thing == null || !legacyContainer.Contains(thing))
            {
                continue;
            }

            legacyContainer.Remove(thing);
            ULS_LogText.Report("ULS_Log_Warning_Save_LiftController_LegacyDroppedFromMinified", map, this, thing.LabelCap, cell);
            if (ULS_LoweredContents.IsStructure(thing) && thing.def.Minifiable)
            {
                thing.Rotation = record.rotation;
                ULS_StructureTransit.RaiseOutMinified(thing, record, cell, map);
                continue;
            }

            if (!ULS_LoweredDisposal.DisposeThing(thing, record, map, cell, record.rotation, ULS_LoweredDisposition.RefundInPlace))
            {
                ULS_LogText.Report("ULS_Log_Error_Loss_LiftController_DisposedThingNoSpace", cell, thing.LabelCap, this, map);
            }
        }

        legacyRecords = null;
        legacyContainer = null;
        legacyHolder = null;
        restPosition = ULS_RestPosition.Raised;
        restPlatformDepth = -1f;
        loweredLinkMaskOffsets?.Clear();
        loweredLinkMaskValues?.Clear();
    }

    internal void ConvertLegacyHere(Map map)
    {
        using var _ = new PooledList<ULS_LoweredRecord>(out var multiCell);
        ConvertLegacyContents(map, Thing_ULS_ControllerContainer.Create(), multiCell);
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        for (int i = 0; i < multiCell.Count; i++)
        {
            groupComp?.RequestLegacyFootprintCheck(multiCell[i]);
        }
    }

    internal void ConvertLegacyAfterShip(int deltaRotInt)
    {
        if (legacyRecords != null)
        {
            for (int i = 0; i < legacyRecords.Count; i++)
            {
                ULS_LoweredRecordShip.RotateRecord(legacyRecords[i], deltaRotInt);
            }
        }

        ConvertLegacyHere(Map);
    }

    internal bool AdoptLegacyLoweredForGuard(Thing thing, Rot4? rotation = null)
    {
        legacyContainer ??= new ThingOwner<Thing>(LegacyHolder);
        if (thing == null || !legacyContainer.TryAdd(thing, canMergeWithExistingStacks: false))
        {
            return false;
        }

        if (rotation is { } rot)
        {
            (legacyRecords ??= new List<ULS_LoweredRecord>()).Add(MigratedRecord(thing, rot, 0f));
        }

        return true;
    }
}
