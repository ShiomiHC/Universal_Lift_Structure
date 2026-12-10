using Universal_Lift_Structure;
using Vehicles;
using Verse;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

[StaticConstructorOnStartup]
internal static class ULS_VehicleStartup
{
    private const string HarmonyId = "shiomi.UniversalLiftStructure.Vehicles";

    static ULS_VehicleStartup()
    {
        ULS_VehicleCompat.Bind();
        ULS_LoweredThingWorker.Register(typeof(VehiclePawn), new ULS_VehicleLoweredThingWorker());

        var harmony = new HarmonyLib.Harmony(HarmonyId);
        var assembly = typeof(ULS_VehicleStartup).Assembly;
        if (ULS_VehiclePortalRegions.Probe())
        {
            harmony.PatchCategory(assembly, ULS_VehiclePortalRegions.Category);
        }

        if (ULS_VehicleRegionRepair.Probe() && ULS_VehicleMod.Settings.repairRegionUpdates)
        {
            harmony.PatchCategory(assembly, ULS_VehicleRegionRepair.Category);
        }

        harmony.PatchAllUncategorized(assembly);
    }
}
