namespace Universal_Lift_Structure;

internal enum ULS_LoweredKind
{
    Edifice,
    NonEdificeBuilding,
    Pawn,
    Corpse,
    Item,
    OtherCollectible,
    Other
}

internal static class ULS_LoweredContents
{
    internal static bool ShouldCollect(Thing thing, HashSet<IntVec3> lowerCells)
    {
        if (!WouldCollectDef(thing.def))
        {
            return false;
        }

        foreach (IntVec3 cell in thing.OccupiedRect())
        {
            if (!lowerCells.Contains(cell))
            {
                return false;
            }
        }

        return true;
    }

    internal static bool ShouldCollect(Thing thing, HashSet<IntVec3> lowerCells, HashSet<Building> edifices)
    {
        if (edifices != null && thing is Plant { Spawned: true } &&
            thing.Position.GetEdifice(thing.Map) is Building_PlantGrower grower)
        {
            return edifices.Contains(grower) && lowerCells.Contains(thing.Position);
        }

        if (!ShouldCollect(thing, lowerCells) ||
            (edifices != null && IsEdificeThing(thing) && !edifices.Contains((Building)thing)))
        {
            return false;
        }

        Thing host = ULS_TransitHost.OnMap(thing);
        return host == null || ShouldCollect(host, lowerCells, edifices);
    }

    internal static bool IsWallAttachment(Thing thing) =>
        GenConstruct.BuiltDefOf(thing.def) is ThingDef { building.isAttachment: true };

    internal static Thing WallAttachedTo(Thing thing)
    {
        if (!IsWallAttachment(thing))
        {
            return null;
        }

#pragma warning disable RS0030
        return GenConstruct.GetWallAttachedTo(thing);
#pragma warning restore RS0030
    }

    internal static void WallCells(CellRect footprint, Rot4 rotation, List<IntVec3> cells)
    {
        bool alongX = !rotation.IsHorizontal;
        int min = alongX ? footprint.minX : footprint.minZ;
        int length = alongX ? footprint.Width : footprint.Height;
        int mid = alongX ? footprint.CenterCell.x : footprint.CenterCell.z;
        int outer = rotation.AsInt switch
        {
            0 => footprint.maxZ + 1,
            1 => footprint.maxX + 1,
            2 => footprint.minZ - 1,
            _ => footprint.minX - 1
        };

        for (int step = 0; step < 2 * length; step++)
        {
            int along = mid + ((step & 1) == 1 ? -(step + 1) / 2 : step / 2);
            if (along >= min && along < min + length)
            {
                cells.Add(alongX ? new IntVec3(along, 0, outer) : new IntVec3(outer, 0, along));
            }
        }
    }

    internal static string DescribeOrphanState(Thing thing)
    {
        return ULS_LogText.Format("ULS_Log_Frag_LoweredContents_OrphanState", thing.Spawned, thing.Destroyed,
            (object)thing.ParentHolder?.ToString() ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_None"));
    }

    internal static ULS_LoweredKind KindOf(Thing thing)
    {
        if (thing?.def == null)
        {
            return ULS_LoweredKind.Other;
        }

        if (thing is Pawn)
        {
            return ULS_LoweredKind.Pawn;
        }

        if (thing is Corpse)
        {
            return ULS_LoweredKind.Corpse;
        }

        return thing.def.category switch
        {
            ThingCategory.Building => thing is Building && thing.def.IsEdifice()
                ? ULS_LoweredKind.Edifice
                : ULS_LoweredKind.NonEdificeBuilding,
            ThingCategory.Item => ULS_LoweredKind.Item,
            ThingCategory.Filth or ThingCategory.Plant or ThingCategory.PsychicEmitter => ULS_LoweredKind.OtherCollectible,
            _ => ULS_LoweredKind.Other
        };
    }

    internal static bool IsStructure(Thing thing) => KindOf(thing) is ULS_LoweredKind.Edifice or ULS_LoweredKind.NonEdificeBuilding;

    internal static bool IsEdificeThing(Thing thing) => KindOf(thing) == ULS_LoweredKind.Edifice;

    internal static bool IsContentKind(Thing thing) =>
        KindOf(thing) is ULS_LoweredKind.NonEdificeBuilding or ULS_LoweredKind.Item or ULS_LoweredKind.OtherCollectible;

    internal static bool IsMultiCell(ThingDef def) => def.size != IntVec2.One;

    internal static bool WouldCollectDef(ThingDef def) =>
        UniversalLiftStructureMod.Settings.StoresCategory(ClassifyLoweringCategory(def));

    internal static ULS_LoweringCategory ClassifyLoweringCategory(ThingDef def)
    {
        if (def == null || def.IsBlueprint || Building_LiftController.IsControllerOrBuildDef(def) ||
            def == ULS_ThingDefOf.ULS_ControllerContainer || ULS_RuinDefs.IsRuinDef(def))
        {
            return ULS_LoweringCategory.None;
        }

        switch (def.category)
        {
            case ThingCategory.Pawn:
                return ULS_LoweringCategory.Pawn;
            case ThingCategory.Item:
                return def.IsCorpse ? ULS_LoweringCategory.Corpse : ULS_LoweringCategory.Item;
            case ThingCategory.Building:
                if (def.altitudeLayer == AltitudeLayer.Conduits)
                {
                    return ULS_LoweringCategory.ConduitLayer;
                }

                return def.IsEdifice() ? ULS_LoweringCategory.Structure : ULS_LoweringCategory.NonEdifice;
            case ThingCategory.Plant:
                return ULS_LoweringCategory.Plant;
            case ThingCategory.Filth:
            case ThingCategory.PsychicEmitter:
                return ULS_LoweringCategory.Other;
            default:
                return ULS_LoweringCategory.None;
        }
    }

    internal static void CollectRunContents(Map map, List<Building_LiftController> members,
        HashSet<Building> runEdifices, List<Thing> outThings)
    {
        using var _1 = new PooledHashSet<IntVec3>(out var lowerCells);
        for (int i = 0; i < members.Count; i++)
        {
            if (members[i] is not { Spawned: true } member)
            {
                continue;
            }

            foreach (IntVec3 cell in member.OccupiedRect())
            {
                lowerCells.Add(cell);
            }
        }

        using var _2 = new PooledHashSet<Thing>(out var seen);
        foreach (IntVec3 cell in lowerCells)
        {
            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (seen.Contains(thing) || !ShouldCollect(thing, lowerCells, runEdifices))
                {
                    continue;
                }

                seen.Add(thing);
                outThings.Add(thing);
            }
        }

        outThings.Sort(CompareLowerInOrder);
    }

    internal static int CompareLowerInOrder(Thing a, Thing b)
    {
        int rank = LoweringRank(a).CompareTo(LoweringRank(b));
        return rank != 0 ? rank : a.thingIDNumber.CompareTo(b.thingIDNumber);
    }

    internal static void DestroyLooseFiresAt(Map map, List<IntVec3> cells)
    {
        using var _ = new PooledList<Fire>(out var fires);
        for (int c = 0; c < cells.Count; c++)
        {
            List<Thing> things = map.thingGrid.ThingsListAtFast(cells[c]);
            for (int j = 0; j < things.Count; j++)
            {
                if (things[j] is Fire { parent: null, Destroyed: false } fire && !fires.Contains(fire))
                {
                    fires.Add(fire);
                }
            }
        }

        for (int i = 0; i < fires.Count; i++)
        {
            if (!fires[i].Destroyed)
            {
                fires[i].Destroy();
            }
        }
    }

    internal static void DestroyLooseFires(Map map, List<Building_LiftController> members)
    {
        using var _ = new PooledList<IntVec3>(out var cells);
        for (int i = 0; i < members.Count; i++)
        {
            if (members[i] is { Spawned: true } member)
            {
                foreach (IntVec3 cell in member.OccupiedRect())
                {
                    cells.Add(cell);
                }
            }
        }

        DestroyLooseFiresAt(map, cells);
    }

    private static int LoweringRank(Thing thing)
    {
        return KindOf(thing) switch
        {
            ULS_LoweredKind.Pawn => 0,
            ULS_LoweredKind.Item or ULS_LoweredKind.Corpse => 1,
            ULS_LoweredKind.OtherCollectible => 2,
            _ => 3
        };
    }
}
