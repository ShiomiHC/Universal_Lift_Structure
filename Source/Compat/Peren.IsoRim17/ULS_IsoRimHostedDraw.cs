using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimHostedDraw
{
    private static bool floorWas;

    private static Matrix4x4 matrixWas;

    internal static bool Begin(Thing host)
    {
        if (host is not { Spawned: true } || ULS_IsoRimLiftPresenter.Instance.PlateSurface.LiftOf(host) <= 0f)
        {
            return false;
        }

        floorWas = DrawHook.floor;
        matrixWas = DrawHook.floorMatrix;
        DrawHook.floor = true;
        DrawHook.floorMatrix = Floors.ExtraMatrix(host) * (floorWas ? matrixWas : Matrix4x4.identity);
        return true;
    }

    internal static void End()
    {
        DrawHook.floor = floorWas;
        DrawHook.floorMatrix = matrixWas;
    }
}
