namespace Universal_Lift_Structure;

internal static class ULS_TransitHost
{
    private static bool Attached(Thing thing, Building edifice) =>
        thing is Building building && building != edifice &&
        ULS_LiftCompatHooks.AttachedToEdifice?.Invoke(building, edifice) == true;

    internal static bool Dependent(Thing thing) => ULS_LoweredContents.IsWallAttachment(thing) || Attached(thing, null);

    private static bool GroupsWith(Thing edifice, CellRect outer, CellRect inner) =>
        !ULS_LiftRunContent.FollowsThreshold(edifice) && outer.Contains(inner.Min) && outer.Contains(inner.Max);

    internal static Thing OnMap(Thing thing, HashSet<Thing> candidates = null)
    {
        if (ULS_LoweredContents.WallAttachedTo(thing) is { } wall)
        {
            return wall;
        }

        if (ULS_LoweredContents.IsStructure(thing))
        {
            return Attached(thing, null) && thing.Spawned && thing.Position.GetEdifice(thing.Map) is { } host &&
                Attached(thing, host) ? host : null;
        }

        if (candidates == null)
        {
            return null;
        }

        if (thing is Pawn { RaceProps.IsMechanoid: true } pawn)
        {
            foreach (Thing candidate in candidates)
            {
                if (candidate is Building_MechCharger charger && charger.CurrentlyChargingMech == pawn)
                {
                    return charger;
                }
            }
        }

        return thing.Position.GetEdifice(thing.Map) is { } edifice && candidates.Contains(edifice) &&
            GroupsWith(edifice, edifice.OccupiedRect(), thing.OccupiedRect()) ? edifice : null;
    }

    internal static Thing InContainer(Map map, ULS_LoweredRecord record, HashSet<Thing> candidates)
    {
        Thing thing = record.thing;
        bool wall = ULS_LoweredContents.IsWallAttachment(thing);
        bool structure = ULS_LoweredContents.IsStructure(thing);
        if (!wall && record.mechCharger is { } charger && candidates.Contains(charger))
        {
            return charger;
        }

        if (!wall && structure && !Attached(thing, null))
        {
            return null;
        }

        ULS_ControllerContainerMapComponent comp = ULS_ControllerContainerMapComponent.For(map);
        if (!wall)
        {
            return CoveringHost(comp, ULS_LoweredPlacement.Anchor(record), record, candidates, false, structure);
        }

        using var _ = new PooledList<IntVec3>(out var wallCells);
        ULS_LoweredContents.WallCells(ULS_LoweredPlacement.Footprint(record), ULS_LoweredPlacement.Rotation(record), wallCells);
        foreach (IntVec3 cell in wallCells)
        {
            if (CoveringHost(comp, cell, record, candidates, true, structure) is { } host)
            {
                return host;
            }
        }

        return null;
    }

    private static Thing CoveringHost(ULS_ControllerContainerMapComponent comp, IntVec3 cell, ULS_LoweredRecord record,
        HashSet<Thing> candidates, bool wall, bool structure)
    {
        List<ULS_LoweredRecord> covering = comp?.CoveringAt(cell);
        if (covering == null)
        {
            return null;
        }

        foreach (ULS_LoweredRecord other in covering)
        {
            Thing parent = other.thing;
            if (!candidates.Contains(parent))
            {
                continue;
            }

            if (wall ? GenConstruct.BuiltDefOf(parent.def) is ThingDef { building.supportsWallAttachments: true }
                : ULS_LoweredContents.IsEdificeThing(parent) && (structure ? Attached(record.thing, (Building)parent)
                    : GroupsWith(parent, ULS_LoweredPlacement.Footprint(other), ULS_LoweredPlacement.Footprint(record))))
            {
                return parent;
            }
        }

        return null;
    }
}
