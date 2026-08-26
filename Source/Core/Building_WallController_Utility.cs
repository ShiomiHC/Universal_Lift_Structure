namespace Universal_Lift_Structure;

public partial class Building_WallController
{
    private static void MessageReject(string key, LookTargets lookTargets, params NamedArgument[] args)
    {
        if (MessagesRepeatAvoider.MessageShowAllowed(key, 1f))
        {
            Messages.Message(
                key.Translate(args),
                lookTargets,
                MessageTypeDefOf.RejectInput,
                historical: false);
        }
    }


    private static void MessageNeutral(string key, LookTargets lookTargets, params NamedArgument[] args)
    {
        if (MessagesRepeatAvoider.MessageShowAllowed(key, 1f))
        {
            Messages.Message(
                key.Translate(args),
                lookTargets,
                MessageTypeDefOf.NeutralEvent,
                historical: false);
        }
    }


    private bool IsBlockedForRaise(Map map, IntVec3 spawnCell, Thing storedThing)
    {
        foreach (IntVec3 cell in GenAdj.OccupiedRect(spawnCell, storedRotation, storedThing.def.size))
        {
            if (!cell.InBounds(map))
            {
                return true;
            }


            Building edifice = map.edificeGrid[cell];
            if (edifice != null && edifice.def != ULS_ThingDefOf.ULS_LiftBlocker)
            {
                return true;
            }

            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            foreach (var thing in things)
            {
                if (thing == this ||
                    thing == storedThing ||
                    thing.def == ULS_ThingDefOf.ULS_LiftBlocker ||
                    IsWallControllerThing(thing))
                {
                    continue;
                }


                if (thing is Pawn ||
                    thing is Frame ||
                    thing is Blueprint ||
                    (thing.def.category == ThingCategory.Building &&
                     (thing.def.building == null || thing.def.building.isEdifice)))
                {
                    return true;
                }
            }
        }

        return false;
    }


    // 升起检测时忽略控制器本身及其框架/蓝图
    private bool IsWallControllerThing(Thing thing)
    {
        if (thing == null)
        {
            return false;
        }

        if (thing is Building_WallController)
        {
            return true;
        }

        ThingDef defInstance = thing.def;
        if (defInstance == null)
        {
            return false;
        }

        if (defInstance == ULS_ThingDefOf.ULS_WallController)
        {
            return true;
        }

        return defInstance.entityDefToBuild == ULS_ThingDefOf.ULS_WallController;
    }


    // 控制器被销毁时清算 stored 建筑：走 Deconstruct 路径返还少量材料。
    // 选择 Deconstruct 而非 KillFinalize：vanilla 墙类 leaveResourcesWhenKilled=false，
    // 走击杀路径将不返还任何材料；Deconstruct 按 def.resourcesFractionWhenDeconstructed
    // （默认 0.5）返还成本列表，符合"控制器损毁 → 内部建筑跟随拆除"的语义。
    // 注：storedThing 处于 unspawned 状态，Thing.Destroy 不会触发 DeSpawn → 不会自动产生 leavings；
    //     必须先手动调用 GenLeaving.DoLeavingsFor 落地资源，再 Destroy 弃置实体。
    internal void DestroyStored(Map map)
    {
        if (!HasStored)
        {
            return;
        }

        Thing storedThing = StoredThing;
        if (storedThing == null)
        {
            storedCell = IntVec3.Invalid;
            storedThingMarketValueIgnoreHp = 0f;
            return;
        }

        innerContainer.Remove(storedThing);
        storedThingMarketValueIgnoreHp = 0f;

        if (storedThing.Destroyed)
        {
            storedCell = IntVec3.Invalid;
            return;
        }

        IntVec3 position = storedCell.IsValid ? storedCell : Position;
        storedThing.Position = position;
        storedThing.Rotation = storedRotation;

        if (map != null)
        {
            GenLeaving.DoLeavingsFor(storedThing, map, DestroyMode.Deconstruct);
        }

        storedThing.Destroy();

        storedCell = IntVec3.Invalid;
    }


    internal bool IsStoredFootprintFullySupported(Map map)
    {
        if (map == null || !HasStored)
        {
            return true;
        }

        Thing stored = StoredThing;
        if (stored?.def == null)
        {
            return true;
        }

        foreach (IntVec3 cell in GetStoredFootprintRect())
        {
            if (!cell.InBounds(map) || !ULS_Utility.TryGetControllerAt(map, cell, out _))
            {
                return false;
            }
        }

        return true;
    }


    internal CellRect GetStoredFootprintRect()
    {
        Thing stored = StoredThing;
        if (stored?.def == null)
        {
            return CellRect.Empty;
        }

        IntVec3 origin = storedCell.IsValid ? storedCell : Position;
        return GenAdj.OccupiedRect(origin, storedRotation, stored.def.size);
    }


    internal void TransferStoredOwnershipTo(Building_WallController dest)
    {
        if (dest == null || dest == this || !HasStored)
        {
            return;
        }

        dest.innerContainer ??= new ThingOwner<Thing>(dest, oneStackOnly: true);
        Thing stored = StoredThing;
        innerContainer.Remove(stored);
        dest.innerContainer.TryAdd(stored);

        dest.storedRotation = storedRotation;
        dest.storedCell = storedCell;
        dest.storedThingMarketValueIgnoreHp = storedThingMarketValueIgnoreHp;
        dest.storedLinkMaskCells = storedLinkMaskCells;
        dest.storedLinkMaskValues = storedLinkMaskValues;

        storedThingMarketValueIgnoreHp = 0f;
        storedCell = IntVec3.Invalid;
        storedLinkMaskCells = new List<IntVec3>();
        storedLinkMaskValues = new List<byte>();
        dest.InvalidateGizmoCache();
        InvalidateGizmoCache();
    }


    internal void ApplyStoredSupportLoss(Map map)
    {
        if (map == null || !MultiCellGroupRootCell.IsValid)
        {
            DestroyStored(map);
            return;
        }

        ULS_MultiCellGroupMapComponent multiCellComp = map.GetComponent<ULS_MultiCellGroupMapComponent>();
        if (multiCellComp == null ||
            !multiCellComp.TryGetGroup(MultiCellGroupRootCell, out ULS_MultiCellGroupRecord record) ||
            record == null)
        {
            DestroyStored(map);
            return;
        }

        Building_WallController storedHolder = null;
        if (ULS_Utility.TryGetControllerAt(map, record.masterControllerCell, out Building_WallController master) &&
            master.HasStored)
        {
            storedHolder = master;
        }
        else if (record.memberControllerCells != null)
        {
            foreach (IntVec3 cell in record.memberControllerCells)
            {
                if (ULS_Utility.TryGetControllerAt(map, cell, out Building_WallController member) &&
                    member.HasStored)
                {
                    storedHolder = member;
                    break;
                }
            }
        }

        if (storedHolder == null || storedHolder.StoredThing == null)
        {
            multiCellComp.RemoveDestroyedMemberCell(this);
            return;
        }

        CellRect footprint = storedHolder.GetStoredFootprintRect();
        int footprintCells = footprint.Area;
        int remaining = 0;
        Building_WallController newMaster = null;
        foreach (IntVec3 cell in footprint)
        {
            if (!cell.InBounds(map) ||
                !ULS_Utility.TryGetControllerAt(map, cell, out Building_WallController live) ||
                live == this ||
                live.Destroyed)
            {
                continue;
            }

            remaining++;
            if (newMaster == null || CompareControllerCell(live.Position, newMaster.Position) < 0)
            {
                newMaster = live;
            }
        }

        if (remaining <= 0 || footprintCells <= 1)
        {
            storedHolder.DestroyStored(map);
            multiCellComp.RemoveGroup(record.rootCell);
            return;
        }

        if (this == storedHolder)
        {
            storedHolder.TransferStoredOwnershipTo(newMaster);
            storedHolder = newMaster;
            multiCellComp.MigrateMaster(record, newMaster);
        }

        Thing stored = storedHolder.StoredThing;
        int damage = Mathf.Max(1, Mathf.RoundToInt(stored.MaxHitPoints * 1 / (float)footprintCells));
        int newHp = stored.HitPoints - damage;
        if (newHp <= 0)
        {
            storedHolder.DestroyStored(map);
            multiCellComp.RemoveGroup(record.rootCell);
            return;
        }

        stored.HitPoints = newHp;
        multiCellComp.RemoveDestroyedMemberCell(this);
        foreach (IntVec3 cell in footprint)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_WallController live) && live != this)
            {
                live.InvalidateGizmoCache();
            }
        }
    }


    private static int CompareControllerCell(IntVec3 a, IntVec3 b)
    {
        int cmpZ = a.z.CompareTo(b.z);
        return cmpZ != 0 ? cmpZ : a.x.CompareTo(b.x);
    }


    private static int GetGroupMaxSize()
    {
        int maxSize = UniversalLiftStructureMod.Settings?.groupMaxSize ?? 20;
        if (maxSize < 1)
        {
            return 20;
        }

        return maxSize;
    }
}