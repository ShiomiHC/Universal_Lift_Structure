namespace Universal_Lift_Structure;

internal sealed partial class ULS_LiftRunContent
{
    internal static bool FollowsThreshold(Thing thing)
    {
        if (!ULS_LoweredContents.IsStructure(thing))
        {
            return false;
        }

        ULS_PassageRules.ClassifyStructure(thing.def, out ULS_StructureClass kind, out _);
        return kind != ULS_StructureClass.Passable;
    }

    private static bool Contains(CellRect outer, CellRect inner) =>
        outer.Contains(inner.Min) && outer.Contains(inner.Max);

    private static Thing MapRoot(Thing thing, HashSet<Thing> candidates)
    {
        if (GenConstruct.GetWallAttachedTo(thing) is { } wall)
        {
            return wall;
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

        if (!ULS_LoweredContents.IsStructure(thing) && thing.Position.GetEdifice(thing.Map) is { } edifice &&
            candidates.Contains(edifice) && !FollowsThreshold(edifice) && Contains(edifice.OccupiedRect(), thing.OccupiedRect()))
        {
            return edifice;
        }

        return thing;
    }

    private Thing ContainerRoot(ULS_LoweredRecord record, HashSet<Thing> candidates)
    {
        Thing thing = record.thing;
        bool attachment = GenConstruct.BuiltDefOf(thing.def) is ThingDef { building.isAttachment: true };
        if (!attachment)
        {
            if (record.mechCharger is { } charger && candidates.Contains(charger))
            {
                return charger;
            }

            if (ULS_LoweredContents.IsStructure(thing))
            {
                return thing;
            }
        }

        IntVec3 cell = ULS_LoweredPlacement.Anchor(record);
        if (attachment)
        {
            cell += GenAdj.CardinalDirections[ULS_LoweredPlacement.Rotation(record).AsInt];
        }

        List<ULS_LoweredRecord> covering = ULS_ControllerContainerMapComponent.For(groupComp.map)?.CoveringAt(cell);
        if (covering != null)
        {
            foreach (ULS_LoweredRecord other in covering)
            {
                Thing parent = other.thing;
                if (!candidates.Contains(parent))
                {
                    continue;
                }

                if (attachment ? GenConstruct.BuiltDefOf(parent.def) is ThingDef { building.supportsWallAttachments: true }
                    : ULS_LoweredContents.IsEdificeThing(parent) && !FollowsThreshold(parent) &&
                      Contains(ULS_LoweredPlacement.Footprint(other), ULS_LoweredPlacement.Footprint(record)))
                {
                    return parent;
                }
            }
        }

        return thing;
    }

    private void CollectThresholdContents(ULS_GroupLiftRun run, List<Thing> contents)
    {
        using var _1 = new PooledHashSet<Thing>(out var selected);
        foreach (IntVec3 cell in run.MemberCells)
        {
            foreach (Thing thing in groupComp.map.thingGrid.ThingsListAtFast(cell))
            {
                if (thing.Position != cell || !FollowsThreshold(thing) || GenConstruct.GetWallAttachedTo(thing) != null ||
                    !ULS_LoweredContents.ShouldCollect(thing, run.MemberCells, run.StructureSet))
                {
                    continue;
                }

                selected.Add(thing);
                bool pawnsBlock = thing is Building_Door door && !run.DoorOpenFor(door);
                foreach (IntVec3 occupied in thing.OccupiedRect())
                {
                    foreach (Thing other in groupComp.map.thingGrid.ThingsListAtFast(occupied))
                    {
                        if (other != thing && !ULS_LandingConflict.IsVehicle(other) &&
                            ULS_LandingConflict.Blocks(thing.def, pawnsBlock, other))
                        {
                            selected.Add(other);
                        }
                    }
                }
            }
        }

        using var _2 = new PooledHashSet<Building>(out var edifices);
        foreach (Building structure in run.StructureSet)
        {
            if (run.OnMap(structure) && selected.Contains(GenConstruct.GetWallAttachedTo(structure) ?? structure))
            {
                edifices.Add(structure);
            }
        }

        ULS_LoweredContents.CollectRunContents(groupComp.map, run.members, edifices, contents);
        for (int i = contents.Count - 1; i >= 0; i--)
        {
            Thing thing = contents[i];
            Thing root = GenConstruct.GetWallAttachedTo(thing) ?? thing;
            if (!selected.Contains(root) && !(thing is Plant && thing.Position.GetEdifice(groupComp.map) is Building_PlantGrower))
            {
                contents.RemoveAt(i);
            }
        }
    }

    internal bool LowerCoverBatches(ULS_GroupLiftRun run, List<IntVec3> cells)
    {
        using var _1 = new PooledList<Thing>(out var contents);
        using var _2 = new PooledHashSet<Thing>(out var candidates);
        using var _3 = new PooledHashSet<Thing>(out var selected);
        using var _4 = new PooledHashSet<IntVec3>(out var closing);
        using var _5 = new PooledList<(Thing root, Thing thing, ULS_ContentDrawPose pose)>(out var pieces);
        closing.UnionWith(cells);
        ULS_LoweredContents.CollectRunContents(groupComp.map, run.members, run.StructureSet, contents);
        candidates.UnionWith(contents);
        foreach (Thing thing in contents)
        {
            Thing root = MapRoot(thing, candidates);
            if (!candidates.Contains(root) || FollowsThreshold(root) || groupComp.CoverDrop.IsLandingConflict(thing))
            {
                continue;
            }

            pieces.Add((root, thing, default));
            foreach (IntVec3 cell in thing.OccupiedRect())
            {
                if (closing.Contains(cell) || run.reconcileLanding && root is Building building &&
                    run.StructureSet.Contains(building) && !run.CellExposed(cell, Find.TickManager.TicksGame))
                {
                    selected.Add(root);
                    break;
                }
            }
        }

        if (selected.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < pieces.Count; i++)
        {
            var piece = pieces[i];
            if (selected.Contains(piece.root) && ULS_LoweredContents.IsContentKind(piece.thing))
            {
                pieces[i] = (piece.root, piece.thing, ULS_PlatformContentDraw.CapturePose(piece.thing));
            }
        }

        pieces.Sort(static (a, b) => a.root == b.root ? ULS_LoweredContents.CompareLowerInOrder(a.thing, b.thing)
            : a.root.thingIDNumber.CompareTo(b.root.thingIDNumber));
        Thing_ULS_ControllerContainer container = Thing_ULS_ControllerContainer.Create();
        using var hold = container.HoldOpen();
        using var _6 = new PooledList<ULS_ContentDrawPose>(out var poses);
        using var _7 = new PooledHashSet<Building>(out var edifices);
        for (int i = 0; i < pieces.Count;)
        {
            Thing root = pieces[i].root;
            contents.Clear();
            poses.Clear();
            edifices.Clear();
            do
            {
                var piece = pieces[i++];
                if (ULS_LoweredContents.IsEdificeThing(piece.thing))
                {
                    edifices.Add((Building)piece.thing);
                }

                contents.Add(piece.thing);
                poses.Add(piece.pose);
            } while (i < pieces.Count && pieces[i].root == root);

            if (!selected.Contains(root))
            {
                continue;
            }

            for (int j = contents.Count - 1; j >= 0; j--)
            {
                if (contents[j] is Plant plant && !ULS_LoweredContents.ShouldCollect(plant, run.MemberCells, edifices))
                {
                    contents.RemoveAt(j);
                    poses.RemoveAt(j);
                }
            }

            if (!TryLowerBatch(run, contents, poses, container, out string failure, out int leftovers))
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_LiftRun_LowerInContentFailed", run.groupId,
                    ULS_LogText.Format("ULS_Log_Frag_LiftRun_LowerInAtCoverClose"), failure,
                    ULS_LogText.Format("ULS_Log_Frag_LiftRun_LowerInLeftInPlace") +
                    (leftovers > 0 ? ULS_LogText.Format("ULS_Log_Frag_LiftRun_LowerInRollbackLeftover", leftovers) : ""));
            }
        }

        return true;
    }

    internal bool RaiseCoverBatches(ULS_GroupLiftRun run, List<IntVec3> cells, int now)
    {
        using var _1 = new PooledList<(Building_LiftController holder, ULS_LoweredRecord record)>(out var records);
        using var _2 = new PooledHashSet<Thing>(out var candidates);
        using var _3 = new PooledHashSet<IntVec3>(out var opening);
        using var _4 = new PooledHashSet<Thing>(out var selected);
        using var _5 = new PooledHashSet<Thing>(out var blocked);
        using var _6 = new PooledList<Thing>(out var roots);
        opening.UnionWith(cells);
        CollectRaiseOuts(run, records);
        foreach (var entry in records)
        {
            candidates.Add(entry.record.thing);
        }

        foreach (var (holder, record) in records)
        {
            Thing root = ContainerRoot(record, candidates);
            roots.Add(root);
            CellRect footprint = ULS_LoweredPlacement.Footprint(record);
            if (FollowsThreshold(root) || groupComp.CoverDrop.IsLandingConflict(record.thing, footprint) ||
                !run.FootprintExposed(footprint, now) ||
                root == record.thing && GenConstruct.BuiltDefOf(root.def) is ThingDef { building.isAttachment: true })
            {
                blocked.Add(root);
                continue;
            }

            foreach (IntVec3 cell in footprint)
            {
                if (opening.Contains(cell))
                {
                    selected.Add(root);
                    break;
                }
            }
        }

        for (int i = records.Count - 1; i >= 0; i--)
        {
            if (!selected.Contains(roots[i]) || blocked.Contains(roots[i]))
            {
                records.RemoveAt(i);
                roots.RemoveAt(i);
            }
        }

        for (int i = 0; i < records.Count; i++)
        {
            var (holder, record) = records[i];
            if (ULS_LoweredContents.IsStructure(record.thing) && ULS_LandingConflict.AnyHitIn(groupComp.map,
                ULS_LoweredPlacement.Footprint(record), record.thing.def,
                ULS_LandingConflict.PawnsBlock(holder, record.thing as Building)))
            {
                blocked.Add(roots[i]);
            }
        }

        for (int i = records.Count - 1; i >= 0; i--)
        {
            if (blocked.Contains(roots[i]))
            {
                records.RemoveAt(i);
            }
        }

        if (records.Count == 0)
        {
            return false;
        }

        RaiseRecords(run, records, originalCellOnly: true);
        return true;
    }
}
