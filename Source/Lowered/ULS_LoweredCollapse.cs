namespace Universal_Lift_Structure;

internal static class ULS_LoweredCollapse
{
    private static readonly IntRange ThinRoofCrushDamageRange =
        (IntRange)AccessTools.Field(typeof(RoofCollapserImmediate), "ThinRoofCrushDamageRange").GetValue(null);

    private sealed class Entry
    {
        internal ULS_LoweredRecord record;
        internal Thing thing;
        internal Thing_ULS_ControllerContainer container;
        internal IntVec3 anchor;
        internal Rot4 rotation;
    }

    internal static void Run(ULS_LinkedRange range, Building_LiftController origin)
    {
        Map map = origin.Map;
        bool trigger = false;
        for (int i = 0; i < range.controllers.Count && !trigger; i++)
        {
            Building_LiftController member = range.controllers[i];
            trigger = member.InLiftProcess || member.RestPosition == ULS_RestPosition.Lowered || member.HasAnyLoweredAllTrays;
        }

        if (!trigger)
        {
            return;
        }

        bool water = Comp_ULS_ControllerDeck.IsWaterVariant(origin);
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();

        CollectOnMapPlatform(range, map, groupComp);
        List<Entry> entries = Gather(range, map);

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].record.stowedTray < 0 && ULS_LoweredContents.IsEdificeThing(entries[i].thing) &&
                ULS_Utility.TryGetControllerAt(map, entries[i].anchor, out Building_LiftController anchorController))
            {
                groupComp?.LiftDriver.DetachHolderFromRun(anchorController);
            }
        }

        for (int i = 0; i < entries.Count; i++)
        {
            Entry entry = entries[i];
            if (ULS_LoweredContents.KindOf(entry.thing) != ULS_LoweredKind.Pawn)
            {
                continue;
            }

            Pawn pawn = (Pawn)entry.thing;
            Extract(entry);
            if (!ULS_StructureTransit.RaiseOutLoose(pawn, entry.record, entry.anchor, map))
            {
                ULS_LogText.Report("ULS_Log_Error_Loss_LoweredCollapse_PawnNoSpace", entry.anchor, pawn.LabelShort);
                ULS_LoweredDisposal.DestroyLowered(pawn, map);
                continue;
            }

            DamagePawn(pawn);
        }

        Dictionary<IntVec3, Building_ULS_ControllerRuin> smallRuins = new();
        for (int i = 0; i < entries.Count; i++)
        {
            Entry entry = entries[i];
            if (ULS_LoweredContents.KindOf(entry.thing) == ULS_LoweredKind.Pawn)
            {
                continue;
            }

            bool dead = ApplyCollapseDamage(entry.thing);
            Settle(entry, dead, water || OverBridgeableDeck(entry, map), map, smallRuins);
        }
    }

    private static void CollectOnMapPlatform(ULS_LinkedRange range, Map map, ULS_ControllerGroupMapComponent groupComp)
    {
        List<Building_LiftController> platformMembers = new List<Building_LiftController>();
        HashSet<Building> runEdifices = new HashSet<Building>();
        List<Building> detached = new List<Building>();
        for (int i = 0; i < range.controllers.Count; i++)
        {
            Building_LiftController member = range.controllers[i];
            ULS_GroupLiftRun run = member.AttachedLiftRun;
            if (run == null)
            {
                continue;
            }

            platformMembers.Add(member);
            Building_LiftController holder = member;
            if (run.direction == ULS_LiftDirection.Raising && member.CoveringEdifice() is { } covering &&
                run.OnMap(covering) && ULS_Utility.TryGetControllerAt(map, covering.Position, out var anchor))
            {
                holder = anchor;
            }

            if (groupComp != null && groupComp.LiftDriver.DetachStructureForDestroy(holder, out Building structure))
            {
                runEdifices.Add(structure);
                detached.Add(structure);
            }
        }

        if (platformMembers.Count == 0)
        {
            return;
        }

        List<Thing> contents = new List<Thing>();
        ULS_LoweredContents.CollectRunContents(map, platformMembers, runEdifices, contents);
        Thing_ULS_ControllerContainer batch = Thing_ULS_ControllerContainer.Create();
        using Thing_ULS_ControllerContainer.HoldOpenScope batchScope = batch.HoldOpen();
        for (int i = 0; i < contents.Count; i++)
        {
            Thing content = contents[i];
            if (content.Destroyed || !content.Spawned ||
                !ULS_Utility.TryGetControllerAt(map, content.Position, out Building_LiftController holder) ||
                holder.AttachedLiftRun is not { } run || !run.owner.CoverDrop.OnExposedPlatform(content, run))
            {
                continue;
            }

            if (!holder.LowerInThing(content, batch, IntVec3.Invalid, out _) && content.Spawned)
            {
                ULS_LogText.Report("ULS_Log_Warning_Gameplay_LoweredCollapse_OnMapContentNotLowered", content.LabelCap, content.Position);
            }
        }

        using var fireCells = new PooledList<IntVec3>(out var exposed);
        foreach (Building_LiftController member in platformMembers)
        {
            if (member.AttachedLiftRun is { } run && run.CellExposed(member.Position, Find.TickManager.TicksGame))
            {
                exposed.Add(member.Position);
            }
        }

        ULS_LoweredContents.DestroyLooseFiresAt(map, exposed);

        for (int i = 0; i < detached.Count; i++)
        {
            if (detached[i] is { Destroyed: false, Spawned: true })
            {
                Building_LiftController.DestroyOnMapStructure(map, detached[i]);
            }
        }
    }

    private static List<Entry> Gather(ULS_LinkedRange range, Map map)
    {
        List<Entry> entries = new List<Entry>();

        List<ULS_LoweredRecord> anchored = new List<ULS_LoweredRecord>();
        for (int i = 0; i < range.controllers.Count; i++)
        {
            ULS_ControllerContainers.RecordsAnchoredAt(map, range.controllers[i].Position, ULS_TrayScope.All, anchored);
        }

        for (int i = 0; i < anchored.Count; i++)
        {
            ULS_LoweredRecord record = anchored[i];
            if (record.thing == null)
            {
                continue;
            }

            entries.Add(new Entry
            {
                record = record,
                thing = record.thing,
                container = ULS_ControllerContainers.ContainerOf(record),
                anchor = ULS_LoweredPlacement.Anchor(record),
                rotation = ULS_LoweredPlacement.Rotation(record)
            });
        }

        return entries;
    }

    private static void Extract(Entry entry)
    {
        entry.container.Release(entry.record);
    }

    private static float RollDamage(Thing thing)
    {
        float amount = ThinRoofCrushDamageRange.RandomInRange;
        if (thing.def.building != null)
        {
            amount *= thing.def.building.roofCollapseDamageMultiplier;
        }

        return GenMath.RoundRandom(amount);
    }

    private static void DamagePawn(Pawn pawn)
    {
        BattleLogEntry_DamageTaken battleLog = new BattleLogEntry_DamageTaken(pawn, RulePackDefOf.DamageEvent_Ceiling);
        Find.BattleLog.Add(battleLog);
        DamageInfo dinfo = new DamageInfo(DamageDefOf.Crush, RollDamage(pawn), 0f, -1f, null, null, null,
            DamageInfo.SourceCategory.Collapse);
        dinfo.SetBodyRegion(BodyPartHeight.Top, BodyPartDepth.Outside);
        pawn.TakeDamage(dinfo).AssociateWithLog(battleLog);
    }

    private static bool ApplyCollapseDamage(Thing thing)
    {
        if (!thing.def.useHitPoints || thing.MaxHitPoints <= 0)
        {
            return false;
        }

        thing.HitPoints = Math.Max(0, thing.HitPoints - (int)RollDamage(thing));
        return thing.HitPoints <= 0;
    }

    private static bool OverBridgeableDeck(Entry entry, Map map)
    {
        foreach (IntVec3 cell in ULS_LoweredPlacement.FootprintAt(entry.thing, entry.anchor, entry.rotation))
        {
            if (cell.InBounds(map) && map.terrainGrid.FoundationAt(cell) == ULS_TerrainDefOf.ULS_LiftBase &&
                map.terrainGrid.TopTerrainAt(cell).affordances.Contains(TerrainAffordanceDefOf.Bridgeable))
            {
                return true;
            }
        }

        return false;
    }

    private static void Settle(Entry entry, bool dead, bool noRuin, Map map,
        Dictionary<IntVec3, Building_ULS_ControllerRuin> smallRuins)
    {
        Thing thing = entry.thing;
        ULS_LoweredRecord record = entry.record;
        bool structure = ULS_LoweredContents.IsStructure(thing);
        bool multiCell = entry.container != null && ULS_LoweredContents.IsMultiCell(thing.def);

        if (ULS_LoweredContents.KindOf(thing) == ULS_LoweredKind.OtherCollectible)
        {
            Extract(entry);
            ULS_LoweredDisposal.DestroyLowered(thing, map);
            return;
        }

        if (!dead && !noRuin)
        {
            Building_ULS_ControllerRuin ruin;
            if (multiCell)
            {
                bool rotatable = ULS_RuinDefs.EffectiveRotatable(thing.def);
                ruin = SpawnRuin(ULS_RuinDefs.GetOrCreateRuin(thing.def.size, rotatable),
                    entry.anchor, rotatable ? entry.rotation : Rot4.North, map);
            }
            else
            {
                ruin = SmallRuinAt(entry.anchor, map, smallRuins);
            }

            Extract(entry);
            thing.Position = entry.anchor;
            if (!ruin.Accept(thing, record))
            {
                ULS_LogText.Report("ULS_Log_Error_Loss_LoweredCollapse_RuinTransferFailed", thing.LabelCap);
                ULS_LoweredDisposal.DisposeThing(thing, record, map, entry.anchor, entry.rotation,
                    ULS_LoweredDisposition.RefundInPlace);
            }

            return;
        }

        Extract(entry);
        if (noRuin || !dead)
        {
            if (!structure && dead)
            {
                ULS_LoweredDisposal.DestroyLowered(thing, map, DestroyMode.KillFinalize);
                return;
            }

            ULS_LoweredDisposal.DisposeThing(thing, record, map, entry.anchor, entry.rotation,
                ULS_LoweredDisposition.RefundInPlace);
            return;
        }

        if (!structure)
        {
            ULS_LoweredDisposal.DestroyLowered(thing, map, DestroyMode.KillFinalize);
            return;
        }

        List<Thing> leavings = new List<Thing>();
        ULS_LoweredDisposal.DestroyUnspawnedKilled(thing, map, entry.anchor, entry.rotation, leavings);
        if (leavings.Count == 0)
        {
            return;
        }

        Building_ULS_ControllerRuin leavingsRuin = SmallRuinAt(entry.anchor, map, smallRuins);
        for (int i = 0; i < leavings.Count; i++)
        {
            Thing leaving = leavings[i];
            if (leaving.Destroyed || !leaving.Spawned)
            {
                continue;
            }

            ULS_LoweredRecord leavingRecord = ULS_StructureTransit.CaptureLoose(leaving, leavingsRuin);
            leaving.DeSpawn();
            leaving.Position = entry.anchor;
            if (!leavingsRuin.Accept(leaving, leavingRecord))
            {
                ULS_StructureTransit.RaiseOutLoose(leaving, leavingRecord, entry.anchor, map);
            }
        }
    }

    private static Building_ULS_ControllerRuin SmallRuinAt(IntVec3 cell, Map map,
        Dictionary<IntVec3, Building_ULS_ControllerRuin> smallRuins)
    {
        if (!smallRuins.TryGetValue(cell, out Building_ULS_ControllerRuin ruin))
        {
            ruin = SpawnRuin(ULS_RuinDefs.FixedRuinDef, cell, Rot4.North, map);
            smallRuins[cell] = ruin;
        }

        return ruin;
    }

    private static Building_ULS_ControllerRuin SpawnRuin(ThingDef ruinDef, IntVec3 cell, Rot4 rotation, Map map)
    {
        Building_ULS_ControllerRuin ruin = (Building_ULS_ControllerRuin)ThingMaker.MakeThing(ruinDef);
        ruin.SetFactionDirect(Faction.OfPlayer);
        GenSpawn.Spawn(ruin, cell, map, rotation);
        return ruin;
    }
}
