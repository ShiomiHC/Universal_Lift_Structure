namespace Universal_Lift_Structure;

internal static class ULS_StructureTransit
{
    [ULS_ScratchBuffer]
    internal static Thing LoweringIn;
    [ULS_ScratchBuffer]
    internal static Building_LiftController LoweringInHolder;

    private static int attachmentBatchDepth;
    [ULS_ScratchBuffer]
    private static readonly List<Thing> PendingAttachments = new();

    internal readonly ref struct AttachmentBatch
    {
        public AttachmentBatch()
        {
            attachmentBatchDepth++;
        }

        public void Dispose()
        {
            if (attachmentBatchDepth > 1)
            {
                attachmentBatchDepth--;
                return;
            }

            try
            {
                for (int i = 0; i < PendingAttachments.Count; i++)
                {
                    CheckAttachment(PendingAttachments[i]);
                }
            }
            finally
            {
                PendingAttachments.Clear();
                attachmentBatchDepth = 0;
            }
        }
    }

    internal static bool TryDeferDetachment(Thing attached)
    {
        if (attachmentBatchDepth == 0)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_StructureTransit_MissingAttachmentBatch", attached.LabelCap, attached.Position);
            return false;
        }

        PendingAttachments.Add(attached);
        return true;
    }

    private static void RegisterRaisedAttachment(Thing structure)
    {
        if (!ULS_TransitHost.Dependent(structure))
        {
            return;
        }

        if (attachmentBatchDepth > 0)
        {
            PendingAttachments.Add(structure);
        }
        else
        {
            CheckAttachment(structure);
        }
    }

    private static void CheckAttachment(Thing attached)
    {
        if (!attached.Spawned)
        {
            return;
        }

        Map map = attached.Map;
        IntVec3 cell = attached.Position;
        if (ULS_LoweredContents.IsWallAttachment(attached) ? HasWall(attached, map) : ULS_TransitHost.OnMap(attached) != null)
        {
            return;
        }

        if (attached.def.Minifiable)
        {
            MinifiedThing minified = attached.MakeMinified();
            if (minified == null)
            {
                ULS_LogText.Report("ULS_Log_Error_Loss_StructureTransit_MinifyFailed", map, attached.LabelCap, cell);
                return;
            }

            GenSpawn.Spawn(minified, cell, map);
        }
        else if (attached.def.destroyable)
        {
            attached.Destroy(DestroyMode.Deconstruct);
        }
    }

    private static bool HasWall(Thing attached, Map map)
    {
        using var _ = new PooledList<IntVec3>(out var wallCells);
        ULS_LoweredContents.WallCells(attached.OccupiedRect(), attached.Rotation, wallCells);
        foreach (IntVec3 wallCell in wallCells)
        {
            if (!wallCell.InBounds(map))
            {
                continue;
            }

            foreach (Thing wall in wallCell.GetThingList(map))
            {
                if ((attached is Frame || wall is not (Blueprint or Frame)) &&
                    GenConstruct.BuiltDefOf(wall.def) is ThingDef { building.supportsWallAttachments: true })
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static readonly AccessTools.FieldRef<Thing, bool> GravshipTransportField =
        AccessTools.FieldRefAccess<Thing, bool>("beingTransportedOnGravship");

    private static readonly AccessTools.FieldRef<CompDeepDrill, float> DeepDrillProgressField =
        AccessTools.FieldRefAccess<CompDeepDrill, float>("portionProgress");

    private static readonly AccessTools.FieldRef<CompDeepDrill, float> DeepDrillYieldPctField =
        AccessTools.FieldRefAccess<CompDeepDrill, float>("portionYieldPct");

    private static readonly AccessTools.FieldRef<CompHibernatable, int> EndStartupTickField =
        AccessTools.FieldRefAccess<CompHibernatable, int>("endStartupTick");

    private static readonly AccessTools.FieldRef<Building_Enterable, int> EnterableStartTickField =
        AccessTools.FieldRefAccess<Building_Enterable, int>("startTick");

    private static readonly AccessTools.FieldRef<CompCreatesInfestations, int> LastInfestationTickField =
        AccessTools.FieldRefAccess<CompCreatesInfestations, int>("lastCreatedInfestationTick");

    private static readonly AccessTools.FieldRef<ShipJob_WaitTime, int> WaitJobStartTickField =
        AccessTools.FieldRefAccess<ShipJob_WaitTime, int>("startTick");

    private static readonly AccessTools.FieldRef<CompAssignableToPawn, List<Pawn>> UninstalledAssignedPawns =
        AccessTools.FieldRefAccess<CompAssignableToPawn, List<Pawn>>("uninstalledAssignedPawns");

    internal static void SetGravshipTransport(Thing thing, bool value)
    {
        GravshipTransportField(thing) = value;
    }

    internal static ULS_LoweredRecord Capture(Thing structure, IThingHolder holder)
    {
        ULS_LoweredRecord record = new ULS_LoweredRecord(holder);
        record.thing = structure;
        record.rotation = structure.Rotation;
        record.loweredAtTick = Find.TickManager.TicksGame;
        record.spawnedTick = structure.spawnedTick;

        if (structure is Building_Bed bed)
        {
            record.hasBedSettings = true;
            record.bedForOwnerType = bed.ForOwnerType;
            record.bedMedical = bed.Medical;
        }

        if (structure is IStoreSettingsParent storeSettingsParent &&
            storeSettingsParent.GetStoreSettings() is { } loweringSettings)
        {
            record.hasStoragePriority = true;
            record.storagePriority = loweringSettings.Priority;
        }

        if (structure is IStorageGroupMember groupMember && groupMember.Group != null)
        {
            record.storageGroup = groupMember.Group;
            record.storageGroupSettings = new StorageSettings();
            record.storageGroupSettings.CopyFrom(groupMember.Group.GetStoreSettings());
        }

        CaptureAssignments(structure, record);

        if (structure.TryGetComp<CompDeepDrill>() is { } drill)
        {
            record.hasDeepDrill = true;
            record.deepDrillProgress = DeepDrillProgressField(drill);
            record.deepDrillYieldPct = DeepDrillYieldPctField(drill);
        }

        return record;
    }

    internal static ULS_LoweredRecord CaptureLoose(Thing thing, IThingHolder holder)
    {
        ULS_LoweredRecord record = new ULS_LoweredRecord(holder);
        record.thing = thing;
        record.rotation = thing.Rotation;
        record.loweredAtTick = Find.TickManager.TicksGame;
        record.drafted = thing is Pawn { Drafted: true };
        record.onPlantGrower = thing is Plant { Spawned: true } &&
                               thing.Position.GetEdifice(thing.Map) is Building_PlantGrower;
        if (thing is Pawn pawn)
        {
            ULS_LoweredRest.Capture(record, pawn);
        }

        ULS_PlatformPawnPose.Capture(record, thing);
        DirtyRenderTree(thing);
        return record;
    }

    private static void DirtyRenderTree(Thing thing)
    {
        (thing as Pawn ?? (thing as Corpse)?.InnerPawn)?.Drawer.renderer.renderTree.SetDirty();
    }

    internal static bool RaiseOutLoose(Thing thing, ULS_LoweredRecord record, IntVec3 cell, Map map,
        bool originalCellOnly = false)
    {
        if (ULS_LoweredContents.KindOf(thing) == ULS_LoweredKind.OtherCollectible)
        {
            RaiseOutOtherCollectible(thing, record, cell, map);
            return true;
        }

        Rot4 rotation = record?.rotation ?? thing.Rotation;
        IntVec3 spawnCell = ULS_LoweredThingWorker.For(thing).SpawnCell(thing, cell, rotation);
        Predicate<IntVec3> fits = ULS_LandingConflict.IsVehicle(thing)
            ? at => VehicleFits(thing, map, at, rotation)
            : null;
        if (originalCellOnly)
        {
            if (thing is Pawn mover && !spawnCell.WalkableBy(map, mover) ||
                thing is Corpse && !map.pathing.Normal.pathGrid.Walkable(spawnCell) ||
                fits != null && !fits(spawnCell))
            {
                return false;
            }

            if (thing.def.category == ThingCategory.Item && thing.def.stackLimit <= 1 &&
                spawnCell.GetItemCount(map) >= spawnCell.GetMaxItemsAllowedInCell(map))
            {
                return false;
            }
        }

        ThingPlaceMode mode = originalCellOnly ? ThingPlaceMode.Direct : ThingPlaceMode.Near;
        if (!GenPlace.TryPlaceThing(thing, spawnCell, map, mode, out _, extraValidator: fits, rot: rotation))
        {
            return false;
        }

        if (thing.def.randomizeRotationOnSpawn && thing.Spawned && thing.Rotation != rotation)
        {
            thing.Rotation = rotation;
            map.mapDrawer.MapMeshDirty(thing.Position, MapMeshFlagDefOf.Things);
        }

        DirtyRenderTree(thing);

        if (record is { drafted: true } && thing is Pawn { drafter: not null, Downed: false } pawn)
        {
            pawn.drafter.Drafted = true;
        }

        if (record?.bed != null && (record.asleep || !record.awakeRestJob) && thing is Pawn sleeper)
        {
            TryTuckBack(sleeper, record, cell, map);
        }

        ULS_LoweredThreats.AfterRelease(thing);
        return true;
    }

    private static bool VehicleFits(Thing vehicle, Map map, IntVec3 at, Rot4 rotation)
    {
        foreach (IntVec3 cell in GenAdj.OccupiedRect(at, rotation, vehicle.def.size))
        {
            if (!cell.InBounds(map) || map.edificeGrid[cell] is { } building &&
                ULS_LandingConflict.Blocks(building.def, false, vehicle))
            {
                return false;
            }
        }

        return true;
    }

    private static void RaiseOutOtherCollectible(Thing thing, ULS_LoweredRecord record, IntVec3 cell, Map map)
    {
        if (ULS_LoweredElapsed.Settle(record, thing, Find.TickManager.TicksGame) || !cell.InBounds(map) ||
            ImpassableAt(cell, map))
        {
            ULS_LoweredDisposal.DestroyLowered(thing, map);
            return;
        }

        if (thing is Plant)
        {
            if (cell.GetPlant(map) != null ||
                record is { onPlantGrower: true } && cell.GetEdifice(map) is not Building_PlantGrower)
            {
                ULS_LoweredDisposal.DestroyLowered(thing, map);
                return;
            }

            GenSpawn.Spawn(thing, cell, map);
            return;
        }

        if (thing is Filth filth)
        {
            if (cell.GetFirstThing(map, thing.def) is Filth existing)
            {
                for (int i = 0; i < filth.thickness; i++)
                {
                    existing.ThickenFilth();
                }

                ULS_LoweredDisposal.DestroyLowered(thing, map);
                return;
            }

            if (!FilthMaker.TerrainAcceptsFilth(cell.GetTerrain(map), thing.def, FilthSourceFlags.None))
            {
                ULS_LoweredDisposal.DestroyLowered(thing, map);
                return;
            }
        }

        if (thing.def.category == ThingCategory.PsychicEmitter &&
            map.thingGrid.ThingsListAtFast(cell).Any(other => other.def.category == ThingCategory.PsychicEmitter))
        {
            ULS_LoweredDisposal.DestroyLowered(thing, map);
            return;
        }

        int fuelSpawnTick = thing is LiquidFuel loweredFuel ? ULS_LoweredElapsed.FuelSpawnTick(loweredFuel) : 0;
        SetGravshipTransport(thing, true);
        GenSpawn.Spawn(thing, cell, map);
        SetGravshipTransport(thing, false);
        if (thing is LiquidFuel spawnedFuel)
        {
            ULS_LoweredElapsed.FuelSpawnTick(spawnedFuel) = fuelSpawnTick;
        }
    }

    private static bool ImpassableAt(IntVec3 cell, Map map)
    {
        List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
        for (int i = 0; i < things.Count; i++)
        {
            if (things[i].def.passability == Traversability.Impassable)
            {
                return true;
            }
        }

        return false;
    }

    private static void TryTuckBack(Pawn pawn, ULS_LoweredRecord record, IntVec3 cell, Map map)
    {
        Building_Bed bed = record.bed;
        if (!bed.Spawned || bed.Map != map || !bed.OccupiedRect().Contains(cell))
        {
            return;
        }

        RestUtility.TuckIntoBed(bed, pawn, pawn, rescued: false);
        if (record.asleep && pawn.CurrentBed() == bed)
        {
            pawn.jobs.curDriver.asleep = true;
        }
    }

    internal static void RaiseOut(Thing structure, ULS_LoweredRecord record, IntVec3 anchor, Map map,
        Rot4 rotation, WipeMode wipeMode)
    {
        if (record == null)
        {
            SetGravshipTransport(structure, false);
            GenSpawn.Spawn(structure, anchor, map, rotation, wipeMode);
            RegisterRaisedAttachment(structure);
            return;
        }

        int elapsed = ULS_LoweredElapsed.LoweredDuration(record, Find.TickManager.TicksGame);

        SetGravshipTransport(structure, true);
        GenSpawn.Spawn(structure, anchor, map, rotation, wipeMode);

        if (structure is ThingWithComps thingWithComps)
        {
            foreach (CompGlower glower in thingWithComps.GetComps<CompGlower>())
            {
                glower.UpdateLit(map);
            }
        }

        SetGravshipTransport(structure, false);

        structure.spawnedTick = record.spawnedTick >= 0
            ? record.spawnedTick + elapsed
            : Find.TickManager.TicksGame;
        structure.despawnedTick = -1;

        ShiftAbsoluteTicks(structure, elapsed);

        if (record.hasBedSettings && structure is Building_Bed bed)
        {
            bed.ForOwnerType = record.bedForOwnerType;
            bed.Medical = record.bedMedical;
        }

        if (structure is ThingWithComps assignTarget)
        {
            RestoreAssignments(assignTarget.GetComp<CompAssignableToPawn>(), record.assignedPawns);
        }

        if (record.hasStoragePriority && structure is IStoreSettingsParent storeSettingsParent)
        {
            storeSettingsParent.GetStoreSettings().Priority = record.storagePriority;
        }

        if (structure is IStorageGroupMember groupMember)
        {
            RestoreStorageGroup(groupMember, record, map);
        }

        if (record.hasDeepDrill && structure is ThingWithComps drillTarget &&
            drillTarget.GetComp<CompDeepDrill>() is { } drill)
        {
            DeepDrillProgressField(drill) = record.deepDrillProgress;
            DeepDrillYieldPctField(drill) = record.deepDrillYieldPct;
        }

        RegisterRaisedAttachment(structure);
    }

    internal static void RaiseOutMinified(Thing structure, ULS_LoweredRecord record, IntVec3 near, Map map)
    {
        int elapsed = record == null ? 0 : ULS_LoweredElapsed.LoweredDuration(record, Find.TickManager.TicksGame);
        SetGravshipTransport(structure, false);
        structure.despawnedTick = Find.TickManager.TicksGame;
        ShiftAbsoluteTicks(structure, elapsed);

        if (record != null && structure is ThingWithComps withComps &&
            withComps.GetComp<CompAssignableToPawn>() is { } assignable)
        {
            List<Pawn> pending = UninstalledAssignedPawns(assignable);
            pending.Clear();
            pending.AddRange(record.assignedPawns);
        }

        MinifiedThing minified = structure.MakeMinified();
        if (minified == null)
        {
            ULS_LogText.Report("ULS_Log_Error_Loss_StructureTransit_MinifyFailed", map, structure.LabelCap, near);
            return;
        }

        if (!GenPlace.TryPlaceThing(minified, near, map, ThingPlaceMode.Near))
        {
            ULS_LogText.Report("ULS_Log_Error_Loss_StructureTransit_MinifiedNoSpace", map, near, minified.LabelCap);
        }
    }

    private static void CaptureAssignments(Thing structure, ULS_LoweredRecord record)
    {
        CompAssignableToPawn assignable = structure.TryGetComp<CompAssignableToPawn>();
        if (assignable == null)
        {
            return;
        }

        List<Pawn> assigned = new List<Pawn>(assignable.AssignedPawnsForReading);
        record.assignedPawns.AddRange(assigned);
        for (int i = 0; i < assigned.Count; i++)
        {
            assignable.TryUnassignPawn(assigned[i], sort: false, uninstall: false);
        }
    }

    private static void RestoreAssignments(CompAssignableToPawn assignable, List<Pawn> assignedPawns)
    {
        if (assignable == null)
        {
            return;
        }

        for (int i = 0; i < assignedPawns.Count; i++)
        {
            Pawn pawn = assignedPawns[i];
            if (pawn == null || pawn.Destroyed)
            {
                continue;
            }

            if (!assignable.CanAssignTo(pawn).Accepted)
            {
                continue;
            }

            if (assignable.AssignedAnything(pawn))
            {
                continue;
            }

            if (assignable.AssignedPawnsForReading.Count >= assignable.MaxAssignedPawnsCount)
            {
                continue;
            }

            assignable.TryAssignPawn(pawn);
        }
    }

    private static void RestoreStorageGroup(IStorageGroupMember member, ULS_LoweredRecord record, Map map)
    {
        if (record.storageGroup != null && record.storageGroup.Map == map &&
            record.storageGroup.MemberCount > 0)
        {
            member.SetStorageGroup(record.storageGroup);
            return;
        }

        if (record.storageGroupSettings != null)
        {
            member.StoreSettings.CopyFrom(record.storageGroupSettings);
        }
    }

    private static void ShiftAbsoluteTicks(Thing structure, int elapsed)
    {
        if (elapsed <= 0 || structure is not ThingWithComps thingWithComps)
        {
            return;
        }

        if (thingWithComps.GetComp<CompHibernatable>() is { } hibernatable)
        {
            ref int endStartupTick = ref EndStartupTickField(hibernatable);
            if (endStartupTick > 0)
            {
                endStartupTick += elapsed;
            }
        }

        if (structure is Building_GrowthVat vat &&
            vat.selectedEmbryo != null && vat.innerContainer.Contains(vat.selectedEmbryo))
        {
            ref int startTick = ref EnterableStartTickField(vat);
            if (startTick >= 0)
            {
                startTick += elapsed;
            }
        }

        if (thingWithComps.GetComp<CompLaunchable>() is { } launchable && launchable.lastLaunchTick > 0)
        {
            launchable.lastLaunchTick += elapsed;
        }

        if (structure is Building_GravEngine gravEngine && gravEngine.cooldownCompleteTick >= 0)
        {
            gravEngine.cooldownCompleteTick += elapsed;
        }

        if (thingWithComps.GetComp<CompCreatesInfestations>() is { } infestationSource)
        {
            ref int lastCreatedInfestationTick = ref LastInfestationTickField(infestationSource);
            if (lastCreatedInfestationTick >= 0)
            {
                lastCreatedInfestationTick += elapsed;
            }
        }

        if (thingWithComps.GetComp<CompShuttle>() is { shipParent: { curJob: ShipJob_WaitTime waitJob } })
        {
            ref int startTick = ref WaitJobStartTickField(waitJob);
            if (startTick >= 0)
            {
                startTick += elapsed;
            }
        }

        if (thingWithComps.GetComp<CompTransporter>() is { } transporter)
        {
            foreach (Thing contained in transporter.innerContainer)
            {
                if (contained is Pawn pawn && pawn.despawnedTick >= 0)
                {
                    pawn.despawnedTick += elapsed;
                }
            }
        }
    }
}
