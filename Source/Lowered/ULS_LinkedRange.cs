namespace Universal_Lift_Structure;

internal sealed class ULS_LinkedRange
{
    internal readonly List<Building_LiftController> controllers = new();

    internal readonly List<ULS_LoweredRecord> records = new();

    internal readonly List<Thing> onMapObjects = new();

    internal int Count => controllers.Count;

    [ULS_ScratchBuffer]
    private static ULS_LinkedRange active;

    [ULS_ScratchBuffer]
    internal static Thing Minifying;

    internal static bool IsInActiveScope(Building_LiftController controller) =>
        active != null && active.controllers.Contains(controller);

    internal static ULS_LinkedRange Compute(Building_LiftController origin)
    {
        ULS_LinkedRange range = new ULS_LinkedRange();
        ComputeInto(origin, range);
        return range;
    }

    internal static void ComputeInto(Building_LiftController origin, ULS_LinkedRange range, bool loweredOnly = false)
    {
        range.Clear();
        range.controllers.Add(origin);
        Map map = origin.Map;
        if (map == null || !origin.Spawned)
        {
            return;
        }

        Queue<Building_LiftController> queue = computeQueue;
        queue.Clear();
        queue.Enqueue(origin);
        List<ULS_LoweredRecord> coveringRecords = computeRecords;
        try
        {
        while (queue.Count > 0)
        {
            Building_LiftController controller = queue.Dequeue();
            if (loweredOnly && controller.AttachedLiftRun != null)
            {
                continue;
            }

            coveringRecords.Clear();
            ULS_ControllerContainers.MultiCellRecordsCovering(map, controller.Position, ULS_TrayScope.All, coveringRecords);
            for (int i = 0; i < coveringRecords.Count; i++)
            {
                ULS_LoweredRecord record = coveringRecords[i];
                if (!computeSeen.Add(record))
                {
                    continue;
                }

                range.records.Add(record);
                range.Enlist(map, ULS_LoweredPlacement.Footprint(record), queue);
            }

            ULS_GroupLiftRun run = controller.AttachedLiftRun;
            if (loweredOnly || run == null || run.direction != ULS_LiftDirection.Lowering)
            {
                continue;
            }

            if (!ReferenceEquals(computeRun, run))
            {
                computeRun = run;
                run.CollectMemberCells(computeRunCells);
                computeRunEdifices.Clear();
                foreach (Building structure in run.structureByHolder.Values)
                {
                    if (run.OnMap(structure))
                    {
                        computeRunEdifices.Add(structure);
                    }
                }
            }

            List<Thing> things = map.thingGrid.ThingsListAtFast(controller.Position);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (!ULS_LoweredContents.IsMultiCell(thing.def) || range.onMapObjects.Contains(thing) ||
                    !ULS_LoweredContents.ShouldCollect(thing, computeRunCells, computeRunEdifices) ||
                    !run.owner.CoverDrop.OnExposedPlatform(thing, run))
                {
                    continue;
                }

                range.onMapObjects.Add(thing);
                range.Enlist(map, thing.OccupiedRect(), queue);
            }
        }

        if (!loweredOnly)
        {
            for (int i = 0; i < range.controllers.Count; i++)
            {
                coveringRecords.Clear();
                ULS_ControllerContainers.RecordsAnchoredAt(map, range.controllers[i].Position, ULS_TrayScope.All, coveringRecords);
                for (int j = 0; j < coveringRecords.Count; j++)
                {
                    if (computeSeen.Add(coveringRecords[j]))
                    {
                        range.records.Add(coveringRecords[j]);
                    }
                }
            }
        }
        }
        finally
        {
            queue.Clear();
            coveringRecords.Clear();
            computeSeen.Clear();
            computeRun = null;
            computeRunCells.Clear();
            computeRunEdifices.Clear();
        }
    }

    [ULS_ScratchBuffer]
    private static readonly Queue<Building_LiftController> computeQueue = new Queue<Building_LiftController>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LoweredRecord> computeRecords = new List<ULS_LoweredRecord>();

    [ULS_ScratchBuffer]
    private static readonly HashSet<ULS_LoweredRecord> computeSeen = new HashSet<ULS_LoweredRecord>();

    [ULS_ScratchBuffer]
    private static ULS_GroupLiftRun computeRun;

    [ULS_ScratchBuffer]
    private static readonly HashSet<IntVec3> computeRunCells = new HashSet<IntVec3>();

    [ULS_ScratchBuffer]
    private static readonly HashSet<Building> computeRunEdifices = new HashSet<Building>();

    internal void Clear()
    {
        controllers.Clear();
        records.Clear();
        onMapObjects.Clear();
    }

    private void Enlist(Map map, CellRect rect, Queue<Building_LiftController> queue)
    {
        foreach (IntVec3 cell in rect)
        {
            if (cell.InBounds(map) && ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController found) &&
                !controllers.Contains(found))
            {
                controllers.Add(found);
                queue.Enqueue(found);
            }
        }
    }

    internal static ULS_HostLeaveMode LeaveModeOf(DestroyMode mode)
    {
        return mode switch
        {
            DestroyMode.KillFinalize or DestroyMode.KillFinalizeLeavingsOnly => ULS_HostLeaveMode.Collapse,
            DestroyMode.Deconstruct => ULS_HostLeaveMode.Deconstruct,
            _ => ULS_HostLeaveMode.Vanish
        };
    }

    private static bool IsCurrent(ULS_LoweredRecord record) => record.stowedTray < 0;

    private static bool IsStowed(ULS_LoweredRecord record) => record.stowedTray >= 0;

    internal static void HandleDestroy(Building_LiftController origin, DestroyMode mode)
    {
        using var attachmentBatch = new ULS_StructureTransit.AttachmentBatch();
        Map map = origin.Map;
        if (IsInActiveScope(origin))
        {
            return;
        }

        ULS_HostLeaveMode leaveMode = LeaveModeOf(mode);
        ULS_LinkedRange range = Compute(origin);
        ULS_LinkedRange previous = active;
        active = range;
        try
        {
            switch (leaveMode)
            {
                case ULS_HostLeaveMode.Collapse:
                    ULS_LoweredCollapse.Run(range, origin);
                    range.DestroyOthers(origin, DestroyMode.KillFinalize);
                    break;
                case ULS_HostLeaveMode.Deconstruct:
                    range.DisposeRecords(map, ULS_LoweredDisposition.RaiseOutAtRecord, structures: true, IsCurrent);
                    range.DisposeRecords(map, ULS_LoweredDisposition.RaiseOutAtRecord, structures: false, IsCurrent);
                    range.DisposeRecords(map, ULS_LoweredDisposition.MinifyOrRefund, structures: true, IsStowed);
                    range.DisposeRecords(map, ULS_LoweredDisposition.RaiseOutAtRecord, structures: false, IsStowed);
                    range.DestroyOthers(origin, DestroyMode.Deconstruct);
                    break;
                default:
                    IntVec3 originCell = origin.Position;
                    Predicate<ULS_LoweredRecord> leaving = record =>
                        ULS_LoweredPlacement.Anchor(record) == originCell || ULS_LoweredContents.IsMultiCell(record.thing.def);
                    range.DestroyOnMapObjects(origin);
                    range.DisposeRecords(map, ULS_LoweredDisposition.RaiseOutAtRecord, structures: true,
                        record => leaving(record) && IsCurrent(record));
                    range.DisposeRecords(map, ULS_LoweredDisposition.RaiseOutAtRecord, structures: false,
                        record => leaving(record) && IsCurrent(record));
                    range.DisposeRecords(map, ULS_LoweredDisposition.MinifyOrRefund, structures: true,
                        record => leaving(record) && IsStowed(record));
                    range.DisposeRecords(map, ULS_LoweredDisposition.RaiseOutAtRecord, structures: false,
                        record => leaving(record) && IsStowed(record));
                    break;
            }
        }
        finally
        {
            active = previous;
        }
    }

    internal static void HandleUninstall(Building_LiftController origin)
    {
        using var attachmentBatch = new ULS_StructureTransit.AttachmentBatch();
        Map map = origin.Map;
        IntVec3 near = origin.Position;
        ULS_LinkedRange range = Compute(origin);
        ULS_LinkedRange previous = active;
        active = range;
        try
        {
            range.UninstallStructures(map, near, IsCurrent);
            range.DisposeRecords(map, ULS_LoweredDisposition.RaiseOutAtRecord, structures: false, IsCurrent);
            range.UninstallStructures(map, near, IsStowed);
            range.DisposeRecords(map, ULS_LoweredDisposition.RaiseOutAtRecord, structures: false, IsStowed);
            range.DestroyOthers(origin, DestroyMode.Deconstruct);
        }
        finally
        {
            active = previous;
        }
    }

    private void UninstallStructures(Map map, IntVec3 near, Predicate<ULS_LoweredRecord> only)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            UninstallStructures(map, near, only, dependents: pass == 1);
        }
    }

    private void UninstallStructures(Map map, IntVec3 near, Predicate<ULS_LoweredRecord> only, bool dependents)
    {
        for (int i = 0; i < records.Count; i++)
        {
            ULS_LoweredRecord record = records[i];
            if (ULS_ControllerContainers.ContainerOf(record) is not { } container || !container.Holds(record) ||
                record.thing is not { } thing || !ULS_LoweredContents.IsStructure(thing) || !only(record) ||
                ULS_TransitHost.Dependent(thing) != dependents)
            {
                continue;
            }

            if (!thing.def.Minifiable)
            {
                container.DisposeRecord(record, map,
                    IsCurrent(record) ? ULS_LoweredDisposition.RaiseOutAtRecord : ULS_LoweredDisposition.MinifyOrRefund);
                continue;
            }

            if (IsCurrent(record) && ULS_LoweredContents.IsEdificeThing(thing) &&
                ULS_Utility.TryGetControllerAt(map, ULS_LoweredPlacement.Anchor(record), out Building_LiftController anchorController))
            {
                map.GetComponent<ULS_ControllerGroupMapComponent>()?.LiftDriver.DetachHolderFromRun(anchorController);
            }

            Thing released = container.Release(record);
            if (released is { Destroyed: false })
            {
                ULS_StructureTransit.RaiseOutMinified(released, record, near, map);
            }
        }
    }

    private void DestroyOthers(Building_LiftController origin, DestroyMode mode)
    {
        for (int i = 0; i < controllers.Count; i++)
        {
            Building_LiftController other = controllers[i];
            if (other != origin && !other.Destroyed)
            {
                other.Destroy(mode);
            }
        }
    }

    private void DisposeRecords(Map map, ULS_LoweredDisposition disposition, bool structures,
        Predicate<ULS_LoweredRecord> only = null)
    {
        for (int pass = 0; pass < (structures ? 2 : 1); pass++)
        {
            for (int i = 0; i < records.Count; i++)
            {
                ULS_LoweredRecord record = records[i];
                if (ULS_ControllerContainers.ContainerOf(record) is not { } container || !container.Holds(record) ||
                    record.thing == null || ULS_LoweredContents.IsStructure(record.thing) != structures ||
                    (only != null && !only(record)) || structures && ULS_TransitHost.Dependent(record.thing) != (pass == 1))
                {
                    continue;
                }

                container.DisposeRecord(record, map, disposition);
            }
        }
    }

    private void DestroyOnMapObjects(Building_LiftController origin)
    {
        Map map = origin.Map;
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp != null && groupComp.LiftDriver.DetachStructureForDestroy(origin, out Building ownStructure))
        {
            Building_LiftController.DestroyOnMapStructure(map, ownStructure);
        }

        for (int i = 0; i < onMapObjects.Count; i++)
        {
            Thing obj = onMapObjects[i];
            if (obj.Destroyed || !ULS_LoweredContents.IsStructure(obj))
            {
                continue;
            }

            DetachFromRun(controllers, obj, groupComp);
            Building_LiftController.DestroyOnMapStructure(map, obj);
        }
    }

    internal static void DetachFromRun(List<Building_LiftController> candidates, Thing structure,
        ULS_ControllerGroupMapComponent groupComp)
    {
        if (groupComp == null || structure is not Building)
        {
            return;
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            ULS_GroupLiftRun run = candidates[i].AttachedLiftRun;
            if (run == null)
            {
                continue;
            }

            foreach (KeyValuePair<Building_LiftController, Building> pair in run.structureByHolder)
            {
                if (ReferenceEquals(pair.Value, structure))
                {
                    groupComp.LiftDriver.DetachStructureForDestroy(pair.Key, out _);
                    return;
                }
            }
        }
    }

    internal static int DeconstructWorkMultiplier(Building_LiftController controller)
    {
        ULS_LinkedRange range = Compute(controller);
        int multiplier = range.Count;
        for (int i = 0; i < range.controllers.Count; i++)
        {
            if (range.controllers[i].HasAnyLoweredAllTrays)
            {
                return multiplier * 2;
            }
        }

        return multiplier;
    }

    internal static bool TryFindDeconstructBlock(Building_LiftController origin, out TaggedString reason)
    {
        reason = default;
        Map map = origin.Map;
        ULS_LinkedRange range = Compute(origin);
        List<(Thing thing, IntVec3 anchor, Rot4 rotation)> lowered = new List<(Thing, IntVec3, Rot4)>();
        for (int i = 0; i < range.records.Count; i++)
        {
            ULS_LoweredRecord record = range.records[i];
            if (IsCurrent(record) && record.thing is { } content && ULS_LoweredContents.IsStructure(content))
            {
                lowered.Add((content, ULS_LoweredPlacement.Anchor(record), ULS_LoweredPlacement.Rotation(record)));
            }
        }

        for (int i = 0; i < lowered.Count; i++)
        {
            (Thing thing, IntVec3 anchor, Rot4 rotation) = lowered[i];
            CellRect footprint = ULS_LoweredPlacement.FootprintAt(thing, anchor, rotation);

            Thing blocker = ULS_LandingConflict.FirstBlockerIn(map, footprint, thing.def, false);
            if (blocker != null)
            {
                reason = "ULS_Message_Deconstruct_Blocked".Translate(thing.LabelShort, blocker.LabelShort);
                return true;
            }

            ThingDef buildDef = Comp_ULS_ControllerDeck.BuildDefOf(thing);
            foreach (IntVec3 cell in footprint)
            {
                if (!cell.InBounds(map) ||
                    !ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController under) ||
                    under.GetComp<Comp_ULS_ControllerDeck>() is not { } deck)
                {
                    continue;
                }

                if (deck.RemovalBlocks(buildDef, map, cell))
                {
                    reason = "ULS_Message_Deconstruct_Unsupported".Translate(thing.LabelShort);
                    return true;
                }
            }
        }

        return false;
    }
}
