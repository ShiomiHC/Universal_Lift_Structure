using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Universal_Lift_Structure;
using Vehicles;
using Verse;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

[HarmonyPatch(typeof(VehiclePathingSystem), "SwapRegionManagerOwners")]
[HarmonyPatchCategory(ULS_VehicleRegionRepair.Category)]
public static class Patch_VehiclePathingSystem_SwapRegionManagerOwners
{
    public static void Postfix(VehiclePathingSystem __instance, VehicleDef fromVehicleDef, VehicleDef toVehicleDef)
    {
        VehicleRegionDirtyer dirtyer = __instance[toVehicleDef].VehicleRegionDirtyer;
        VehicleReachability reachability = __instance[toVehicleDef].VehicleReachability;
        Action<IntVec3> clearCache = ULS_VehicleRegionRepair.ClearCache.CreateDelegate<Action<IntVec3>>(reachability);
        Unsubscribe(__instance[fromVehicleDef].VehiclePathGrid);
        Unsubscribe(__instance[toVehicleDef].VehiclePathGrid);
        dirtyer.PostInit();
        reachability.PostInit();
        return;

        void Unsubscribe(VehiclePathGrid grid)
        {
            grid.OnWalkabilityChanged -= dirtyer.NotifyWalkabilityChanged;
            grid.OnWalkabilityChanged -= clearCache;
        }
    }
}

[HarmonyPatch(typeof(VehicleRegionDirtyer), nameof(VehicleRegionDirtyer.NotifyWalkabilityChanged))]
[HarmonyPatchCategory(ULS_VehicleRegionRepair.Category)]
public static class Patch_VehicleRegionDirtyer_NotifyWalkabilityChanged
{
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new(instructions);
        int callAt = ULS_VehicleRegionRepair.FindRadiusSite(codes);
        ULS_VehicleRegionRepair.RecordRadiusSite(callAt >= 0);
        if (callAt < 0)
        {
            return codes;
        }

        codes.InsertRange(callAt, new[]
        {
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Call,
                AccessTools.Method(typeof(Patch_VehicleRegionDirtyer_NotifyWalkabilityChanged), nameof(DirtyRadius))),
        });
        return codes;
    }

    private static int DirtyRadius(int radius, VehicleRegionDirtyer dirtyer) =>
        Math.Max(radius, dirtyer.CreatedFor.MaxLength + 1);
}
