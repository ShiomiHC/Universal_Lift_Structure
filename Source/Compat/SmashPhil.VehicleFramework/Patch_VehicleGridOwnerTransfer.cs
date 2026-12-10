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
public static class Patch_VehiclePathingSystem_SwapRegionManagerOwners
{
    private static readonly MethodInfo ClearCache =
        AccessTools.Method(typeof(VehicleReachability), "ClearCache", new[] { typeof(IntVec3) });

    public static void Postfix(VehiclePathingSystem __instance, VehicleDef fromVehicleDef, VehicleDef toVehicleDef)
    {
        VehicleRegionDirtyer dirtyer = __instance[toVehicleDef].VehicleRegionDirtyer;
        VehicleReachability reachability = __instance[toVehicleDef].VehicleReachability;
        Action<IntVec3> clearCache = ClearCache.CreateDelegate<Action<IntVec3>>(reachability);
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
public static class Patch_VehicleRegionDirtyer_NotifyWalkabilityChanged
{
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new(instructions);
        MethodInfo centeredOn = AccessTools.Method(typeof(CellRect), nameof(CellRect.CenteredOn),
            new[] { typeof(IntVec3), typeof(int) });
        int callAt = codes.FindIndex(code => code.Calls(centeredOn));
        if (callAt < 0 || callAt != codes.FindLastIndex(code => code.Calls(centeredOn)))
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_Vehicle_DirtyRadiusMissing", ULS_VehicleLocate.Site("VehicleRegionDirtyer.NotifyWalkabilityChanged", ULS_LogText.Fragment("ULS_Log_Frag_Vehicle_DirtyRadiusSite"))));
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
