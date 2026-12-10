using System.Collections.Generic;
using HarmonyLib;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimModelCapture
{
    [ULS_ScratchBuffer]
    private static List<(Mesh mesh, Matrix4x4 matrix, Material material)> sink;

    internal readonly ref struct Scope
    {
        private readonly List<(Mesh mesh, Matrix4x4 matrix, Material material)> was;
        private readonly ULS_DrawCapture.Scope directs;

        internal Scope(List<(Mesh mesh, Matrix4x4 matrix, Material material)> into)
        {
            was = sink;
            sink = into;
            directs = new ULS_DrawCapture.Scope(into);
        }

        public void Dispose()
        {
            directs.Dispose();
            sink = was;
        }
    }

    [ULS_PresentationPatch]
    [HarmonyPatch(typeof(DynamicModels), "Submit")]
    internal static class Patch_Submit
    {
        private static bool Prefix(List<DynamicModels.Part> parts, Matrix4x4 matrix)
        {
            if (sink == null)
            {
                return true;
            }

            if (parts != null)
            {
                foreach (DynamicModels.Part part in parts)
                {
                    if (!part.outline && !part.beam && part.mesh != null && part.material != null)
                    {
                        sink.Add((part.mesh, matrix, part.material));
                    }
                }
            }

            return false;
        }
    }
}
