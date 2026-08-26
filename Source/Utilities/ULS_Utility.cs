namespace Universal_Lift_Structure;

public static class ULS_Utility
{
    public static bool TryGetControllerAt(Map map, IntVec3 cell, out Building_WallController controller)
    {
        controller = null;
        if (map == null)
        {
            return false;
        }

        var things = map.thingGrid.ThingsListAtFast(cell);
        foreach (var t in things)
        {
            if (t is Building_WallController found)
            {
                controller = found;
                return true;
            }
        }

        return false;
    }

    // 遍历建筑占据的所有格子查找控制器，适用于多格建筑
    public static bool TryGetAnyControllerUnderBuilding(Building building, out Building_WallController controller,
        out IntVec3 controllerCell)
    {
        controller = null;
        controllerCell = IntVec3.Invalid;

        Map map = building?.Map;
        if (map == null)
        {
            return false;
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        CellRect rect = building.OccupiedRect();
        foreach (IntVec3 cell in rect)
        {
            if (groupComp != null && !groupComp.HasControllerAt(cell))
            {
                continue;
            }

            if (TryGetControllerAt(map, cell, out controller))
            {
                controllerCell = cell;
                return true;
            }
        }

        return false;
    }

    // 用于防止多个控制器重叠管理同一建筑
    public static bool AnyControllerUnderBuildingExcept(Building building, Building_WallController except)
    {
        if (building?.Map == null) return false;
        ULS_ControllerGroupMapComponent groupComp = building.Map.GetComponent<ULS_ControllerGroupMapComponent>();
        CellRect rect = building.OccupiedRect();
        foreach (IntVec3 cell in rect)
        {
            if (groupComp != null && !groupComp.HasControllerAt(cell))
            {
                continue;
            }

            if (TryGetControllerAt(building.Map, cell, out Building_WallController controller) && controller != except)
            {
                return true;
            }
        }

        return false;
    }

    // 黑名单规则：门始终排除；天然岩石根据设置决定；其余检查 defName 黑名单
    public static bool IsEdificeBlacklisted(Building edifice)
    {
        if (edifice is null)
        {
            return true;
        }

        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        if (settings is null)
        {
            return false;
        }

        if (edifice is Building_Door || edifice.def?.IsDoor == true)
        {
            return true;
        }

        if (settings.excludeNaturalRock && edifice.def?.building is { isNaturalRock: true })
        {
            return true;
        }

        if (settings.IsDefNameBlacklisted(edifice.def?.defName))
        {
            return true;
        }

        return false;
    }

    // 注入条件：非框架、isEdifice、destroyable、不在黑名单中
    public static bool CanInjectLowerGizmo(Building edifice)
    {
        if (edifice is null or { Destroyed: true } or Frame)
        {
            return false;
        }

        ThingDef def = edifice.def;
        if (def is null)
        {
            return false;
        }

        if (def.building is null || !def.building.isEdifice)
        {
            return false;
        }

        if (!def.destroyable)
        {
            return false;
        }

        if (IsEdificeBlacklisted(edifice))
        {
            return false;
        }

        return true;
    }

    // 筛选条件：已生成、玩家阵营、已供电；使用平方距离避免开方
    public static bool TryGetNearestLiftConsoleByDistance(Map map, IntVec3 origin, out ThingWithComps console)
    {
        console = null;
        if (map == null)
        {
            return false;
        }

        ThingDef consoleDef = ULS_ThingDefOf.ULS_LiftConsole;
        if (consoleDef == null)
        {
            return false;
        }

        List<Thing> consoles = map.listerThings.ThingsOfDef(consoleDef);
        if (consoles == null || consoles.Count <= 0)
        {
            return false;
        }

        int bestDistSq = int.MaxValue;
        foreach (var t in consoles)
        {
            if (!(t is ThingWithComps twc) || !twc.Spawned)
            {
                continue;
            }

            if (twc.Faction != Faction.OfPlayer)
            {
                continue;
            }

            int distSq = origin.DistanceToSquared(twc.Position);
            if (distSq < bestDistSq)
            {
                var power = twc.GetComp<CompPowerTrader>();
                if (power is { PowerOn: false })
                {
                    continue;
                }

                bestDistSq = distSq;
                console = twc;
            }
        }

        return console != null;
    }

    public static bool IsHeldByWallController(Thing thing)
    {
        if (thing == null)
        {
            return false;
        }

        IThingHolder holder = thing.ParentHolder;
        while (holder != null)
        {
            if (holder is Building_WallController)
            {
                return true;
            }

            holder = holder.ParentHolder;
        }

        return false;
    }

    // 升起按 uniqueRootCells 找持有者。主控被毁后容器迁走，根格上的控制器未必还 HasStored
    public static bool TryGetStoredControllerForRoot(Map map, IntVec3 rootCell,
        out Building_WallController controller)
    {
        controller = null;
        if (map == null || !rootCell.IsValid)
        {
            return false;
        }

        if (TryGetControllerAt(map, rootCell, out Building_WallController atRoot) && atRoot.HasStored)
        {
            controller = atRoot;
            return true;
        }

        ULS_MultiCellGroupMapComponent multi = map.GetComponent<ULS_MultiCellGroupMapComponent>();
        if (multi != null &&
            multi.TryGetGroup(rootCell, out ULS_MultiCellGroupRecord record) &&
            record != null &&
            record.masterControllerCell.IsValid &&
            TryGetControllerAt(map, record.masterControllerCell, out Building_WallController master) &&
            master.HasStored)
        {
            controller = master;
            return true;
        }

        return false;
    }
}
