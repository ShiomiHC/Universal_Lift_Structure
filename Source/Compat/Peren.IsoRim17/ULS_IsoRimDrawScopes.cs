using IsoRim;
using UnityEngine;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal readonly ref struct ULS_IsoRimLiftScope
{
    private readonly float was;

    internal ULS_IsoRimLiftScope(float height)
    {
        was = ULS_IsoRimCompat.DrawLift;
        ULS_IsoRimCompat.DrawLift = height;
    }

    public void Dispose()
    {
        ULS_IsoRimCompat.DrawLift = was;
    }
}

internal readonly ref struct ULS_IsoRimFloorScope
{
    private readonly bool floorWas;
    private readonly Matrix4x4 matrixWas;

    internal ULS_IsoRimFloorScope(Matrix4x4 matrix)
    {
        floorWas = DrawHook.floor;
        matrixWas = DrawHook.floorMatrix;
        DrawHook.floor = true;
        DrawHook.floorMatrix = matrix * (floorWas ? matrixWas : Matrix4x4.identity);
    }

    public void Dispose()
    {
        DrawHook.floor = floorWas;
        DrawHook.floorMatrix = matrixWas;
    }
}
