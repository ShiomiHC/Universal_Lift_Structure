using HarmonyLib;
using Vehicles;
using Verse;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

[HarmonyPatch(typeof(TargetingHelper), nameof(TargetingHelper.TargetMeetsRequirements),
    new[] { typeof(VehicleTurret), typeof(IntVec3), typeof(LocalTargetInfo), typeof(IntVec3) },
    new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out })]
internal static class Patch_VehicleTrayShots
{
    internal static void Postfix(VehicleTurret turret, LocalTargetInfo target, ref bool __result)
    {
        if (__result && turret.ProjectileDef?.projectile?.flyOverhead != true &&
            ULS_TrayShots.Blocks(turret.vehicle, turret.vehicle.Position, target))
        {
            __result = false;
        }
    }
}

[HarmonyPatch(typeof(CompVehicleTurrets.TurretData), nameof(CompVehicleTurrets.TurretData.CanTarget), MethodType.Getter)]
internal static class Patch_VehicleQueuedTrayShots
{
    internal static void Postfix(CompVehicleTurrets.TurretData __instance, ref bool __result)
    {
        VehicleTurret turret = __instance.turret;
        Patch_VehicleTrayShots.Postfix(turret, turret.targetInfo, ref __result);
    }
}
