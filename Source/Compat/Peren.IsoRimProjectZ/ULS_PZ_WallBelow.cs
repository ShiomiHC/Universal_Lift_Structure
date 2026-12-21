using System;
using System.Reflection;
using HarmonyLib;
using IsoRim;
using RimWorld;
using Verse;

using Api = ProjectZ.Api;

namespace Universal_Lift_Structure.Compat.WithIsoRimProjectZ;

internal static class ULS_PZ_WallBelow
{
    private const float HeightTolerance = 0.01f;

    private static readonly Func<Map, IntVec3, bool> ShapeReplaces = ResolveShapeReplaces();

    private static Func<Map, IntVec3, bool> ResolveShapeReplaces()
    {
        MethodInfo method = AccessTools.Method("IsoRim.WallShapes:Replaces", new[] { typeof(Map), typeof(IntVec3) });
        if (method == null)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_PZ_WallShapesMissing", ULS_LogLocate.Member(ULS_LogLocate.Mod("Peren.IsoRim17"), "WallShapes.Replaces"));
            return null;
        }

        return AccessTools.MethodDelegate<Func<Map, IntVec3, bool>>(method);
    }

    internal static bool Missing(Map map, IntVec3 c)
    {
        if (map == null || !Api.HasFloors(map) || Api.FloorOf(c, map) < 1)
        {
            return false;
        }

        IntVec3 below = Api.StackedCell(c, map, false);
        return !below.IsValid || !IsWallBelow(map, below);
    }

    internal static bool IsWallBelow(Map map, IntVec3 below)
    {
        if (!below.InBounds(map))
        {
            return false;
        }

        Building edifice = below.GetEdifice(map);
        if (edifice == null || edifice is Frame || edifice is Building_LiftController)
        {
            return false;
        }

        ThingForm form = Forms.For(edifice.def);
        return form != null && form.form == Form3D.Block && form.height >= View3D.WallHeight - HeightTolerance &&
               ShapeReplaces?.Invoke(map, below) != true;
    }

    internal static bool IsLiftColumn(Map map, IntVec3 below)
    {
        return SupportedController(map, below) != null;
    }

    internal static IntVec3 StackedCell(Map map, IntVec3 c, bool up) => Api.StackedCell(c, map, up);

    internal static Building_LiftController SupportedController(Map map, IntVec3 below)
    {
        if (map == null || !Api.HasFloors(map))
        {
            return null;
        }

        IntVec3 above = Api.StackedCell(below, map, true);
        if (!above.IsValid)
        {
            return null;
        }

        Building_LiftController controller = above.GetFirstThing<Building_LiftController>(map);
        return controller != null && IsWallBelow(map, below) ? controller : null;
    }
}
