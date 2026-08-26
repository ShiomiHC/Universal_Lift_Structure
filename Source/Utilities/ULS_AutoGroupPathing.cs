using System.Reflection;
using Verse.AI;

namespace Universal_Lift_Structure;

// 门模式 / 防卫模式共用格子几何与半开窗；格上有真门则全部 no-op
public static class ULS_AutoGroupPathing
{
    public const int HalfOpenPathCost = 45;

    public static float PassThroughThreshold01
    {
        get
        {
            UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
            int percent = settings != null
                ? settings.autoGroupPassThroughPercent
                : UniversalLiftStructureSettings.AutoGroupPassThroughPercentDefault;
            percent = Mathf.Clamp(percent,
                UniversalLiftStructureSettings.AutoGroupPassThroughPercentMin,
                UniversalLiftStructureSettings.AutoGroupPassThroughPercentMax);
            return 1f - percent / 100f;
        }
    }

    public static bool VanillaDoorOwnsCell(Map map, IntVec3 cell)
    {
        return map != null && cell.InBounds(map) && cell.GetDoor(map) != null;
    }

    public static bool DefWouldPartitionRooms(ThingDef def)
    {
        if (def == null)
        {
            return false;
        }

        if (def.IsDoor)
        {
            return true;
        }

        return def.passability == Traversability.Impassable && def.Fillage == FillCategory.Full;
    }

    public static bool TryGetAutoControllerAt(Map map, IntVec3 cell, out Building_WallController controller)
    {
        controller = null;
        if (map == null || !cell.InBounds(map) || !ULS_Utility.TryGetControllerAt(map, cell, out Building_WallController found))
        {
            return false;
        }

        if (!ULS_AutoGroupUtility.IsAutoController(found) || found.ControllerGroupId < 1)
        {
            return false;
        }

        controller = found;
        return true;
    }

    public static bool CellActsAsOpenDoorPortal(Map map, IntVec3 cell)
    {
        if (VanillaDoorOwnsCell(map, cell))
        {
            return false;
        }

        if (!TryGetAutoControllerAt(map, cell, out Building_WallController controller))
        {
            return false;
        }

        ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoComp == null)
        {
            return false;
        }

        if (controller.HasStored)
        {
            Thing stored = controller.StoredThing;
            if (stored?.def != null && stored.def.IsDoor)
            {
                Log.Warning("[ULS] 自动组容器里是门 Def，降下按门户区隔断；升起时格子交给原版门。");
            }

            return DefWouldPartitionRooms(stored?.def);
        }

        if (controller.InLiftProcess)
        {
            return PartitionSubjectWouldSplit(controller);
        }

        if (autoComp.IsDefenseMode(controller.ControllerGroupId))
        {
            return false;
        }

        if (controller.DoorModeBlockedByPower)
        {
            return false;
        }

        Building edifice = map.edificeGrid[cell];
        if (edifice == null || edifice.def == ULS_ThingDefOf.ULS_LiftBlocker || edifice.def.IsDoor)
        {
            return false;
        }

        return DefWouldPartitionRooms(edifice.def);
    }

    public static bool PathGridTreatsCellWalkable(Map map, IntVec3 cell)
    {
        if (VanillaDoorOwnsCell(map, cell))
        {
            return false;
        }

        if (!TryGetAutoControllerAt(map, cell, out Building_WallController controller))
        {
            return false;
        }

        if (controller.DoorModeBlockedByPower)
        {
            return false;
        }

        ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoComp == null || autoComp.IsDefenseMode(controller.ControllerGroupId))
        {
            return false;
        }

        if (controller.InLiftProcess)
        {
            return true;
        }

        if (controller.HasStored)
        {
            return false;
        }

        Building edifice = map.edificeGrid[cell];
        return edifice != null && DefWouldPartitionRooms(edifice.def);
    }

    public static bool AddsHalfOpenPathCost(Map map, IntVec3 cell)
    {
        if (!TryGetAutoControllerAt(map, cell, out Building_WallController controller))
        {
            return false;
        }

        ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoComp == null || autoComp.IsDefenseMode(controller.ControllerGroupId))
        {
            return false;
        }

        return controller.InLiftProcess && controller.IsHalfOpenPassable();
    }

    public static bool CellOccupiedLikeDoor(Map map, IntVec3 cell)
    {
        if (map == null || !cell.InBounds(map))
        {
            return false;
        }

        List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
        for (int i = 0; i < things.Count; i++)
        {
            Thing thing = things[i];
            if (thing.def.category == ThingCategory.Pawn ||
                thing.def.category == ThingCategory.Item ||
                thing is Corpse)
            {
                return true;
            }
        }

        return false;
    }

    // 占用口径须与 CellOccupiedLikeDoor 一致：pawn / 物品 / 尸体
    public static bool IsOccupancyRelevantThing(Thing thing)
    {
        if (thing?.def == null)
        {
            return false;
        }

        return thing.def.category == ThingCategory.Pawn ||
               thing.def.category == ThingCategory.Item ||
               thing is Corpse;
    }

    public static void NotifyWatchedCellThingChanged(Map map, IntVec3 cell)
    {
        if (map == null || !cell.InBounds(map))
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null || !groupComp.TryGetGroupIdAt(cell, out int groupId))
        {
            return;
        }

        groupComp.NotifyOccupancyChanged(groupId);

        ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoComp == null || autoComp.IsDefenseMode(groupId))
        {
            return;
        }

        autoComp.ForceProcessAutoGroup(groupId);
    }

    public static bool GroupOccupiedLikeDoor(Map map, List<IntVec3> groupCells)
    {
        if (map == null || groupCells == null)
        {
            return false;
        }

        for (int i = 0; i < groupCells.Count; i++)
        {
            if (CellOccupiedLikeDoor(map, groupCells[i]))
            {
                return true;
            }
        }

        return false;
    }

    // 反直觉：SetupMove 已 Consume 通道格，Position 仍在门外；保持开须认 nextCell / 剩余路径
    public static bool DoorModeMatchingPawnKeepsOpen(Map map, List<IntVec3> groupCells,
        ULS_AutoGroupType filter)
    {
        if (map == null || groupCells == null)
        {
            return false;
        }

        IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (pawn is not { Spawned: true })
            {
                continue;
            }

            if (!ULS_AutoGroupUtility.PawnMatchesGroupType(pawn, filter))
            {
                continue;
            }

            if (PawnKeepsDoorGroupOpen(pawn, groupCells))
            {
                return true;
            }
        }

        return false;
    }

    public static bool PawnMayTraversePortal(Map map, IntVec3 cell, Pawn pawn)
    {
        if (!TryGetAutoControllerAt(map, cell, out Building_WallController controller))
        {
            return true;
        }

        if (controller.HasStored && !controller.InLiftProcess)
        {
            return true;
        }

        ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoComp == null)
        {
            return true;
        }

        if (autoComp.IsDefenseMode(controller.ControllerGroupId))
        {
            return false;
        }

        if (controller.DoorModeBlockedByPower)
        {
            return false;
        }

        if (pawn == null)
        {
            return false;
        }

        return TryPawnMatchesControllerFilter(controller, autoComp, pawn);
    }

    public static bool DoorModeShouldNotBlockPawn(Thing thing, Pawn pawn)
    {
        if (thing == null || pawn is not { Spawned: true })
        {
            return false;
        }

        Map map = thing.Map;
        if (!TryGetAutoControllerAt(map, thing.Position, out Building_WallController controller))
        {
            return false;
        }

        ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoComp == null || autoComp.IsDefenseMode(controller.ControllerGroupId) ||
            controller.DoorModeBlockedByPower)
        {
            return false;
        }

        if (!TryPawnMatchesControllerFilter(controller, autoComp, pawn))
        {
            return false;
        }

        return thing.def == ULS_ThingDefOf.ULS_LiftBlocker || DefWouldPartitionRooms(thing.def);
    }

    public static bool TryGetEnterWaitTicks(Pawn pawn, IntVec3 cell, out int ticks)
    {
        ticks = 0;
        if (pawn is not { Spawned: true })
        {
            return false;
        }

        Map map = pawn.Map;
        if (!TryGetAutoControllerAt(map, cell, out Building_WallController controller))
        {
            return false;
        }

        ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoComp == null || autoComp.IsDefenseMode(controller.ControllerGroupId))
        {
            return false;
        }

        if (!controller.InLiftProcess || !TryPawnMatchesControllerFilter(controller, autoComp, pawn))
        {
            return false;
        }

        ticks = controller.TicksUntilHalfOpenPassable();
        return ticks > 0;
    }

    public static ushort PathFindCostFor(Building_WallController controller, Pawn pawn)
    {
        if (controller == null || !ULS_AutoGroupUtility.IsAutoController(controller))
        {
            return 0;
        }

        Map map = controller.Map;
        if (map == null || VanillaDoorOwnsCell(map, controller.Position))
        {
            return 0;
        }

        ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoComp == null)
        {
            return 0;
        }

        int groupId = controller.ControllerGroupId;
        if (autoComp.IsDefenseMode(groupId) && !controller.InLiftProcess && !controller.HasStored)
        {
            return 0;
        }

        if (pawn == null)
        {
            return ushort.MaxValue;
        }

        if (!TryPawnMatchesControllerFilter(controller, autoComp, pawn))
        {
            return ushort.MaxValue;
        }

        if (controller.DoorModeBlockedByPower && !controller.HasStored)
        {
            return ushort.MaxValue;
        }

        if (controller.IsHalfOpenPassable() || (controller.HasStored && !controller.InLiftProcess))
        {
            return 0;
        }

        if (controller.IsRaisingProcess)
        {
            return ushort.MaxValue;
        }

        if (controller.InLiftProcess)
        {
            return (ushort)Mathf.Clamp(controller.TicksUntilHalfOpenPassable(), 0, ushort.MaxValue - 1);
        }

        return 0;
    }

    private static readonly Type VehiclePathingSystemType =
        AccessTools.TypeByName("Vehicles.VehiclePathingSystem");
    private static readonly MethodInfo VehicleDirtyPathCostFor = ResolveVehicleDirtyPathCostFor();

    private static MethodInfo ResolveVehicleDirtyPathCostFor()
    {
        Type helper = AccessTools.TypeByName("Vehicles.PathingHelper");
        if (helper == null)
        {
            return null;
        }

        return AccessTools.Method(helper, "RecalculatePerceivedPathCostAtFor");
    }

    public static void DirtyPathingAt(Map map, IntVec3 cell)
    {
        if (map == null || !cell.InBounds(map))
        {
            return;
        }

        map.pathing.RecalculatePerceivedPathCostAt(cell);
        if (VehicleDirtyPathCostFor == null || VehiclePathingSystemType == null)
        {
            return;
        }

        object mapping = map.GetComponent(VehiclePathingSystemType);
        if (mapping == null)
        {
            return;
        }

        VehicleDirtyPathCostFor.Invoke(null, new object[] { mapping, cell });
    }

    public static void DirtyPathingForGroup(Map map, int groupId)
    {
        if (map == null || groupId < 1)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null || !groupComp.TryGetGroupControllerCells(groupId, out List<IntVec3> cells) ||
            cells == null)
        {
            return;
        }

        for (int i = 0; i < cells.Count; i++)
        {
            DirtyPathingAt(map, cells[i]);
        }
    }

    public static void NotifyPawnSetupMove(Pawn pawn, IntVec3 nextCell, PawnPath path)
    {
        if (pawn is not { Spawned: true })
        {
            return;
        }

        // 须先 keep-open 再占用 ForceProcess
        MaybeLowerDoorModeAt(pawn, pawn.Map, nextCell, 0);
        MaybeRaiseDefenseAt(pawn, pawn.Map, nextCell, 0);
        NotifyPawnPathCells(pawn, path);
        NotifyWatchedCellThingChanged(pawn.Map, pawn.Position);
        NotifyWatchedCellThingChanged(pawn.Map, nextCell);
    }

    // VehiclePath 非 PawnPath；只 Peek Found 的 curPath
    public static void NotifyVehicleSetupMove(Pawn vehicle, IntVec3 nextCell, object vehiclePath)
    {
        if (vehicle is not { Spawned: true })
        {
            return;
        }

        MaybeLowerDoorModeAt(vehicle, vehicle.Map, nextCell, 0);
        MaybeRaiseDefenseAt(vehicle, vehicle.Map, nextCell, 0);
        NotifyVehiclePathCells(vehicle, vehiclePath);
        NotifyWatchedCellThingChanged(vehicle.Map, vehicle.Position);
        NotifyWatchedCellThingChanged(vehicle.Map, nextCell);
    }

    public static void NotifyPawnPathCells(Pawn pawn, PawnPath path)
    {
        if (pawn is not { Spawned: true } || path == null || !path.Found)
        {
            return;
        }

        Map map = pawn.Map;
        int nodesLeft = path.NodesLeftCount;
        if (nodesLeft <= 0)
        {
            return;
        }

        int ticks = 0;
        int moveCardinal = Mathf.RoundToInt(pawn.TicksPerMoveCardinal);
        int moveDiagonal = Mathf.RoundToInt(pawn.TicksPerMoveDiagonal);
        IntVec3 prev = pawn.Position;
        for (int i = 0; i < nodesLeft; i++)
        {
            IntVec3 cell = path.Peek(i);
            MaybeLowerDoorModeAt(pawn, map, cell, ticks);
            MaybeRaiseDefenseAt(pawn, map, cell, ticks);
            bool diagonal = prev.x != cell.x && prev.z != cell.z;
            ticks += diagonal ? moveDiagonal : moveCardinal;
            prev = cell;
        }
    }

    private static void NotifyVehiclePathCells(Pawn pawn, object vehiclePath)
    {
        if (pawn is not { Spawned: true } ||
            !TryGetFoundVehiclePathNodesLeft(vehiclePath, out int nodesLeft))
        {
            return;
        }

        Map map = pawn.Map;
        int ticks = 0;
        int moveCardinal = Mathf.RoundToInt(pawn.TicksPerMoveCardinal);
        int moveDiagonal = Mathf.RoundToInt(pawn.TicksPerMoveDiagonal);
        IntVec3 prev = pawn.Position;
        for (int i = 0; i < nodesLeft; i++)
        {
            IntVec3 cell = PeekVehiclePath(vehiclePath, i);
            MaybeLowerDoorModeAt(pawn, map, cell, ticks);
            MaybeRaiseDefenseAt(pawn, map, cell, ticks);
            bool diagonal = prev.x != cell.x && prev.z != cell.z;
            ticks += diagonal ? moveDiagonal : moveCardinal;
            prev = cell;
        }
    }

    private static bool PartitionSubjectWouldSplit(Building_WallController controller)
    {
        if (controller.HasStored)
        {
            return DefWouldPartitionRooms(controller.StoredThing?.def);
        }

        Map map = controller.Map;
        if (map == null)
        {
            return false;
        }

        Building edifice = map.edificeGrid[controller.Position];
        if (edifice != null && edifice.def != ULS_ThingDefOf.ULS_LiftBlocker)
        {
            return DefWouldPartitionRooms(edifice.def);
        }

        return false;
    }

    private static void MaybeLowerDoorModeAt(Pawn pawn, Map map, IntVec3 cell, int ticksUntilCell)
    {
        if (!TryGetAutoControllerAt(map, cell, out Building_WallController controller))
        {
            return;
        }

        ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoComp == null || autoComp.IsDefenseMode(controller.ControllerGroupId))
        {
            return;
        }

        if (!TryPawnMatchesControllerFilter(controller, autoComp, pawn))
        {
            return;
        }

        // 已收纳：不受 liftTicks 时间窗
        if (controller.HasStored || controller.InLiftProcess)
        {
            autoComp.NotifyDoorModePawnApproaching(controller.ControllerGroupId, controller, cell);
            return;
        }

        int liftTicks = controller.EstimateLiftTicksForCurrentEdifice();
        if (ticksUntilCell > liftTicks)
        {
            return;
        }

        autoComp.NotifyDoorModePawnApproaching(controller.ControllerGroupId, controller, cell);
    }

    // 防卫模式：赶不上关闸则不写预期
    private static void MaybeRaiseDefenseAt(Pawn pawn, Map map, IntVec3 cell, int ticksUntilCell)
    {
        if (!TryGetAutoControllerAt(map, cell, out Building_WallController controller))
        {
            return;
        }

        ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoComp == null || !autoComp.IsDefenseMode(controller.ControllerGroupId))
        {
            return;
        }

        if (!controller.HasStored || controller.InLiftProcess)
        {
            return;
        }

        if (!TryPawnMatchesControllerFilter(controller, autoComp, pawn))
        {
            return;
        }

        int liftTicks = controller.EstimateLiftTicksForCurrentEdifice();
        if (ticksUntilCell > liftTicks)
        {
            return;
        }

        autoComp.NotifyDefensePathHit(controller.ControllerGroupId);
    }

    private static bool PawnKeepsDoorGroupOpen(Pawn pawn, List<IntVec3> groupCells)
    {
        if (CellsContain(groupCells, pawn.Position))
        {
            return true;
        }

        Pawn_PathFollower pather = pawn.pather;
        if (pather != null && pather.Moving)
        {
            if (CellsContain(groupCells, pather.nextCell))
            {
                return true;
            }

            if (PathContainsGroupCell(GetPawnCurPath(pather), groupCells))
            {
                return true;
            }
        }

        return VehicleKeepsDoorGroupOpen(pawn, groupCells);
    }

    private static bool CellsContain(List<IntVec3> cells, IntVec3 cell)
    {
        for (int i = 0; i < cells.Count; i++)
        {
            if (cells[i] == cell)
            {
                return true;
            }
        }

        return false;
    }

    private static readonly FieldInfo PawnCurPathField =
        AccessTools.Field(typeof(Pawn_PathFollower), "curPath");

    private static PawnPath GetPawnCurPath(Pawn_PathFollower pather)
    {
        if (pather == null || PawnCurPathField == null)
        {
            return null;
        }

        return PawnCurPathField.GetValue(pather) as PawnPath;
    }

    private static bool PathContainsGroupCell(PawnPath path, List<IntVec3> groupCells)
    {
        if (path == null || !path.Found)
        {
            return false;
        }

        int nodesLeft = path.NodesLeftCount;
        for (int i = 0; i < nodesLeft; i++)
        {
            if (CellsContain(groupCells, path.Peek(i)))
            {
                return true;
            }
        }

        return false;
    }

    private static readonly Type VehiclePawnType = AccessTools.TypeByName("Vehicles.VehiclePawn");
    private static readonly FieldInfo VehiclePatherField = VehiclePawnType == null
        ? null
        : AccessTools.Field(VehiclePawnType, "vehiclePather");
    private static readonly Type VehiclePatherType = AccessTools.TypeByName("Vehicles.VehiclePathFollower");
    private static readonly FieldInfo VehicleNextCellField = VehiclePatherType == null
        ? null
        : AccessTools.Field(VehiclePatherType, "nextCell");
    private static readonly FieldInfo VehicleCurPathField = VehiclePatherType == null
        ? null
        : AccessTools.Field(VehiclePatherType, "curPath");
    private static readonly PropertyInfo VehicleMovingProp = VehiclePatherType == null
        ? null
        : AccessTools.Property(VehiclePatherType, "Moving");
    private static readonly Type VehiclePathType = AccessTools.TypeByName("Vehicles.VehiclePath");
    private static readonly PropertyInfo VehiclePathFoundProp = VehiclePathType == null
        ? null
        : AccessTools.Property(VehiclePathType, "Found");
    private static readonly PropertyInfo VehiclePathNodesLeftProp = VehiclePathType == null
        ? null
        : AccessTools.Property(VehiclePathType, "NodesLeft");
    private static readonly MethodInfo VehiclePathPeek = VehiclePathType == null
        ? null
        : AccessTools.Method(VehiclePathType, "Peek", new[] { typeof(int) });

    // 反直觉：勿要求 Moving；须 Peek Found 的 curPath
    private static bool VehicleKeepsDoorGroupOpen(Pawn pawn, List<IntVec3> groupCells)
    {
        if (VehiclePawnType == null || VehiclePatherField == null || VehicleNextCellField == null ||
            !VehiclePawnType.IsInstanceOfType(pawn))
        {
            return false;
        }

        object vehiclePather = VehiclePatherField.GetValue(pawn);
        if (vehiclePather == null)
        {
            return false;
        }

        if (VehicleMovingProp != null && VehicleMovingProp.GetValue(vehiclePather) is true)
        {
            IntVec3 nextCell = (IntVec3)VehicleNextCellField.GetValue(vehiclePather);
            if (CellsContain(groupCells, nextCell))
            {
                return true;
            }
        }

        if (VehicleCurPathField == null)
        {
            return false;
        }

        return VehiclePathContainsGroupCell(VehicleCurPathField.GetValue(vehiclePather), groupCells);
    }

    private static bool TryGetFoundVehiclePathNodesLeft(object vehiclePath, out int nodesLeft)
    {
        nodesLeft = 0;
        if (vehiclePath == null || VehiclePathFoundProp == null || VehiclePathNodesLeftProp == null ||
            VehiclePathPeek == null)
        {
            return false;
        }

        if (VehiclePathFoundProp.GetValue(vehiclePath) is not true)
        {
            return false;
        }

        nodesLeft = (int)VehiclePathNodesLeftProp.GetValue(vehiclePath);
        return nodesLeft > 0;
    }

    private static IntVec3 PeekVehiclePath(object vehiclePath, int index)
    {
        return (IntVec3)VehiclePathPeek.Invoke(vehiclePath, new object[] { index });
    }

    private static bool VehiclePathContainsGroupCell(object vehiclePath, List<IntVec3> groupCells)
    {
        if (!TryGetFoundVehiclePathNodesLeft(vehiclePath, out int nodesLeft))
        {
            return false;
        }

        for (int i = 0; i < nodesLeft; i++)
        {
            if (CellsContain(groupCells, PeekVehiclePath(vehiclePath, i)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryPawnMatchesControllerFilter(Building_WallController controller,
        ULS_AutoGroupMapComponent autoComp, Pawn pawn)
    {
        ULS_AutoGroupMarker marker = controller.GetComp<ULS_AutoGroupMarker>();
        if (marker == null)
        {
            return false;
        }

        ULS_AutoGroupType filter;
        if (!autoComp.TryGetGroupFilterType(controller.ControllerGroupId, out filter))
        {
            filter = marker.Props.autoGroupType;
        }

        return ULS_AutoGroupUtility.PawnMatchesGroupType(pawn, filter);
    }
}
