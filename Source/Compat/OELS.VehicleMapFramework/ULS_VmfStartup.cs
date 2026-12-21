using System;
using HarmonyLib;
using VehicleMapFramework;
using Verse;
using RimWorld.Planet;

namespace Universal_Lift_Structure.Compat.WithVehicleMapFramework;

[StaticConstructorOnStartup]
internal static class ULS_VmfStartup
{
    static ULS_VmfStartup()
    {
        ULS_LiftPresentation.SimplifiedMap = ULS_VmfMaps.Simplified;
        ULS_VmfMaps.Install();
        ULS_VmfMaps.InstallLayers();
        var harmony = new Harmony("shiomi.UniversalLiftStructure.VehicleMapFramework");
        var assembly = typeof(ULS_VmfStartup).Assembly;
        bool missing = AccessTools.DeclaredMethod(typeof(VehiclePawnWithMap), "Notify_MyMapRemoved", Type.EmptyTypes) == null ||
            AccessTools.DeclaredMethod(typeof(VehiclePawnWithMap), "Notify_AbandonedAtTile", [typeof(PlanetTile)]) == null ||
            Patch_VmfInteriorRemoval.Target == null;
        if (missing || AccessTools.DeclaredMethod(typeof(Thing), nameof(Thing.Destroy), [typeof(DestroyMode)]) == null ||
            AccessTools.DeclaredMethod(typeof(Game), nameof(Game.DeinitAndRemoveMap), [typeof(Map), typeof(bool)]) == null)
        {
            ULS_LogText.Report("ULS_Log_Error_Internal_Vmf_Removal", missing
                ? ULS_VmfMaps.Member("VehiclePawnWithMap.Notify_MyMapRemoved / Notify_AbandonedAtTile / RemoveVehicleMap")
                : ULS_LogLocate.VanillaMember("Thing.Destroy / Game.DeinitAndRemoveMap"));
        }
        else
        {
            harmony.PatchCategory(assembly, Patch_VmfRemoval.Category);
        }
        harmony.PatchAllUncategorized(assembly);
    }
}

internal static partial class ULS_VmfMaps
{
    internal static bool Simplified(Map map) => map.Parent is MapParent_Vehicle;

    internal static ULS_LogText.Part Member(string target) =>
        ULS_LogLocate.Member(ULS_LogLocate.Mod("OELS.VehicleMapFramework"), target);
}

internal static class ULS_VmfRemoval
{
    [ThreadStatic, ULS_ScratchBuffer] internal static Thing notifying;

    internal static int depth;

    [ULS_ScratchBuffer] internal static readonly System.Collections.Generic.List<VehiclePawnWithMap> pending = [];
}

[HarmonyPatchCategory(Category)]
[HarmonyPatch]
internal static class Patch_VmfRemoval
{
    internal const string Category = "ULS_VmfRemoval";

    private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(VehiclePawnWithMap), "Notify_MyMapRemoved", Type.EmptyTypes);
        yield return AccessTools.DeclaredMethod(typeof(VehiclePawnWithMap), "Notify_AbandonedAtTile", [typeof(PlanetTile)]);
    }

    private static void Prefix(Thing __instance, out Thing __state)
    {
        __state = ULS_VmfRemoval.notifying;
        ULS_VmfRemoval.notifying = __instance;
    }

    private static void Finalizer(Thing __state) => ULS_VmfRemoval.notifying = __state;
}

[HarmonyPatchCategory(Patch_VmfRemoval.Category)]
[HarmonyPatch(typeof(Thing), nameof(Thing.Destroy))]
internal static class Patch_VmfDiscardedDestroy
{
    private static bool Prefix(Thing __instance) => __instance != ULS_VmfRemoval.notifying || !__instance.Discarded;
}

[HarmonyPatchCategory(Patch_VmfRemoval.Category)]
[HarmonyPatch]
internal static class Patch_VmfInteriorRemoval
{
    internal static readonly System.Reflection.MethodInfo Target =
        AccessTools.DeclaredMethod(typeof(VehiclePawnWithMap), "RemoveVehicleMap", Type.EmptyTypes);

    private static System.Reflection.MethodBase TargetMethod() => Target;

    private static bool Prefix(VehiclePawnWithMap __instance)
    {
        if (ULS_VmfRemoval.depth == 0 || __instance != ULS_VmfRemoval.notifying) return true;
        if (!ULS_VmfRemoval.pending.Contains(__instance)) ULS_VmfRemoval.pending.Add(__instance);
        return false;
    }
}

[HarmonyPatchCategory(Patch_VmfRemoval.Category)]
[HarmonyPatch(typeof(Game), nameof(Game.DeinitAndRemoveMap))]
internal static class Patch_VmfOuterRemoval
{
    private static void Prefix() => ULS_VmfRemoval.depth++;

    private static void Finalizer()
    {
        if (--ULS_VmfRemoval.depth > 0) return;
        var pending = ULS_VmfRemoval.pending;
        while (pending.Count > 0)
        {
            VehiclePawnWithMap vehicle = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            Patch_VmfInteriorRemoval.Target.Invoke(vehicle, null);
        }
    }
}
