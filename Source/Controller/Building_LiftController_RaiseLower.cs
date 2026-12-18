using RimWorld.Planet;
using Verse.AI.Group;

namespace Universal_Lift_Structure;

public partial class Building_LiftController
{

    public bool CommandRaiseGroup(bool showMessage)
    {
        return IssueGroupCommand(ULS_LiftActionRequest.Raise, showMessage);
    }

    public bool CommandLowerGroup(bool showMessage)
    {
        return IssueGroupCommand(ULS_LiftActionRequest.Lower, showMessage);
    }

    internal HashSet<IntVec3> CollectLowerTargetFootprint(Map map)
    {
        HashSet<IntVec3> cells = new HashSet<IntVec3>();
        ULS_ControllerGroupMapComponent groupComp = GroupComp;
        if (map == null || groupComp == null || controllerGroupId < 1 ||
            !groupComp.TryGetGroupControllerCells(controllerGroupId, out ULS_ReadOnlyListView<IntVec3> groupCells))
        {
            return cells;
        }

        foreach (IntVec3 cell in groupCells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) ||
                controller.CoveringLoweredEdifice != null)
            {
                continue;
            }

            Building edifice = map.edificeGrid[cell];
            if (edifice == null || !ULS_LoweredContents.WouldCollectDef(edifice.def))
            {
                continue;
            }

            foreach (IntVec3 covered in edifice.OccupiedRect())
            {
                cells.Add(covered);
            }
        }

        return cells;
    }

    private bool IssueGroupCommand(ULS_LiftActionRequest action, bool showMessage)
    {
        Map map = Map;
        ULS_ControllerGroupMapComponent groupComp = map?.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null || controllerGroupId < 1)
        {
            return false;
        }

        groupComp.Intents.SetWantedLiftAction(controllerGroupId, action);
        groupComp.Intents.AuthorizeGroupIntent(controllerGroupId);
        bool accepted = groupComp.Intents.TryExecuteGroupIntent(controllerGroupId, showMessage);

        RefreshGizmoCache();
        return accepted;
    }

    internal void RaiseNoMessage(Map map)
    {
        RaiseOutLowered(map, buildings: true);
        RaiseOutLowered(map, buildings: false);

        if (!InLiftProcess)
        {
            ClearLoweredLinkMaskCache();
        }
    }

    internal static Rot4 StandingRotation(Building edifice, Map map)
    {
        return IsSingleDoor(edifice)
            ? DoorUtility.DoorRotationAt(edifice.Position, map, edifice.def.building.preferConnectingToFences)
            : edifice.Rotation;
    }

    internal static void SyncSingleDoorRotation(Building edifice, Map map)
    {
        if (IsSingleDoor(edifice))
        {
            edifice.Rotation = StandingRotation(edifice, map);
        }
    }

    private static bool IsSingleDoor(Building edifice)
    {
        return edifice is Building_Door && !ULS_LoweredContents.IsMultiCell(edifice.def);
    }

    internal bool LowerInThing(Thing thing, Thing_ULS_ControllerContainer target, IntVec3 sourceCell,
        out ULS_LoweredRecord loweredRecord, List<ULS_LoweredRecord> nestedRecords = null, List<Pawn> pendingCommits = null,
        int stowedTray = -1)
    {
        loweredRecord = null;
        if (thing == null || thing.Destroyed)
        {
            return false;
        }

        using var pooledCommits = new PooledList<Pawn>(out var commits);

        bool structure = ULS_LoweredContents.IsStructure(thing);

        bool unspawnedLoose = !thing.Spawned && !structure &&
                              (!ULS_LoweredContents.IsMultiCell(thing.def) || thing is Pawn && thing.holdingOwner != null);
        if (!thing.Spawned && !unspawnedLoose)
        {
            return false;
        }

        IntVec3 cell = !unspawnedLoose ? thing.Position
            : thing.holdingOwner != null ? thing.PositionHeld
            : sourceCell;
        if (!cell.IsValid)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_LiftController_LowerInSourceInvalid", Map, thing.LabelCap);
            return false;
        }

        Map map = unspawnedLoose ? Map : thing.Map;
        bool edifice = ULS_LoweredContents.IsEdificeThing(thing);

        if (edifice && stowedTray >= 0)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_LiftController_LowerInStowedEdifice", map, this, stowedTray,
                thing.LabelCap);
            return false;
        }

        if (edifice && (HasLoweredEdifice || CoveringLoweredEdifice != null))
        {
            return false;
        }

        if (edifice && !TryGetLoweredLinkMask(thing.Position, out _))
        {
            CacheLoweredLinkMaskForBuilding((Building)thing, map);
        }

        Rot4 originalRotation = thing.Rotation;
        ThingOwner formerOwner = null;
        ULS_LoweredRecord carriedRecord = null;

        ULS_LoweredRecord record = structure
            ? ULS_StructureTransit.Capture(thing, target)
            : ULS_StructureTransit.CaptureLoose(thing, target);
        record.stowedTray = stowedTray;
        if (unspawnedLoose)
        {
            record.rotation = Rot4.South;
            record.drafted = false;
        }
        if (structure)
        {
            record.marketValueIgnoreHp = thing.Faction == Faction.OfPlayer
                ? thing.GetStatValue(StatDefOf.MarketValueIgnoreHp)
                : 0f;
            DespawnBuildingForLowerIn(thing, map);
        }
        else if (!unspawnedLoose)
        {
            if (thing is Pawn { carryTracker: { CarriedThing: { } carried } carryTracker } carrier &&
                !LowerInThing(carried, target, IntVec3.Invalid, out carriedRecord, pendingCommits: commits, stowedTray: stowedTray) && carryTracker.CarriedThing == carried &&
                !carryTracker.TryDropCarriedThing(carrier.Position, ThingPlaceMode.Near, out _))
            {
                ULS_LogText.Report("ULS_Log_Warning_Gameplay_LiftController_CarriedItemKeptInHand", map, carrier.LabelCap,
                    carried.LabelCap);
            }

            thing.DeSpawnOrDeselect();
        }
        else
        {
            formerOwner = thing.holdingOwner;
            formerOwner?.Remove(thing);
            thing.Position = cell;
        }

        bool accepted = target.Accept(thing, record, map, reportRejected: false);
        if (!accepted)
        {
            if (nestedRecords == null)
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_LiftController_LowerInRejected", map,
                    thing.LabelCap, ULS_LogText.Fragment("ULS_Log_Frag_LiftController_ControllerContainer"), Position);
            }
            if (structure)
            {
                ULS_StructureTransit.RaiseOut(thing, record, cell, map, originalRotation, WipeMode.Vanish);
            }
            else if (unspawnedLoose)
            {
                if (formerOwner != null && !formerOwner.TryAdd(thing, canMergeWithExistingStacks: false))
                {
                    ULS_LogText.Report("ULS_Log_Error_Loss_LiftController_LowerInRejectedNotBackToOwner", map,
                        thing.LabelCap, formerOwner.Owner);
                }
            }
            else
            {
                if (!ULS_StructureTransit.RaiseOutLoose(thing, record, cell, map, originalCellOnly: true) &&
                    !ULS_StructureTransit.RaiseOutLoose(thing, record, cell, map))
                {
                    ULS_LogText.Report("ULS_Log_Error_Loss_LiftController_LowerInRejectedNotBackToCell", map, thing.LabelCap, cell);
                }

                if (carriedRecord != null)
                {
                    RaiseOutRecord(carriedRecord, map);
                }
            }

            if (edifice)
            {
                ClearLoweredLinkMaskCache();
            }

            return false;
        }

        loweredRecord = record;
        if (carriedRecord != null)
        {
            nestedRecords?.Add(carriedRecord);
        }

        if (thing is Pawn pawn)
        {
            commits.Add(pawn);
        }

        if (pendingCommits != null)
        {
            pendingCommits.AddRange(commits);
        }
        else
        {
            for (int i = 0; i < commits.Count; i++)
            {
                CommitLoweredPawn(commits[i]);
            }
        }

        DirtyLoweredGhost();
        InvalidateGizmoCache();
        return true;
    }

    internal static void CommitLoweredPawn(Pawn pawn)
    {
        if (pawn.IsFormingCaravan())
        {
            pawn.GetLord().Notify_PawnLost(pawn, PawnLostCondition.ForcedByPlayerAction);
        }
    }

    private void DespawnBuildingForLowerIn(Thing building, Map map)
    {
        List<IntVec3> markedCells = map.roofCollapseBuffer.CellsMarkedToCollapse;
        int markedBefore = markedCells.Count;

        ULS_StructureTransit.SetGravshipTransport(building, true);
        try
        {
            ULS_StructureTransit.LoweringIn = building;
            ULS_StructureTransit.LoweringInHolder = this;
            building.DeSpawn();
        }
        finally
        {
            ULS_StructureTransit.LoweringIn = null;
            ULS_StructureTransit.LoweringInHolder = null;
        }

        ULS_RoofCollapseCause.RecordNewlyMarked(map, markedCells, markedBefore);
    }
}
