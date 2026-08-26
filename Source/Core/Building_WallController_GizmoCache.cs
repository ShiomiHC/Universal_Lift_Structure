namespace Universal_Lift_Structure;

// 升起/降下按钮的禁用原因
public enum GizmoDisableReason
{
    None,
    NoStored,
    GroupTooLarge,
    LiftInProcess,

    // 自身断电
    PowerOff,

    // 组内其他控制器断电
    GroupPowerInsufficient,

    ConsoleMissing,
    ConsolePowerOff,
    NotPlayerOwned,

    // 多格收纳 footprint 缺控制器
    MultiCellNeedEveryCell,
}

public partial class Building_WallController
{

    private GizmoDisableReason cachedRaiseDisableReason = GizmoDisableReason.None;

    // 仅 GroupTooLarge 时有意义：填进翻译串的组上限
    private int cachedGroupMaxSizeArg;

    private int gizmoCacheTick = -1;


    public GizmoDisableReason CachedRaiseDisableReason => cachedRaiseDisableReason;

    public int CachedGroupMaxSizeArg => cachedGroupMaxSizeArg;

    // 缓存是否有效（事件驱动模式：由 InvalidateGizmoCache 标记失效）
    public bool IsGizmoCacheValid => gizmoCacheTick >= 0;

    public void RefreshGizmoCache()
    {
        gizmoCacheTick = Find.TickManager?.TicksGame ?? 0;

        cachedRaiseDisableReason = GizmoDisableReason.None;
        cachedGroupMaxSizeArg = 0;

        if (!TryGetGroupRaiseBlockReason(out GizmoDisableReason reason, out int groupMaxSizeArg))
        {
            cachedRaiseDisableReason = reason;
            cachedGroupMaxSizeArg = groupMaxSizeArg;
            return;
        }

        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        if ((settings?.liftControlMode ?? LiftControlMode.Remote) == LiftControlMode.Console)
        {
            if (!ULS_Utility.TryGetNearestLiftConsoleByDistance(Map, Position, out _))
            {
                ThingDef consoleDef = DefDatabase<ThingDef>.GetNamedSilentFail("ULS_LiftConsole");
                bool anyConsoleExists = consoleDef != null && Map.listerThings.ThingsOfDef(consoleDef)
                    .Any(t => t.Faction == Faction.OfPlayer);

                cachedRaiseDisableReason = anyConsoleExists
                    ? GizmoDisableReason.ConsolePowerOff
                    : GizmoDisableReason.ConsoleMissing;
            }
        }
    }

    // 组级可升判据，不含控制台有无（那是 Gizmo 层、仅 Console 模式）
    public bool TryGetGroupRaiseBlockReason(out GizmoDisableReason reason, out int groupMaxSizeArg)
    {
        reason = GizmoDisableReason.None;
        groupMaxSizeArg = 0;

        Map currentMap = Map;
        if (currentMap == null)
        {
            reason = GizmoDisableReason.NoStored;
            return false;
        }

        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        int groupMaxSize = settings?.groupMaxSize ?? 20;
        if (groupMaxSize < 1)
        {
            groupMaxSize = 20;
        }

        ULS_ControllerGroupMapComponent groupComp = cachedGroupComp;
        int groupId = controllerGroupId;

        if (groupComp == null || groupId < 1 ||
            !groupComp.TryGetGroupControllerCells(groupId, out List<IntVec3> groupCells) ||
            groupCells == null || groupCells.Count == 0)
        {
            reason = GizmoDisableReason.NoStored;
            return false;
        }

        if (groupCells.Count > groupMaxSize)
        {
            reason = GizmoDisableReason.GroupTooLarge;
            groupMaxSizeArg = groupMaxSize;
            return false;
        }

        bool hasStored = false;
        bool isBusy = false;
        bool selfPowerOff = false;
        bool otherPowerIssue = false;

        foreach (IntVec3 cell in groupCells)
        {
            if (!ULS_Utility.TryGetControllerAt(currentMap, cell, out Building_WallController controller))
            {
                continue;
            }

            if (controller.HasStored)
            {
                hasStored = true;
            }

            if (controller.InLiftProcess)
            {
                isBusy = true;
            }

            if (settings is { enableLiftPower: true } && !controller.IsReadyForLiftPower())
            {
                if (controller == this)
                {
                    selfPowerOff = true;
                }
                else
                {
                    otherPowerIssue = true;
                }
            }

            if (hasStored && (isBusy || selfPowerOff || otherPowerIssue))
            {
                break;
            }
        }

        if (!hasStored)
        {
            reason = GizmoDisableReason.NoStored;
            return false;
        }

        if (isBusy)
        {
            reason = GizmoDisableReason.LiftInProcess;
            return false;
        }

        if (selfPowerOff)
        {
            reason = GizmoDisableReason.PowerOff;
            return false;
        }

        if (otherPowerIssue)
        {
            reason = GizmoDisableReason.GroupPowerInsufficient;
            return false;
        }

        if (HasStored && !IsStoredFootprintFullySupported(currentMap))
        {
            reason = GizmoDisableReason.MultiCellNeedEveryCell;
            return false;
        }

        return true;
    }

    public void InvalidateGizmoCache()
    {
        gizmoCacheTick = -1;
    }

    internal void InvalidateGroupGizmoCaches()
    {
        Map currentMap = Map;
        ULS_ControllerGroupMapComponent groupComp = cachedGroupComp;
        int groupId = controllerGroupId;
        if (currentMap == null || groupComp == null || groupId < 1 ||
            !groupComp.TryGetGroupControllerCells(groupId, out List<IntVec3> cells) ||
            cells == null)
        {
            InvalidateGizmoCache();
            return;
        }

        foreach (IntVec3 cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(currentMap, cell, out Building_WallController member))
            {
                member.InvalidateGizmoCache();
            }
        }
    }

    public static string GetDisableReasonString(GizmoDisableReason reason, int groupMaxSizeArg = 0)
    {
        return reason switch
        {
            GizmoDisableReason.NoStored => "ULS_NoStored".Translate(),
            GizmoDisableReason.GroupTooLarge => "ULS_GroupTooLarge".Translate(groupMaxSizeArg),
            GizmoDisableReason.LiftInProcess => "ULS_LiftInProcess".Translate(),
            GizmoDisableReason.PowerOff => "ULS_PowerOff".Translate(),
            GizmoDisableReason.GroupPowerInsufficient => "ULS_GroupPowerInsufficient".Translate(),
            GizmoDisableReason.ConsoleMissing => "ULS_LiftConsoleMissing".Translate(),
            GizmoDisableReason.ConsolePowerOff => "ULS_LiftConsolePowerOff".Translate(),
            GizmoDisableReason.NotPlayerOwned => "ULS_LowerNotPlayerOwned".Translate(),
            GizmoDisableReason.MultiCellNeedEveryCell => "ULS_MultiCellNeedControllerEveryCell".Translate(),
            _ => string.Empty,
        };
    }

    public bool CanLowerSingleCellBuilding(out string disableReason)
    {
        disableReason = string.Empty;

        Map currentMap = Map;
        if (currentMap == null)
        {
            return true;
        }

        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        int groupMaxSize = settings?.groupMaxSize ?? 20;
        if (groupMaxSize < 1) groupMaxSize = 20;

        ULS_ControllerGroupMapComponent groupComp = cachedGroupComp;
        int groupId = controllerGroupId;

        if (groupComp == null || groupId < 1 ||
            !groupComp.TryGetGroupControllerCells(groupId, out List<IntVec3> groupCells) ||
            groupCells == null || groupCells.Count == 0)
        {
            return true;
        }

        if (groupCells.Count > groupMaxSize)
        {
            disableReason = "ULS_GroupTooLarge".Translate(groupMaxSize);
            return false;
        }

        bool selfPowerOff = false;
        bool otherPowerIssue = false;

        foreach (var cell in groupCells)
        {
            if (ULS_Utility.TryGetControllerAt(currentMap, cell, out Building_WallController controller))
            {
                if (controller.InLiftProcess)
                {
                    disableReason = "ULS_LiftInProcess".Translate();
                    return false;
                }

                if (settings is { enableLiftPower: true } && !controller.IsReadyForLiftPower())
                {
                    if (controller == this)
                    {
                        selfPowerOff = true;
                    }
                    else
                    {
                        otherPowerIssue = true;
                    }
                }
            }
        }

        if (selfPowerOff)
        {
            disableReason = "ULS_PowerOff".Translate();
            return false;
        }

        if (otherPowerIssue)
        {
            disableReason = "ULS_GroupPowerInsufficient".Translate();
            return false;
        }

        return true;
    }

    public bool CanLowerMultiCellBuilding(Building building, out string disableReason)
    {
        disableReason = string.Empty;

        if (building == null || !building.Spawned)
        {
            return false;
        }

        Map map = building.Map;
        IntVec3 rootCell = building.Position;
        CellRect rect = building.OccupiedRect();

        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        int groupMaxSize = settings?.groupMaxSize ?? 20;
        if (groupMaxSize < 1) groupMaxSize = 20;

        if (!ULS_Utility.TryGetControllerAt(map, rootCell, out _))
        {
            disableReason = "ULS_MultiCellNeedControllerEveryCell".Translate();
            return false;
        }

        ULS_MultiCellGroupMapComponent multiCellComp = map.GetComponent<ULS_MultiCellGroupMapComponent>();
        if (multiCellComp != null && multiCellComp.HasGroup(rootCell))
        {
            disableReason = "ULS_MultiCellGroupAlreadyExists".Translate();
            return false;
        }

        ULS_ControllerGroupMapComponent ctrlGroupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();

        foreach (IntVec3 cell in rect)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_WallController c))
            {
                disableReason = "ULS_MultiCellNeedControllerEveryCell".Translate();
                return false;
            }

            int cellGroupId = c.ControllerGroupId;
            if (ctrlGroupComp != null && cellGroupId > 0 &&
                ctrlGroupComp.TryGetGroupControllerCells(cellGroupId, out List<IntVec3> cellGroupCells) &&
                cellGroupCells != null && cellGroupCells.Count > groupMaxSize)
            {
                disableReason = "ULS_GroupTooLarge".Translate(groupMaxSize);
                return false;
            }

            if (c.InLiftProcessForUI)
            {
                disableReason = "ULS_LiftInProcess".Translate();
                return false;
            }

            if (settings is { enableLiftPower: true } && !c.IsReadyForLiftPower())
            {
                disableReason = "ULS_PowerOff".Translate();
                return false;
            }

            if (c.HasStored)
            {
                disableReason = "ULS_MultiCellControllerHasStored".Translate();
                return false;
            }

            if (c.MultiCellGroupRootCell.IsValid)
            {
                disableReason = "ULS_MultiCellControllerInGroup".Translate();
                return false;
            }
        }

        return true;
    }
}
