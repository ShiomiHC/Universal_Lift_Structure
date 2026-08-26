namespace Universal_Lift_Structure;

public class ULS_MultiCellGroupMapComponent : MapComponent
{
    internal List<ULS_MultiCellGroupRecord> groupRecords = new();

    // 飞船转移后组员可能尚未生成，重建必须延到下一 Tick
    private HashSet<Building_WallController> pendingRebuildControllers = new HashSet<Building_WallController>();

    public void RegisterPendingRebuild(Building_WallController controller)
    {
        if (controller != null)
        {
            pendingRebuildControllers.Add(controller);
        }
    }

    // rootCell → GroupRecord 索引（不序列化，加载后重建）
    private readonly Dictionary<IntVec3, ULS_MultiCellGroupRecord> groupByRootCell = new();

    public ULS_MultiCellGroupMapComponent(Map map) : base(map)
    {
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref groupRecords, "ulsMultiCellGroups", LookMode.Deep);

        if (Scribe.mode is LoadSaveMode.PostLoadInit)
        {
            RebuildIndex();
        }
    }

    private void RebuildIndex()
    {
        groupByRootCell.Clear();
        groupRecords ??= new();

        foreach (var record in groupRecords)
        {
            if (record is null || !record.rootCell.IsValid)
            {
                continue;
            }

            groupByRootCell[record.rootCell] = record;
        }
    }

    // 跨对象的名单修复只能放这里：全图 Thing 均已完成 SpawnSetup
    public override void FinalizeInit()
    {
        base.FinalizeInit();

        // 每次加载都要跑：除补旧档名单外，还负责把组坐标派发到各控制器
        ULS_BackwardCompatibility.CheckAndFixLegacyGroups(this, map);
    }

    public override void MapComponentTick()
    {
        base.MapComponentTick();

        if (pendingRebuildControllers.Count > 0)
        {
            using var _ = new PooledList<Building_WallController>(out var toRebuild);
            toRebuild.AddRange(pendingRebuildControllers);
            pendingRebuildControllers.Clear();

            foreach (var controller in toRebuild)
            {
                if (controller != null && controller.Spawned && controller.HasStored)
                {
                    controller.TryRebuildMultiCellGroupAfterTransfer();
                }
            }
        }
    }

    public bool HasGroup(IntVec3 rootCell)
    {
        return rootCell.IsValid && groupByRootCell.ContainsKey(rootCell);
    }

    public bool TryGetGroup(IntVec3 rootCell, out ULS_MultiCellGroupRecord record)
    {
        record = null;
        if (!rootCell.IsValid)
        {
            return false;
        }

        return groupByRootCell.TryGetValue(rootCell, out record);
    }

    public bool TryAddGroup(ULS_MultiCellGroupRecord record)
    {
        if (record is null || !record.rootCell.IsValid)
        {
            return false;
        }

        if (groupByRootCell.ContainsKey(record.rootCell))
        {
            return false;
        }

        groupRecords.Add(record);
        groupByRootCell.Add(record.rootCell, record);
        return true;
    }

    public void RemoveGroup(IntVec3 rootCell)
    {
        if (!TryGetGroup(rootCell, out ULS_MultiCellGroupRecord record))
        {
            return;
        }

        ClearMemberControllerFlags(record);
        groupByRootCell.Remove(rootCell);
        groupRecords.Remove(record);
    }

    public void DestroyAndRemoveGroup(IntVec3 rootCell)
    {
        if (!TryGetGroup(rootCell, out ULS_MultiCellGroupRecord record))
        {
            return;
        }

        Map mapInstance = map;
        if (mapInstance is not null)
        {
            if (ULS_Utility.TryGetControllerAt(mapInstance, record.masterControllerCell,
                    out Building_WallController master))
            {
                master.DestroyStored(mapInstance);
            }
            else
            {
                foreach (var t in record.memberControllerCells)
                {
                    if (!ULS_Utility.TryGetControllerAt(mapInstance, t,
                            out Building_WallController controller))
                    {
                        continue;
                    }

                    if (!controller.HasStored)
                    {
                        continue;
                    }

                    controller.DestroyStored(mapInstance);
                    break;
                }
            }
        }

        RemoveGroup(rootCell);
    }

    // 主控不在 memberControllerCells 名单内，须单列清理
    private void ClearMemberControllerFlags(ULS_MultiCellGroupRecord record)
    {
        Map mapInstance = map;
        if (mapInstance is null || record == null)
        {
            return;
        }

        if (record.masterControllerCell.IsValid && ULS_Utility.TryGetControllerAt(mapInstance, record.masterControllerCell, out Building_WallController masterController))
        {
            masterController.MultiCellGroupRootCell = IntVec3.Invalid;
            masterController.AbortLiftProcess();
        }

        if (record.memberControllerCells != null)
        {
            foreach (var cell in record.memberControllerCells)
            {
                if (!ULS_Utility.TryGetControllerAt(mapInstance, cell, out Building_WallController controller))
                {
                    continue;
                }

                controller.MultiCellGroupRootCell = IntVec3.Invalid;
                controller.AbortLiftProcess();
            }
        }
    }

    internal void RemoveDestroyedMemberCell(Building_WallController dying)
    {
        if (dying == null || !dying.MultiCellGroupRootCell.IsValid)
        {
            return;
        }

        if (!TryGetGroup(dying.MultiCellGroupRootCell, out ULS_MultiCellGroupRecord record) ||
            record == null)
        {
            return;
        }

        record.memberControllerCells?.Remove(dying.Position);
    }

    internal void MigrateMaster(ULS_MultiCellGroupRecord record, Building_WallController newMaster)
    {
        if (record == null || newMaster == null)
        {
            return;
        }

        record.masterControllerCell = newMaster.Position;
        record.memberControllerCells?.Remove(newMaster.Position);
    }

    public bool TryRejoinController(Building_WallController controller)
    {
        if (controller == null || !controller.Spawned)
        {
            return false;
        }

        foreach (ULS_MultiCellGroupRecord record in groupRecords)
        {
            if (record == null || !record.masterControllerCell.IsValid)
            {
                continue;
            }

            if (!ULS_Utility.TryGetControllerAt(map, record.masterControllerCell,
                    out Building_WallController master) ||
                !master.HasStored)
            {
                continue;
            }

            CellRect footprint = master.GetStoredFootprintRect();
            if (!footprint.Contains(controller.Position))
            {
                continue;
            }

            record.memberControllerCells ??= new List<IntVec3>();
            if (controller.Position != record.masterControllerCell &&
                !record.memberControllerCells.Contains(controller.Position))
            {
                record.memberControllerCells.Add(controller.Position);
            }

            controller.MultiCellGroupRootCell = record.rootCell;
            controller.ControllerGroupId = master.ControllerGroupId;
            map.GetComponent<ULS_ControllerGroupMapComponent>()?.RegisterOrUpdateController(controller);
            controller.InvalidateGizmoCache();
            master.InvalidateGizmoCache();
            return true;
        }

        return false;
    }
}
