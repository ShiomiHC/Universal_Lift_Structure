using HarmonyLib;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[HarmonyPatch(typeof(Ghosts), "Draw", typeof(Mesh), typeof(Matrix4x4), typeof(Color))]
internal static class Patch_IsoRimGhostPrint
{
    private static bool Prefix(Mesh mesh, Matrix4x4 matrix, Color col)
    {
        SectionLayer layer = ULS_MeshDraw.printInto;
        if (layer == null)
        {
            return true;
        }

        ULS_LayerPrint.PrintMesh(layer, R3DMaterials.Ghost, mesh, matrix, col);
        return false;
    }
}
