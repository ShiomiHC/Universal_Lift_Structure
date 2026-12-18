namespace Universal_Lift_Structure;

internal static class ULS_LandingConflict
{
    internal static bool IsVehicle(Thing thing) =>
        thing is Pawn pawn && ULS_VehicleCompatHooks.IsVehicle?.Invoke(pawn) == true;

    internal static bool BlocksPawn(ThingDef lowered, bool pawnsBlock) =>
        pawnsBlock || lowered.passability == Traversability.Impassable;

    internal static bool Blocks(ThingDef lowered, bool pawnsBlock, Thing t)
    {
        if (Building_LiftController.IsControllerOrBuild(t) || t.def.IsBlueprint || t is Building_ULS_ControllerRuin)
        {
            return false;
        }

        if (t is Pawn pawn)
        {
            return IsVehicle(pawn) ? ULS_VehicleCompatHooks.Impassable(pawn, lowered) : BlocksPawn(lowered, pawnsBlock);
        }

        if (t.def.category == ThingCategory.Item)
        {
            return lowered.surfaceType == SurfaceType.None && lowered.passability != Traversability.Standable;
        }

        if (t.def.category is ThingCategory.Plant or ThingCategory.Filth)
        {
            return false;
        }

        return GenSpawn.SpawningWipes(lowered, t.def);
    }

    internal static bool PawnsBlock(Building_LiftController holder, Building structure)
    {
        if (structure is not Building_Door door)
        {
            return false;
        }

        ULS_GroupLiftRun run = holder?.AttachedLiftRun;
        return run == null ? !door.Open : !run.DoorOpenFor(structure);
    }

    internal static void CollectFootprintHits(Map map, Building_LiftController holder, bool pawnsBlock,
        List<(IntVec3 cell, Thing blocker)> outHits)
    {
        using var _ = new PooledList<ULS_LoweredRecord>(out var records);
        holder.CollectLoweredBuildingRecords(ULS_TrayScope.Current, records);
        ULS_LoweredRecord edifice = EdificeAmong(records);
        for (int i = 0; i < records.Count; i++)
        {
            ULS_LoweredRecord record = records[i];
            CollectHitsIn(map, holder.FootprintOf(record), record.thing.def, pawnsBlock && record == edifice, outHits);
        }
    }

    private static ULS_LoweredRecord EdificeAmong(List<ULS_LoweredRecord> records)
    {
        for (int i = 0; i < records.Count; i++)
        {
            if (ULS_LoweredContents.IsEdificeThing(records[i].thing))
            {
                return records[i];
            }
        }

        return null;
    }

    internal static bool AnyFootprintHit(Map map, Building_LiftController holder, bool pawnsBlock)
    {
        return TryGetFirstFootprintHit(map, holder, pawnsBlock, out _);
    }

    internal static bool TryGetFirstFootprintHit(Map map, Building_LiftController holder, bool pawnsBlock,
        out Thing blocker)
    {
        blocker = null;
        using var _ = new PooledList<ULS_LoweredRecord>(out var records);
        holder.CollectLoweredBuildingRecords(ULS_TrayScope.Current, records);
        ULS_LoweredRecord edifice = EdificeAmong(records);
        for (int i = 0; i < records.Count; i++)
        {
            ULS_LoweredRecord record = records[i];
            blocker = FirstBlockerIn(map, holder.FootprintOf(record), record.thing.def,
                pawnsBlock && record == edifice);
            if (blocker != null)
            {
                return true;
            }
        }

        return false;
    }

    internal static Thing FirstBlockerIn(Map map, CellRect footprint, ThingDef lowered, bool pawnsBlock,
        bool ignoreItems = false)
    {
        Scan(map, footprint, lowered, pawnsBlock, ignoreItems, null, out Thing first);
        return first;
    }

    private static void CollectHitsIn(Map map, CellRect footprint, ThingDef lowered, bool pawnsBlock,
        List<(IntVec3 cell, Thing blocker)> outHits)
    {
        Scan(map, footprint, lowered, pawnsBlock, ignoreItems: false, outHits, out _);
    }

    internal static bool AnyHitIn(Map map, CellRect footprint, ThingDef lowered, bool pawnsBlock,
        bool ignoreItems = false)
    {
        return Scan(map, footprint, lowered, pawnsBlock, ignoreItems, null, out _);
    }

    private static bool Scan(Map map, CellRect footprint, ThingDef lowered, bool pawnsBlock, bool ignoreItems,
        List<(IntVec3 cell, Thing blocker)> outHits, out Thing first)
    {
        first = null;
        bool any = false;
        foreach (IntVec3 cell in footprint)
        {
            List<Thing> things = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < things.Count; i++)
            {
                Thing t = things[i];
                if (ignoreItems && t.def.category == ThingCategory.Item || !Blocks(lowered, pawnsBlock, t))
                {
                    continue;
                }

                if (outHits == null)
                {
                    first = t;
                    return true;
                }

                outHits.Add((cell, t));
                any = true;
            }
        }

        return any;
    }
}
