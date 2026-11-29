using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Vehicles;
using Vehicles.Rendering;
using Verse;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

[HarmonyPatch(typeof(VehiclePawn), nameof(VehiclePawn.DynamicDrawPhaseAt))]
internal static class Patch_VehiclePawn_PlatformSink
{
    private static void Prefix(VehiclePawn __instance, DrawPhase phase, ref Vector3 drawLoc)
    {
        if (phase != DrawPhase.EnsureInitialized && ULS_PlatformPawnDraw.TryGet(__instance, out ULS_PlatformPawnDraw.Entry entry))
        {
            drawLoc.z -= entry.sink;
            drawLoc += entry.Offset;
        }
    }
}

[HarmonyPatch(typeof(VehicleDrawTracker), nameof(VehicleDrawTracker.DynamicDrawPhaseAt))]
internal static class Patch_VehicleDrawTracker_PlatformScope
{
    private static bool Prefix(DrawPhase phase, VehiclePawn ___vehicle, out bool __state)
    {
        __state = false;
        if (phase != DrawPhase.Draw)
        {
            return true;
        }

        if (ULS_PlatformPawnDraw.TryGet(___vehicle, out ULS_PlatformPawnDraw.Entry entry))
        {
            if (ULS_VehiclePlatformDrawTranspiler.PlatformClipRewrite.Missing &&
                ULS_VehiclePlatformDrawTranspiler.PlatformClipRewrite.Suppresses(entry.clip || entry.Displaces))
            {
                return false;
            }

            ULS_PlatformPawnDraw.PushPlaced(___vehicle, entry);
            __state = true;
        }
        else if (___vehicle.Spawned && ULS_Utility.TryGetControllerAt(___vehicle.Map, ___vehicle.Position, out _))
        {
            ULS_PlatformPawnDraw.PushPlaced(___vehicle, ULS_PlatformPawnDraw.Entry.Unclipped(0f));
            __state = true;
        }

        return true;
    }

    private static void Finalizer(bool __state)
    {
        if (__state)
        {
            ULS_PlatformPawnDraw.Pop();
        }
    }
}

[ULS_PresentationPatch(typeof(ULS_VehiclePlatformDrawTranspiler), nameof(ULS_VehiclePlatformDrawTranspiler.PlatformClipRewrite))]
[HarmonyPatch(typeof(VehicleRenderer), "Draw")]
internal static class Patch_VehicleRenderer_PlatformClip
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_VehiclePlatformDrawTranspiler.Placement(instructions, generator, "VehicleRenderer.Draw", allMatches: false);
    }
}

[ULS_PresentationPatch(typeof(ULS_VehiclePlatformDrawTranspiler), nameof(ULS_VehiclePlatformDrawTranspiler.PlatformClipRewrite))]
[HarmonyPatch(typeof(GraphicOverlay), "Draw")]
internal static class Patch_GraphicOverlay_PlatformClip
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_VehiclePlatformDrawTranspiler.Placement(instructions, generator, "GraphicOverlay.Draw", allMatches: false);
    }
}

[ULS_PresentationPatch(typeof(ULS_VehiclePlatformDrawTranspiler), nameof(ULS_VehiclePlatformDrawTranspiler.PlatformClipRewrite))]
[HarmonyPatch(typeof(VehicleTurret), "Draw")]
internal static class Patch_VehicleTurret_PlatformClip
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_VehiclePlatformDrawTranspiler.Placement(instructions, generator, "VehicleTurret.Draw", allMatches: true);
    }
}

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch(typeof(TimedExplosion), "Draw")]
internal static class Patch_TimedExplosion_PlatformClip
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    private static bool Prefix()
    {
        return !Fallback.Missing || !Fallback.Suppresses(ULS_PlatformPawnDraw.WouldRewrite(applySink: false));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_PlatformPawnDrawTranspiler.Rewrite(instructions, generator, ULS_VehicleLocate.Source, "TimedExplosion.Draw",
            new[] { typeof(Mesh), typeof(Matrix4x4), typeof(Material), typeof(int) }, Fallback, placement: false,
            applySink: false);
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(PawnRenderer), "ParallelGetPreRenderResults")]
internal static class Patch_VehicleRider_DisableCache
{
    public static bool Prepare()
    {
        MethodInfo method = AccessTools.Method(typeof(PawnRenderer), "ParallelGetPreRenderResults");
        if (method == null || AccessTools.Field(typeof(PawnRenderer), "pawn") == null ||
            !method.GetParameters().Any(parameter => parameter.Name == "disableCache"))
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_Vehicle_RiderCacheMissing", ULS_LogLocate.VanillaMember("PawnRenderer.ParallelGetPreRenderResults / pawn / disableCache"));
            return false;
        }

        return true;
    }

    private static void Prefix(Pawn ___pawn, ref bool disableCache)
    {
        if (___pawn.ParentHolder is VehicleRoleHandler { vehicle: { } vehicle } &&
            ULS_PlatformPawnDraw.TryGet(vehicle, out _))
        {
            disableCache = true;
        }
    }
}

internal static class ULS_VehiclePlatformDrawTranspiler
{
    internal static readonly ULS_PresentationFallback PlatformClipRewrite = new ULS_PresentationFallback();

    private static readonly Type[] PlacementDrawMesh =
    {
        typeof(Mesh), typeof(Vector3), typeof(Quaternion), typeof(Material), typeof(int)
    };

    internal static IEnumerable<CodeInstruction> Placement(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator, string targetName, bool allMatches)
    {
        return ULS_PlatformPawnDrawTranspiler.Rewrite(instructions, generator, ULS_VehicleLocate.Source, targetName, PlacementDrawMesh, PlatformClipRewrite,
            placement: true, applySink: false, bakeSunCast: false, allMatches: allMatches, unredirected: true);
    }
}
