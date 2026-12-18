using System.Collections.Generic;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimLitMark
{
    private const string MarkDef = "ULS_IsoRimLitMark";
    private const string MarkTexDef = "ULS_IsoRimLitMarkTex";

    private static readonly int markPassId = Shader.PropertyToID("_MarkPass");
    private static readonly int mainTexStId = Shader.PropertyToID("_MainTex_ST");

    private readonly Dictionary<Material, Material> marks = new();

    private Material sharedPlain;
    private Material sharedTextured;

    internal bool CachesEmpty => marks.Count == 0 && sharedPlain == null && sharedTextured == null;

    internal void ClearCaches()
    {
        foreach (Material mark in marks.Values)
        {
            Object.Destroy(mark);
        }

        marks.Clear();
        if (sharedPlain != null)
        {
            Object.Destroy(sharedPlain);
            sharedPlain = null;
        }

        if (sharedTextured != null)
        {
            Object.Destroy(sharedTextured);
            sharedTextured = null;
        }
    }

    internal Material MarkOf(Material baseMaterial)
    {
        if (!marks.TryGetValue(baseMaterial, out Material mark))
        {
            bool textured = Textured(baseMaterial);
            mark = new Material(R3DMaterials.ShaderOf(textured ? MarkTexDef : MarkDef))
            {
                name = baseMaterial.name + "_ULSMark"
            };
            mark.SetFloat(markPassId, 1f);
            marks[baseMaterial] = mark;
            Sync(baseMaterial, mark);
        }
        else if (mark.mainTexture != baseMaterial.mainTexture)
        {
            Sync(baseMaterial, mark);
        }

        return mark;
    }

    internal Material SharedMarkOf(Material baseMaterial)
    {
        bool textured = Textured(baseMaterial);
        Material shared = textured ? sharedTextured : sharedPlain;
        if (shared != null)
        {
            return shared;
        }

        shared = new Material(R3DMaterials.ShaderOf(textured ? MarkTexDef : MarkDef))
        {
            name = textured ? "ULS_SharedMarkTex" : "ULS_SharedMark"
        };
        shared.SetFloat(markPassId, 1f);
        if (textured)
        {
            shared.mainTexture = BaseContent.WhiteTex;
            sharedTextured = shared;
        }
        else
        {
            sharedPlain = shared;
        }

        return shared;
    }

    private static bool Textured(Material baseMaterial)
    {
        return baseMaterial.mainTexture != null || baseMaterial.shader == R3DMaterials.ShaderOf("IsoRimSolidTex");
    }

    internal void Draw(Mesh mesh, Matrix4x4 matrix, Material baseMaterial)
    {
        ULS_MeshDraw.Draw(mesh, matrix, baseMaterial, ULS_ClipBuffer.None);
        ULS_MeshDraw.Draw(mesh, matrix, MarkOf(baseMaterial), ULS_ClipBuffer.None);
    }

    private static void Sync(Material baseMaterial, Material mark)
    {
        mark.mainTexture = baseMaterial.mainTexture;
        mark.SetVector(mainTexStId, baseMaterial.GetVector(mainTexStId));
        mark.SetColor("_Color", baseMaterial.color);
    }
}
