using System;
using System.Collections.Generic;
using HarmonyLib;
using SmashTools;
using UnityEngine;
using VehicleMapFramework;
using Verse;

namespace Universal_Lift_Structure.Compat.WithVehicleMapFramework;

internal static partial class ULS_VmfMaps
{
    private sealed class Frame
    {
        internal int number;
        internal VehiclePawnWithMap vehicle;
        internal Matrix4x4 matrix;
        internal Rot8 rotation;
    }

    internal static void Install()
    {
        ULS_MapDrawing.Enter = Enter;
        ULS_MapDrawing.Drawn = map => Recorded(map) != null;
        ULS_MapDrawing.Mouse = () => VehicleMapUtility.CurrentMap;
    }

    internal static VehiclePawnWithMap Projected(Map map)
    {
        if (map.IsNonFocusedVehicleMapOf(out var vehicle)) return vehicle;
        var focus = FocusVehicleScope.FocusedVehicle;
        return focus?.CurrentLevel == map ? focus : null;
    }

    private static Matrix4x4 Transform(VehiclePawnWithMap vehicle) => Matrix4x4.TRS(
        Vector3.zero.ToBaseMapCoord(vehicle), vehicle.FullAngleQuat, new Vector3(1f, 1f.YOffset() - 0f.YOffset(), 1f));

    private static Frame Recorded(Map map) => map.GetComponent<ULS_ControllerGroupMapComponent>().projectedFrame is Frame frame &&
        frame.number >= RealTime.frameCount - 1 && frame.vehicle.CurrentLevel == map ? frame : null;

    private static Frame Current(Map map) =>
        Recorded(map) is { } frame && frame.number == RealTime.frameCount ? frame : null;

    internal static bool Record(VehiclePawnWithMap vehicle)
    {
        Map map = vehicle.CurrentLevel;
        if (map == null || Projected(map) != vehicle) return false;
        bool first = Current(map) == null;
        var owner = map.GetComponent<ULS_ControllerGroupMapComponent>();
        var frame = (Frame)(owner.projectedFrame ??= new Frame());
        frame.number = RealTime.frameCount;
        frame.vehicle = vehicle;
        frame.matrix = Transform(vehicle);
        frame.rotation = vehicle.FullRotation;
        return first;
    }

    internal static IDisposable Enter(Map map, bool native = false)
    {
        if (native) return new Scope(null, default);
        if (map == null || Projected(map) is not { } vehicle) return null;
        return new Scope(map, Current(map)?.matrix ?? Transform(vehicle));
    }

    private sealed class Scope : IDisposable
    {
        private readonly bool cache = VehiclePawnWithMapCache.CacheMode;
        private readonly ULS_DrawCompatHooks.MatrixProjector previous = ULS_DrawCompatHooks.ProjectMatrix;
        private readonly Func<Vector3, Vector3> point = ULS_MapDrawing.ProjectPoint;
        private readonly Action<List<IntVec3>, Color> edges = ULS_MapDrawing.FieldEdges;
        private readonly Map priorMap = ULS_MapDrawing.projectedMap;
        private readonly Matrix4x4 transform;

        internal Scope(Map map, Matrix4x4 matrix)
        {
            VehiclePawnWithMapCache.CacheMode = true;
            if (map == null) return;
            transform = matrix;
            ULS_MapDrawing.projectedMap = map;
            ULS_DrawCompatHooks.ProjectMatrix = Project;
            ULS_MapDrawing.ProjectPoint = matrix.MultiplyPoint3x4;
            ULS_MapDrawing.FieldEdges = (cells, color) => GenDrawOnVehicle.DrawFieldEdges(cells, color, map: map);
        }

        private bool Project(ref Matrix4x4 matrix)
        {
            matrix = transform * matrix;
            return true;
        }

        public void Dispose()
        {
            ULS_DrawCompatHooks.ProjectMatrix = previous;
            ULS_MapDrawing.ProjectPoint = point;
            ULS_MapDrawing.FieldEdges = edges;
            ULS_MapDrawing.projectedMap = priorMap;
            VehiclePawnWithMapCache.CacheMode = cache;
        }
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(VehiclePawnWithMap), "DrawVehicleMap", new Type[0])]
internal static class Patch_VmfFrame
{
    private static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(VehiclePawnWithMap), "DrawVehicleMap", Type.EmptyTypes) != null) return true;
        ULS_LogText.Report("ULS_Log_Warning_Visual_Vmf_OverlaysMissing", ULS_VmfMaps.Member("VehiclePawnWithMap.DrawVehicleMap"));
        return false;
    }

    private static void Postfix(VehiclePawnWithMap __instance)
    {
        if (ULS_VmfMaps.Record(__instance)) Patch_SelectionDrawer_DrawSelectionOverlays.DrawProjected(__instance.CurrentLevel);
    }
}
