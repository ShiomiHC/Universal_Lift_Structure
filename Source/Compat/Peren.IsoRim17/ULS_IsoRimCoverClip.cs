using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimCoverClip
{
    internal const string MeshName = "uls_isorim_cover_close";

    internal static void Append(ULS_IsoRimLiftBake.Baked baked, List<LayerSubMesh> into, Vector3 offset, bool alongX,
        float bound)
    {
        Span<int> polygon = stackalloc int[4];
        foreach (LayerSubMesh source in baked.SubMeshes)
        {
            LayerSubMesh target = null;
            foreach (LayerSubMesh candidate in into)
            {
                if (candidate.material == source.material)
                {
                    target = candidate;
                    break;
                }
            }

            if (target == null)
            {
                target = new LayerSubMesh(ULS_EngineMeshWriter.NewMesh(MeshName), source.material);
                into.Add(target);
            }

            List<int> tris = source.tris;
            for (int t = 0; t + 2 < tris.Count; t += 3)
            {
                int count = 0;
                for (int k = 0; k < 3; k++)
                {
                    int a = tris[t + k], b = tris[t + (k + 1) % 3];
                    float da = Over(source.verts[a], offset, alongX, bound);
                    float db = Over(source.verts[b], offset, alongX, bound);
                    if (da <= 0f)
                    {
                        polygon[count++] = Add(target, source, a, a, 0f, offset);
                    }

                    if (da <= 0f != db <= 0f)
                    {
                        polygon[count++] = Add(target, source, a, b, da / (da - db), offset);
                    }
                }

                for (int k = 1; k + 1 < count; k++)
                {
                    target.tris.Add(polygon[0]);
                    target.tris.Add(polygon[k]);
                    target.tris.Add(polygon[k + 1]);
                }
            }
        }
    }

    private static float Over(Vector3 vert, Vector3 offset, bool alongX, float bound)
    {
        return (alongX ? vert.x + offset.x : vert.z + offset.z) - bound;
    }

    private static int Add(LayerSubMesh target, LayerSubMesh source, int a, int b, float f, Vector3 offset)
    {
        int count = source.verts.Count;
        target.verts.Add(Vector3.Lerp(source.verts[a], source.verts[b], f) + offset);
        if (source.colors.Count == count)
        {
            target.colors.Add(Color32.Lerp(source.colors[a], source.colors[b], f));
        }

        if (source.uvs.Count == count)
        {
            target.uvs.Add(Vector3.Lerp(source.uvs[a], source.uvs[b], f));
        }

        if (source.uvsChannelTwo.Count == count)
        {
            target.uvsChannelTwo.Add(Vector3.Lerp(source.uvsChannelTwo[a], source.uvsChannelTwo[b], f));
        }

        if (source.normals.Count == count)
        {
            target.normals.Add(Vector3.Lerp(source.normals[a], source.normals[b], f));
        }

        if (source.pollution.Count == count)
        {
            target.pollution.Add(Vector3.Lerp(source.pollution[a], source.pollution[b], f));
        }

        return target.verts.Count - 1;
    }
}
