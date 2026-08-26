using Verse.AI;

namespace Universal_Lift_Structure;

[HarmonyPatch]
public static class Patch_AutoGroupPathing
{
    [HarmonyPatch(typeof(PathGrid), nameof(PathGrid.CalculatedCostAt))]
    [HarmonyPostfix]
    public static void CalculatedCostAt_Postfix(PathGrid __instance, IntVec3 c, ref int __result)
    {
        Map map = __instance.map;
        if (map == null || !c.InBounds(map) || !ULS_AutoGroupPathing.PathGridTreatsCellWalkable(map, c))
        {
            return;
        }

        if (__result >= PathGrid.ImpassableCost)
        {
            TerrainDef terrain = map.terrainGrid.TerrainAt(c);
            __result = terrain != null ? terrain.pathCost : 0;
        }

        if (ULS_AutoGroupPathing.AddsHalfOpenPathCost(map, c))
        {
            __result += ULS_AutoGroupPathing.HalfOpenPathCost;
        }
    }


    [HarmonyPatch(typeof(RegionTypeUtility), nameof(RegionTypeUtility.GetExpectedRegionType))]
    [HarmonyPostfix]
    public static void GetExpectedRegionType_Postfix(IntVec3 c, Map map, ref RegionType __result)
    {
        if (map == null || !c.InBounds(map) || c.GetDoor(map) != null)
        {
            return;
        }

        if (ULS_AutoGroupPathing.CellActsAsOpenDoorPortal(map, c))
        {
            __result = RegionType.Portal;
        }
    }


    [HarmonyPatch(typeof(Region), nameof(Region.Allows))]
    [HarmonyPostfix]
    public static void RegionAllows_Postfix(Region __instance, TraverseParms tp, ref bool __result)
    {
        if (__instance.type != RegionType.Portal || __instance.door != null)
        {
            return;
        }

        Map map = __instance.Map;
        IntVec3 cell = __instance.AnyCell;
        if (!ULS_AutoGroupPathing.CellActsAsOpenDoorPortal(map, cell))
        {
            return;
        }

        if (!ULS_AutoGroupPathing.TryGetAutoControllerAt(map, cell, out Building_WallController controller))
        {
            return;
        }

        bool fullyOpen = controller.HasStored && !controller.InLiftProcess;
        switch (tp.mode)
        {
            case TraverseMode.ByPawn:
                __result = fullyOpen || ULS_AutoGroupPathing.PawnMayTraversePortal(map, cell, tp.pawn);
                return;
            case TraverseMode.NoPassClosedDoors:
            case TraverseMode.NoPassClosedDoorsOrWater:
                __result = fullyOpen;
                return;
        }
    }


    [HarmonyPatch(typeof(Thing), nameof(Thing.BlocksPawn))]
    [HarmonyPostfix]
    public static void BlocksPawn_Postfix(Thing __instance, Pawn p, ref bool __result)
    {
        if (__result && ULS_AutoGroupPathing.DoorModeShouldNotBlockPawn(__instance, p))
        {
            __result = false;
        }
    }


    [HarmonyPatch(typeof(Pawn_PathFollower), "SetupMoveIntoNextCell")]
    [HarmonyPostfix]
    public static void SetupMoveIntoNextCell_Postfix(Pawn_PathFollower __instance, Pawn ___pawn,
        PawnPath ___curPath)
    {
        ULS_AutoGroupPathing.NotifyPawnSetupMove(___pawn, __instance.nextCell, ___curPath);
    }


    // 组格上多出 pawn / 物品 / 尸体：脏组占用缓存。加载期只会得到半张地图，直接跳过
    [HarmonyPatch(typeof(Thing), nameof(Thing.SpawnSetup))]
    [HarmonyPostfix]
    public static void ThingSpawnSetup_Postfix(Thing __instance, Map map, bool respawningAfterLoad)
    {
        if (respawningAfterLoad || !ULS_AutoGroupPathing.IsOccupancyRelevantThing(__instance))
        {
            return;
        }

        ULS_AutoGroupPathing.NotifyWatchedCellThingChanged(map, __instance.Position);
    }


    [HarmonyPatch(typeof(Pawn_PathFollower), "TryEnterNextPathCell")]
    [HarmonyPrefix]
    public static bool TryEnterNextPathCell_Prefix(Pawn_PathFollower __instance, Pawn ___pawn)
    {
        if (!ULS_AutoGroupPathing.TryGetEnterWaitTicks(___pawn, __instance.nextCell, out int wait) ||
            wait <= 0)
        {
            return true;
        }

        Stance_Cooldown stance = new Stance_Cooldown(wait, ___pawn, null)
        {
            neverAimWeapon = true
        };
        ___pawn.stances.SetStance(stance);
        return false;
    }
}


// 单独一类是因为要用 __state：DeSpawn 跑完后 Position / Map 都读不到了，
// 格子必须在 base 之前记下，通知又必须等它跑完（否则占用重算仍能看见这个 Thing）
[HarmonyPatch(typeof(Thing), nameof(Thing.DeSpawn))]
public static class Patch_ThingDeSpawn_GroupOccupancy
{
    public struct WatchedCellState
    {
        public Map map;
        public IntVec3 cell;
    }

    [HarmonyPrefix]
    public static void Prefix(Thing __instance, out WatchedCellState __state)
    {
        __state = default;
        if (__instance is not { Spawned: true } || !ULS_AutoGroupPathing.IsOccupancyRelevantThing(__instance))
        {
            return;
        }

        __state.map = __instance.Map;
        __state.cell = __instance.Position;
    }

    [HarmonyPostfix]
    public static void Postfix(WatchedCellState __state)
    {
        if (__state.map == null)
        {
            return;
        }

        ULS_AutoGroupPathing.NotifyWatchedCellThingChanged(__state.map, __state.cell);
    }
}
