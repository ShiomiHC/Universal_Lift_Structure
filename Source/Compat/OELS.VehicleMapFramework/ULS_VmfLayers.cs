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
    private static AccessTools.FieldRef<VehicleSectionLayerManager, Dictionary<Section, Dictionary<Type, SectionLayer[]>>> layers;

    private static float RestLift(Map map) => Simplified(map)
        ? (AltitudeLayer.Conduits.AltitudeFor() + AltitudeLayer.FloorCoverings.AltitudeFor()) / 2f - AltitudeLayer.Floor.AltitudeFor()
        : 0f;

    internal static void InstallLayers()
    {
        ULS_MapDrawing.RestLift = RestLift;
        var types = ULS_VisualBinding.StaticFieldRef<HashSet<Type>>(typeof(VehicleSectionLayerManager),
            "OrientedSectionLayerTypes", () => ULS_LogText.Report("ULS_Log_Warning_Visual_Vmf_GhostRotationMissing",
                Member("VehicleSectionLayerManager.OrientedSectionLayerTypes")));
        layers = ULS_VisualBinding.FieldRef<VehicleSectionLayerManager, Dictionary<Section, Dictionary<Type, SectionLayer[]>>>(
            "layersByRot", () => ULS_LogText.Report("ULS_Log_Warning_Visual_Vmf_LayerRotationMissing",
                Member("VehicleSectionLayerManager.layersByRot")));
        if (layers == null) return;
        ULS_MapDrawing.Wake = Wake;
        if (types == null) return;
        types().Add(typeof(SectionLayer_ULS_LoweredGhosts));
        ULS_MapDrawing.PrintRotation = PrintRotation;
    }

    private static Rot4 PrintRotation()
    {
        if (VehicleSectionLayerManager.CacheMode) return VehicleSectionLayerManager.RotForPrint;
        return ULS_MapDrawing.projectedMap is { } map && Projected(map) is { } vehicle
            ? (Current(map)?.rotation ?? vehicle.FullRotation).RotForVehicleDraw() : Rot4.North;
    }

    private static void Wake(Map map, Section section, SectionLayer layer)
    {
        if (!Simplified(map) || map.GetComponent<VehicleSectionLayerManager>() is not { } manager) return;
        var table = layers(manager);
        if (table == null || !table.TryGetValue(section, out var byType) ||
            !byType.TryGetValue(layer.GetType(), out var copies)) return;
        foreach (var copy in copies)
        {
            if (copy != null && copy != layer) copy.Dirty = true;
        }
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(VehiclePawnWithMap), "DrawModLayers", typeof(Section), typeof(Vector3), typeof(Rot8), typeof(float), typeof(VehicleSectionLayerManager))]
internal static class Patch_VmfLayers
{
    private static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(VehiclePawnWithMap), "DrawModLayers", [typeof(Section), typeof(Vector3), typeof(Rot8), typeof(float), typeof(VehicleSectionLayerManager)]) != null) return true;
        ULS_LogText.Report("ULS_Log_Warning_Visual_Vmf_LayersMissing", ULS_VmfMaps.Member("VehiclePawnWithMap.DrawModLayers"));
        return false;
    }

    private static void Postfix(Section __0, Vector3 __1, Rot8 __2, float __3, VehicleSectionLayerManager __4)
    {
        __4.DrawLayer(__0, typeof(SectionLayer_ULS_ControllerCover), __1, __2, __3);
        __4.DrawLayer(__0, typeof(SectionLayer_ULS_ControllerGlow), __1, __2, __3);
        __4.DrawLayer(__0, typeof(SectionLayer_ULS_WaterDeckUnderside), __1, __2, __3);
        if (__4.GetLayer(__0, typeof(SectionLayer_ULS_LoweredGhosts), __2) is SectionLayer_ULS_LoweredGhosts { Visible: true } ghosts)
        {
            ghosts.Poll();
            __4.DrawLayer(__0, typeof(SectionLayer_ULS_LoweredGhosts), __1, __2, __3);
        }
        if (__4.GetLayer(__0, typeof(SectionLayer_ULS_OverviewCellMarks), __2) is SectionLayer_ULS_OverviewCellMarks { Visible: true } marks)
        {
            marks.UpdateVisibility();
            __4.DrawLayer(__0, typeof(SectionLayer_ULS_OverviewCellMarks), __1, __2, __3);
        }
    }
}
