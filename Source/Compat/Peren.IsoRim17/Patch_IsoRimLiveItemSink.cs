using HarmonyLib;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[HarmonyPatch(typeof(LiveItems), nameof(LiveItems.Draw))]
internal static class Patch_IsoRimLiveItemSink
{
    internal readonly struct FloorState
    {
        internal readonly bool pushed;
        internal readonly bool floor;
        internal readonly Matrix4x4 matrix;

        internal FloorState(bool floor, Matrix4x4 matrix)
        {
            pushed = true;
            this.floor = floor;
            this.matrix = matrix;
        }
    }

    private static void Prefix(Thing t, out FloorState __state)
    {
        __state = default;
        if (t is not { Spawned: true } ||
            !ULS_IsoRimLiftPresenter.Instance.Index.TryGetContentRun(t, out ULS_GroupLiftRun run) ||
            run.contentInContainer ||
            !ULS_PlatformContentDraw.TryGetMapSideDisplacement(t.Map, run, out _, out Vector3 offset) ||
            offset == Vector3.zero)
        {
            return;
        }

        __state = new FloorState(DrawHook.floor, DrawHook.floorMatrix);
        DrawHook.floorMatrix = Matrix4x4.Translate(offset) * (DrawHook.floor ? DrawHook.floorMatrix : Matrix4x4.identity);
        DrawHook.floor = true;
    }

    private static void Finalizer(FloorState __state)
    {
        if (__state.pushed)
        {
            DrawHook.floor = __state.floor;
            DrawHook.floorMatrix = __state.matrix;
        }
    }
}
