using RimWorld.Planet;

namespace Universal_Lift_Structure;

internal static class ULS_ShipContainerTransit
{
    internal static void Board(Map map, Gravship gravship, HashSet<IntVec3> valid)
    {
        if (ULS_ControllerContainerMapComponent.For(map) is not { } component)
        {
            return;
        }

        Dictionary<IntVec3, Building_LiftController> carriers = new Dictionary<IntVec3, Building_LiftController>();
        foreach (Thing thing in gravship.Things)
        {
            if (thing is Building_LiftController controller && controller.PreSwapPosition.IsValid)
            {
                carriers[controller.PreSwapPosition] = controller;
            }
        }

        if (carriers.Count == 0)
        {
            return;
        }

        List<ULS_LoweredRecord> boarding = new List<ULS_LoweredRecord>();
        List<Thing_ULS_ControllerContainer> sources =
            new List<Thing_ULS_ControllerContainer>(component.AllContainers);
        for (int i = 0; i < sources.Count; i++)
        {
            Thing_ULS_ControllerContainer source = sources[i];
            boarding.Clear();
            Building_LiftController carrier = null;
            IReadOnlyList<ULS_LoweredRecord> records = source.Records;
            for (int j = 0; j < records.Count; j++)
            {
                ULS_LoweredRecord record = records[j];
                if (record.thing == null || !AllOnShip(ULS_LoweredPlacement.Footprint(record), valid))
                {
                    continue;
                }

                IntVec3 anchor = ULS_LoweredPlacement.Anchor(record);
                if (!carriers.TryGetValue(anchor, out Building_LiftController anchorController))
                {
                    ULS_LogText.Report("ULS_Log_Error_Gameplay_ShipContainerCargo_NoCarrier", anchor, record.thing.LabelCap);
                    continue;
                }

                carrier ??= anchorController;
                boarding.Add(record);
            }

            if (boarding.Count == 0)
            {
                continue;
            }

            CarryHomeArea(gravship, map, boarding);
            MoveToCargo(source, boarding, carrier.GetOrCreateShipCargo(), gravship.originalPosition, map);
        }
    }

    private static void CarryHomeArea(Gravship gravship, Map map, List<ULS_LoweredRecord> boarding)
    {
        MoveableArea_Allowed homeArea = gravship.areas?.homeArea;
        if (homeArea == null)
        {
            return;
        }

        for (int i = 0; i < boarding.Count; i++)
        {
            if (boarding[i].thing is Pawn { playerSettings: { } settings } pawn &&
                settings.AreaRestrictionInPawnCurrentMap == map.areaManager.Home &&
                !homeArea.assignedPawns.Contains(pawn))
            {
                homeArea.assignedPawns.Add(pawn);
                settings.Notify_MapRemoved(pawn.MapHeld);
            }
        }
    }

    private static void MoveToCargo(Thing_ULS_ControllerContainer source, List<ULS_LoweredRecord> boarding,
        ULS_ShipContainerCargo cargo, IntVec3 origin, Map map)
    {
        Thing_ULS_ControllerContainer target = Thing_ULS_ControllerContainer.Create();
        if (!cargo.Add(target, origin))
        {
            target.Destroy();
            return;
        }

        using (source.HoldOpen())
        {
            for (int i = 0; i < boarding.Count; i++)
            {
                ULS_LoweredRecord record = boarding[i];
                Thing thing = source.Release(record);
                if (thing == null)
                {
                    continue;
                }

                if (!target.Destroyed && target.Accept(thing, record, map))
                {
                    continue;
                }

                if (!source.Accept(thing, record, map))
                {
                    ULS_LogText.Report("ULS_Log_Error_Loss_LiftController_LowerInRejectedNotBackToOwner", map,
                        thing.LabelCap, source);
                }
            }
        }
    }

    internal static void Land(Gravship gravship, IntVec3 root, Map map)
    {
        ULS_ControllerContainerMapComponent component = ULS_ControllerContainerMapComponent.For(map);
        Rot4 shipRotation = gravship.Rotation;
        foreach (Thing thing in gravship.ThingPlacements.Keys)
        {
            if (thing is not Building_LiftController { Spawned: true } carrier ||
                carrier.ShipCargo is not { IsEmpty: false } cargo)
            {
                continue;
            }

            IntVec3 origin = cargo.TakeoffOrigin;
            List<Thing_ULS_ControllerContainer> containers =
                new List<Thing_ULS_ControllerContainer>(cargo.Containers);
            for (int i = 0; i < containers.Count; i++)
            {
                Thing_ULS_ControllerContainer container = containers[i];
                IReadOnlyList<ULS_LoweredRecord> records = container.Records;
                for (int j = 0; j < records.Count; j++)
                {
                    ULS_LoweredRecord record = records[j];
                    if (record.thing is not { } lowered)
                    {
                        continue;
                    }

                    lowered.Position = root + ULS_LoweredRecordShip.LandedOffset(lowered.def, lowered.Position - origin,
                        shipRotation);
                    ULS_LoweredRecordShip.RotateRecord(record, shipRotation.AsInt);
                }

                cargo.Remove(container);
                if (component == null || !component.AdoptLanded(container))
                {
                    container.Destroy();
                }
            }

            carrier.ClearShipCargo();
        }
    }

    private static bool AllOnShip(CellRect footprint, HashSet<IntVec3> valid)
    {
        foreach (IntVec3 cell in footprint)
        {
            if (!valid.Contains(cell))
            {
                return false;
            }
        }

        return true;
    }
}
