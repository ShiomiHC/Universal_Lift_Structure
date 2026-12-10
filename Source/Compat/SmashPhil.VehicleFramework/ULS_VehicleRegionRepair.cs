using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Universal_Lift_Structure;
using Vehicles;
using Verse;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

internal static class ULS_VehicleRegionRepair
{
    internal const string Category = "ULS.Vehicles.RegionRepair";

    private static bool membersFound;

    private static bool radiusSiteFound;

    internal static MethodInfo ClearCache { get; private set; }

    internal static bool Attachable => membersFound && radiusSiteFound;

    internal static bool Probe()
    {
        ClearCache = AccessTools.Method(typeof(VehicleReachability), "ClearCache", new[] { typeof(IntVec3) });
        MethodInfo notify = AccessTools.Method(typeof(VehicleRegionDirtyer), "NotifyWalkabilityChanged", new[] { typeof(IntVec3) });
        string missing = ULS_VehicleProbe.FirstMissing(
            ("VehicleReachability.ClearCache", ClearCache != null),
            ("VehicleRegionDirtyer.NotifyWalkabilityChanged", notify != null),
            ("VehiclePathingSystem.SwapRegionManagerOwners", ULS_VehicleProbe.HasParameters(
                AccessTools.Method(typeof(VehiclePathingSystem), "SwapRegionManagerOwners"), "fromVehicleDef", "toVehicleDef")),
            ("VehicleRegionDirtyer.PostInit", AccessTools.Method(typeof(VehicleRegionDirtyer), "PostInit") != null),
            ("VehicleReachability.PostInit", AccessTools.Method(typeof(VehicleReachability), "PostInit") != null),
            ("VehiclePathGrid.OnWalkabilityChanged", typeof(VehiclePathGrid).GetEvent("OnWalkabilityChanged") != null),
            ("VehicleRegionDirtyer.CreatedFor", AccessTools.PropertyGetter(typeof(VehicleRegionDirtyer), "CreatedFor") != null),
            ("VehicleDef.MaxLength", AccessTools.PropertyGetter(typeof(VehicleDef), "MaxLength") != null ||
                                     AccessTools.Field(typeof(VehicleDef), "MaxLength") != null));
        membersFound = missing == null;
        if (!membersFound)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_Vehicle_RegionRepairMissing", ULS_VehicleLocate.Member(missing));
            return false;
        }

        RecordRadiusSite(FindRadiusSite(PatchProcessor.GetOriginalInstructions(notify)) >= 0);
        return Attachable;
    }

    internal static int FindRadiusSite(List<CodeInstruction> codes)
    {
        MethodInfo centeredOn = AccessTools.Method(typeof(CellRect), nameof(CellRect.CenteredOn),
            new[] { typeof(IntVec3), typeof(int) });
        int callAt = codes.FindIndex(code => code.Calls(centeredOn));
        return callAt == codes.FindLastIndex(code => code.Calls(centeredOn)) ? callAt : -1;
    }

    internal static void RecordRadiusSite(bool found)
    {
        radiusSiteFound = found;
        if (!found)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_Vehicle_DirtyRadiusMissing", ULS_VehicleLocate.Site("VehicleRegionDirtyer.NotifyWalkabilityChanged", ULS_LogText.Fragment("ULS_Log_Frag_Vehicle_DirtyRadiusSite")));
        }
    }
}

internal static class ULS_VehicleProbe
{
    internal static string FirstMissing(params (string member, bool found)[] members) =>
        members.FirstOrDefault(entry => !entry.found).member;

    internal static bool HasParameters(MethodBase method, params string[] names) =>
        method != null && names.All(name => method.GetParameters().Any(parameter => parameter.Name == name));
}
