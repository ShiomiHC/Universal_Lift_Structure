namespace Universal_Lift_Structure;

public enum ULS_PowerSupplyState
{
    NoSupply,
    Supplied,

    OverCapacity
}

internal sealed class ULS_PowerBlock
{
    public readonly List<Building_LiftController> controllers = new();
    public readonly List<Comp_ULS_LiftDrive> supplies = new();

    public int controllerCount;

    public int capacity;
    public int poweredSupplyCount;

    public float speedFactor = 1f;

    internal void RecountSupplies()
    {
        capacity = 0;
        poweredSupplyCount = 0;
        float speedSum = 0f;
        foreach (Comp_ULS_LiftDrive supply in supplies)
        {
            if (supply.Supplying)
            {
                poweredSupplyCount++;
                capacity += supply.Props.capacity;
                speedSum += supply.TargetSpeedFactor;
            }
        }

        speedFactor = poweredSupplyCount == 0 ? 1f : speedSum / poweredSupplyCount;
    }

    public ULS_PowerSupplyState State =>
        poweredSupplyCount == 0 ? ULS_PowerSupplyState.NoSupply
        : controllerCount > capacity ? ULS_PowerSupplyState.OverCapacity
        : ULS_PowerSupplyState.Supplied;

    internal readonly List<IntVec3> rangeCells = new();
    internal readonly ULS_OverlayDraw.OutlineCache rangeOutline = new();
    internal CellRect rangeBounds = CellRect.Empty;
    private bool rangeBuilt;

    internal void EnsureRange(Map map)
    {
        if (rangeBuilt)
        {
            return;
        }

        rangeBuilt = true;
        if (supplies.Count == 0)
        {
            return;
        }

        using var _1 = new PooledHashSet<IntVec3>(out var set);
        using var _2 = new PooledList<IntVec3>(out var radiusCells);
        foreach (Comp_ULS_LiftDrive supply in supplies)
        {
            radiusCells.Clear();
            ULS_PowerRange.CollectRadiusCells(supply.parent.OccupiedRect(), supply.Props.radius, map, radiusCells);
            foreach (IntVec3 cell in radiusCells)
            {
                set.Add(cell);
            }
        }

        foreach (Building_LiftController controller in controllers)
        {
            foreach (IntVec3 ownCell in controller.OccupiedRect())
            {
                set.Add(ownCell);
                foreach (IntVec3 offset in GenAdj.CardinalDirections)
                {
                    IntVec3 cell = ownCell + offset;
                    if (cell.InBounds(map))
                    {
                        set.Add(cell);
                    }
                }
            }
        }

        foreach (Comp_ULS_LiftDrive supply in supplies)
        {
            foreach (IntVec3 cell in supply.parent.OccupiedRect())
            {
                set.Remove(cell);
            }
        }

        if (set.Count == 0)
        {
            return;
        }

        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
        foreach (IntVec3 cell in set)
        {
            rangeCells.Add(cell);
            minX = Math.Min(minX, cell.x);
            minZ = Math.Min(minZ, cell.z);
            maxX = Math.Max(maxX, cell.x);
            maxZ = Math.Max(maxZ, cell.z);
        }

        rangeBounds = CellRect.FromLimits(minX, minZ, maxX, maxZ);
    }
}

public class ULS_PowerSupplyMapComponent : MapComponent
{
    private readonly HashSet<Comp_ULS_LiftDrive> supplies = new();

    internal ULS_ReadOnlySetView<Comp_ULS_LiftDrive> Supplies => supplies;
    private readonly List<ULS_PowerBlock> blocks = new();

    private bool topologyDirty = true;
    private bool loadDirty = true;

    private readonly HashSet<ULS_PowerBlock> supplyStateDirtyBlocks = new();

    private readonly HashSet<int> devPoweredGroupIds = new();

    private static bool devPowerAll;

    public ULS_PowerSupplyMapComponent(Map map) : base(map)
    {
    }

    internal void RegisterSupply(Comp_ULS_LiftDrive supply)
    {
        supplies.Add(supply);
        topologyDirty = true;
    }

    internal void DeregisterSupply(Comp_ULS_LiftDrive supply)
    {
        supplies.Remove(supply);
        topologyDirty = true;
    }

    internal void MarkTopologyDirty()
    {
        topologyDirty = true;
    }

    internal void MarkSupplyStateDirty(Comp_ULS_LiftDrive supply)
    {
        if (supply.block == null)
        {
            topologyDirty = true;
            return;
        }

        supplyStateDirtyBlocks.Add(supply.block);
    }

    internal void MarkLoadDirty()
    {
        loadDirty = true;
    }

    internal ULS_ReadOnlyListView<ULS_PowerBlock> Blocks => blocks;

    internal bool IsDevPowered(int groupId) => devPoweredGroupIds.Contains(groupId);

    internal void SetDevPowered(int groupId, bool powered)
    {
        if (groupId >= 1 && (powered ? devPoweredGroupIds.Add(groupId) : devPoweredGroupIds.Remove(groupId)))
        {
            topologyDirty = true;
        }
    }

    internal static bool DevPowerAll => devPowerAll;

    internal static bool AllControllersPowered =>
        devPowerAll || UniversalLiftStructureMod.Settings.liftPowerWithoutDrive;

    internal static void SetDevPowerAll(bool powered)
    {
        if (devPowerAll == powered)
        {
            return;
        }

        devPowerAll = powered;
        MarkTopologyDirtyOnAllMaps();
    }

    internal static void MarkTopologyDirtyOnAllMaps()
    {
        if (Find.Maps == null)
        {
            return;
        }

        foreach (Map map in Find.Maps)
        {
            map.GetComponent<ULS_PowerSupplyMapComponent>()?.MarkTopologyDirty();
        }
    }

    public override void MapComponentUpdate()
    {
        base.MapComponentUpdate();
        FlushIfDirty();
        ULS_AutoGroupPathing.FlushDirtyRegions(map);
    }

    internal void FlushIfDirty()
    {
        if (topologyDirty)
        {
            Recompute();
        }
        else if (supplyStateDirtyBlocks.Count > 0)
        {
            RefreshSupplyStates();
        }
        else if (loadDirty)
        {
            DistributeLoad();
        }
    }

    internal void InitializeAfterLoad()
    {
        Recompute();
    }

    private void Recompute()
    {
        topologyDirty = false;
        supplyStateDirtyBlocks.Clear();
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();

        using var _1 = new PooledList<Building_LiftController>(out var controllers);
        foreach (Building_LiftController controller in groupComp.GetAllControllers())
        {
            if (controller.Spawned)
            {
                controllers.Add(controller);
            }
        }

        using var _2 = new PooledList<Comp_ULS_LiftDrive>(out var supplyList);
        foreach (Comp_ULS_LiftDrive supply in supplies)
        {
            if (supply.parent.Spawned)
            {
                supplyList.Add(supply);
            }
        }

        int controllerCount = controllers.Count;
        int[] parents = new int[controllerCount + supplyList.Count];
        for (int i = 0; i < parents.Length; i++)
        {
            parents[i] = i;
        }

        Dictionary<Building_LiftController, int> indexOf = new(controllerCount);
        for (int i = 0; i < controllerCount; i++)
        {
            indexOf[controllers[i]] = i;
        }

        Dictionary<int, int> firstIndexByGroupId = new();
        for (int i = 0; i < controllerCount; i++)
        {
            Building_LiftController controller = controllers[i];
            foreach (IntVec3 ownCell in controller.OccupiedRect())
            {
                foreach (IntVec3 offset in GenAdj.CardinalDirections)
                {
                    IntVec3 cell = ownCell + offset;
                    if (cell.InBounds(map) && groupComp.PassageControllerAt(cell) is { } neighbor &&
                        neighbor != controller && indexOf.TryGetValue(neighbor, out int j))
                    {
                        Union(parents, i, j);
                    }
                }
            }

            int groupId = controller.ControllerGroupId;
            if (groupId >= 1)
            {
                if (firstIndexByGroupId.TryGetValue(groupId, out int first))
                {
                    Union(parents, i, first);
                }
                else
                {
                    firstIndexByGroupId[groupId] = i;
                }
            }
        }

        devPoweredGroupIds.RemoveWhere(groupId => !firstIndexByGroupId.ContainsKey(groupId));

        Dictionary<IntVec3, int> supplyIndexByCell = new();
        for (int k = 0; k < supplyList.Count; k++)
        {
            foreach (IntVec3 cell in supplyList[k].parent.OccupiedRect())
            {
                supplyIndexByCell[cell] = controllerCount + k;
            }
        }

        using var _radius = new PooledList<IntVec3>(out var radiusCells);
        for (int k = 0; k < supplyList.Count; k++)
        {
            int index = controllerCount + k;
            radiusCells.Clear();
            ULS_PowerRange.CollectRadiusCells(supplyList[k].parent.OccupiedRect(), supplyList[k].Props.radius, map,
                radiusCells);
            foreach (IntVec3 cell in radiusCells)
            {
                if (groupComp.PassageControllerAt(cell) is { } controller &&
                    indexOf.TryGetValue(controller, out int j))
                {
                    Union(parents, index, j);
                }

                if (supplyIndexByCell.TryGetValue(cell, out int other))
                {
                    Union(parents, index, other);
                }
            }
        }

        Dictionary<Building_LiftController, float> previousSpeeds = new(controllerCount);
        foreach (Building_LiftController controller in controllers)
        {
            previousSpeeds[controller] = controller.PowerBlockSpeedFactor;
        }

        blocks.Clear();
        Dictionary<int, ULS_PowerBlock> blockByRoot = new();
        for (int i = 0; i < parents.Length; i++)
        {
            int root = FindRoot(parents, i);
            if (!blockByRoot.TryGetValue(root, out ULS_PowerBlock block))
            {
                block = new ULS_PowerBlock();
                blockByRoot[root] = block;
                blocks.Add(block);
            }

            if (i < controllerCount)
            {
                block.controllers.Add(controllers[i]);
                block.controllerCount++;
            }
            else
            {
                block.supplies.Add(supplyList[i - controllerCount]);
            }
        }

        using var _3 = new PooledHashSet<int>(out var flippedGroupIds);
        using var _4 = new PooledList<Building_LiftController>(out var speedChangedControllers);
        foreach (ULS_PowerBlock block in blocks)
        {
            block.RecountSupplies();
            foreach (Comp_ULS_LiftDrive supply in block.supplies)
            {
                supply.block = block;
            }

            foreach (Building_LiftController controller in block.controllers)
            {
                controller.powerBlock = block;
                if (previousSpeeds.TryGetValue(controller, out float oldSpeed) && oldSpeed != block.speedFactor)
                {
                    speedChangedControllers.Add(controller);
                }
            }

            ApplyControllerStates(block, flippedGroupIds);
        }

        groupComp.NotifyLiftSpeedChanged(speedChangedControllers);
        DistributeLoad();
        NotifyFlippedGroups(flippedGroupIds);
        RefreshPassageForSpeedChange(speedChangedControllers);
    }

    private void RefreshSupplyStates()
    {
        using var _1 = new PooledHashSet<int>(out var flippedGroupIds);
        using var _2 = new PooledList<Building_LiftController>(out var speedChangedControllers);
        foreach (ULS_PowerBlock block in supplyStateDirtyBlocks)
        {
            float oldSpeed = block.speedFactor;
            block.RecountSupplies();
            ApplyControllerStates(block, flippedGroupIds);
            if (oldSpeed != block.speedFactor)
            {
                speedChangedControllers.AddRange(block.controllers);
            }
        }

        supplyStateDirtyBlocks.Clear();

        map.GetComponent<ULS_ControllerGroupMapComponent>().NotifyLiftSpeedChanged(speedChangedControllers);
        DistributeLoad();
        NotifyFlippedGroups(flippedGroupIds);
        RefreshPassageForSpeedChange(speedChangedControllers);
    }

    private void RefreshPassageForSpeedChange(List<Building_LiftController> changedControllers)
    {
        if (changedControllers.Count == 0)
        {
            return;
        }

        using var _ = new PooledHashSet<int>(out var groupIds);
        foreach (Building_LiftController controller in changedControllers)
        {
            controller.RefreshPassageFacts();
            groupIds.Add(controller.ControllerGroupId);
        }

        foreach (int groupId in groupIds)
        {
            if (groupId >= 1)
            {
                ULS_AutoGroupPathing.NotifyPassageChanged(map, groupId);
            }
        }

        foreach (Building_LiftController controller in changedControllers)
        {
            if (controller.ControllerGroupId < 1)
            {
                ULS_AutoGroupPathing.NotifyPassageChangedForController(map, controller);
            }
        }
    }

    private void ApplyControllerStates(ULS_PowerBlock block, HashSet<int> flippedGroupIds)
    {
        ULS_PowerSupplyState state = block.State;
        foreach (Building_LiftController controller in block.controllers)
        {
            ULS_PowerSupplyState controllerState = AllControllersPowered || devPoweredGroupIds.Contains(controller.ControllerGroupId)
                ? ULS_PowerSupplyState.Supplied
                : state;
            bool flipped = controller.powerSupplyState != controllerState;
            controller.powerSupplyState = controllerState;
            if (flipped)
            {
                flippedGroupIds.Add(controller.ControllerGroupId);
            }

            if (flipped || controller.powerOverlaySyncPending)
            {
                controller.SyncPowerOverlay();
            }
        }
    }

    private void NotifyFlippedGroups(HashSet<int> flippedGroupIds)
    {
        if (flippedGroupIds.Count == 0)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        foreach (int groupId in flippedGroupIds)
        {
            if (groupId < 1)
            {
                continue;
            }

            autoComp.NotifyMemberPowerChanged(groupId);
            groupComp.RefreshGroupUsable(groupId);
        }
    }

    private void DistributeLoad()
    {
        loadDirty = false;
        foreach (ULS_PowerBlock block in blocks)
        {
            float share = 0f;
            if (block.State == ULS_PowerSupplyState.Supplied)
            {
                float demand = 0f;
                foreach (Building_LiftController controller in block.controllers)
                {
                    demand += controller.CurrentPowerDemand();
                }

                share = demand / block.poweredSupplyCount;
            }

            foreach (Comp_ULS_LiftDrive supply in block.supplies)
            {
                supply.assignedLoad = supply.Supplying ? share : 0f;
                supply.ApplyOutput();
            }
        }
    }

    private static int FindRoot(int[] parents, int i)
    {
        while (parents[i] != i)
        {
            parents[i] = parents[parents[i]];
            i = parents[i];
        }

        return i;
    }

    private static void Union(int[] parents, int a, int b)
    {
        int rootA = FindRoot(parents, a);
        int rootB = FindRoot(parents, b);
        if (rootA != rootB)
        {
            parents[rootA] = rootB;
        }
    }
}
