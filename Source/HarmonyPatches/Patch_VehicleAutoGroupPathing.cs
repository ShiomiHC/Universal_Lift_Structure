using System.Reflection;

namespace Universal_Lift_Structure;

// VF 可选；产品程序集不引用 Vehicles.dll
[HarmonyPatch]
public static class Patch_VehiclePathGrid_CalculatePathCostFor
{
    private const int VehicleImpassableCost = 10000;

    public static bool Prepare()
    {
        return AccessTools.TypeByName("Vehicles.VehiclePathGrid") != null;
    }

    public static MethodBase TargetMethod()
    {
        return AccessTools.Method(AccessTools.TypeByName("Vehicles.VehiclePathGrid"),
            "CalculatePathCostFor");
    }

    public static void Postfix(Map map, IntVec3 cell, ref int __result)
    {
        if (map == null || __result < VehicleImpassableCost || !cell.InBounds(map) ||
            !ULS_AutoGroupPathing.PathGridTreatsCellWalkable(map, cell))
        {
            return;
        }

        TerrainDef terrain = map.terrainGrid.TerrainAt(cell);
        __result = terrain != null ? terrain.pathCost : 0;
        if (ULS_AutoGroupPathing.AddsHalfOpenPathCost(map, cell))
        {
            __result += ULS_AutoGroupPathing.HalfOpenPathCost;
        }
    }
}

[HarmonyPatch]
public static class Patch_VehiclePathFollower_SetupMoveIntoNextCell
{
    public static bool Prepare()
    {
        return AccessTools.TypeByName("Vehicles.VehiclePathGrid") != null;
    }

    public static MethodBase TargetMethod()
    {
        return AccessTools.Method(AccessTools.TypeByName("Vehicles.VehiclePathFollower"),
            "SetupMoveIntoNextCell", Type.EmptyTypes);
    }

    public static void Postfix(object __instance, object ___vehicle, object ___curPath)
    {
        if (___vehicle is not Pawn pawn)
        {
            return;
        }

        FieldInfo nextCellField = AccessTools.Field(__instance.GetType(), "nextCell");
        if (nextCellField == null)
        {
            return;
        }

        IntVec3 nextCell = (IntVec3)nextCellField.GetValue(__instance);
        ULS_AutoGroupPathing.NotifyVehicleSetupMove(pawn, nextCell, ___curPath);
    }
}

[HarmonyPatch]
public static class Patch_VehiclePathFollower_TryEnterNextPathCell
{
    public static bool Prepare()
    {
        return AccessTools.TypeByName("Vehicles.VehiclePathGrid") != null;
    }

    public static MethodBase TargetMethod()
    {
        return AccessTools.Method(AccessTools.TypeByName("Vehicles.VehiclePathFollower"),
            "TryEnterNextPathCell", Type.EmptyTypes);
    }

    public static bool Prefix(object __instance, object ___vehicle)
    {
        if (___vehicle is not Pawn pawn)
        {
            return true;
        }

        FieldInfo nextCellField = AccessTools.Field(__instance.GetType(), "nextCell");
        if (nextCellField == null)
        {
            return true;
        }

        IntVec3 nextCell = (IntVec3)nextCellField.GetValue(__instance);
        if (!ULS_AutoGroupPathing.TryGetEnterWaitTicks(pawn, nextCell, out int wait) || wait <= 0)
        {
            return true;
        }

        return false;
    }
}
