using System;
using System.Collections.Generic;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[StaticConstructorOnStartup]
internal static class ULS_IsoRimShaft
{
    internal enum WallPass
    {
        Base,
        Mark
    }

    internal const float WallTopDrop = 0.002f;

    private const float ShipEdgeInset = 0.002f;

    private const float DepthPlaneDrop = 0.003f;

    private const string WallTexturePath = "Things/Building/Linked/ULS_LiftShaft_InnerWall";

    internal static readonly Vector2[] Poly = { new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f) };
    private static readonly IntVec3[] Side = { IntVec3.South, IntVec3.East, IntVec3.North, IntVec3.West };

    private static readonly int[] ModelSide = { 2, 1, 0, 3 };

    private static readonly ULS_IsoRimLitMark wallMarks = new();
    private static Material wallMaterial;
    private static Material wallMark;
    private static Material depthMaterial;

    internal static IntVec3 Neighbor(IntVec3 cell, int k)
    {
        return cell + Side[k];
    }

    internal static int ModelSideOf(int k)
    {
        return ModelSide[k];
    }

    internal static void PrintWallSide(SectionLayer layer, IntVec3 cell, int k, float depth, float deckLift, WallPass pass)
    {
        if (!(depth > WallTopDrop))
        {
            return;
        }

        PrintWallFace(MeshWriter.Sub(layer, InnerWallMaterial(pass)), cell, k, depth, deckLift);
    }

    internal static Material InnerWallMaterial(WallPass pass)
    {
        wallMaterial ??= R3DMaterials.LitTexture(ContentFinder<Texture2D>.Get(WallTexturePath), "ULS_LiftShaft_InnerWall",
            Color.white, curve: 1);
        wallMark ??= wallMarks.MarkOf(wallMaterial);
        return pass == WallPass.Base ? wallMaterial : wallMark;
    }

    internal static void PrintFlatFace(SectionLayer layer, IntVec3 cell, int k, float outset, float bottom, float top,
        int startExtend, int endExtend, Color32 tint)
    {
        if (!(top > bottom))
        {
            return;
        }

        LayerSubMesh subMesh = MeshWriter.Sub(layer, InnerWallMaterial(WallPass.Base));
        float squash = View3D.Squash;
        Vector2 start = Poly[k];
        Vector2 end = Poly[(k + 1) % 4];
        Vector2 along = end - start;
        Vector2 outward = new Vector2(Side[k].x, Side[k].z) * outset;
        Vector2 a = start + outward - along * (outset * startExtend);
        Vector2 b = end + outward + along * (outset * endExtend);
        for (float segmentTop = top; segmentTop > bottom; segmentTop -= 1f)
        {
            float segmentBottom = Math.Max(bottom, segmentTop - 1f);
            float vBottom = 1f - (segmentTop - segmentBottom);
            float yBottom = segmentBottom / squash;
            float yTop = segmentTop / squash;
            MeshWriter.TexturedQuad(subMesh,
                new Vector3(cell.x + a.x, yBottom, cell.z + a.y),
                new Vector3(cell.x + a.x, yTop, cell.z + a.y),
                new Vector3(cell.x + b.x, yTop, cell.z + b.y),
                new Vector3(cell.x + b.x, yBottom, cell.z + b.y),
                new Vector2(0f, vBottom),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, vBottom),
                tint);
        }
    }

    internal static void PrintWellSegments(SectionLayer layer, Thing thing, IntVec3 cell, int k, float depth,
        float deckLift, bool openBack, ULS_IsoRimControllerModel.WellSlot slot, WallPass pass)
    {
        Material lit = R3DMaterials.Lit(0);
        LayerSubMesh basePass = MeshWriter.Sub(layer, lit);
        int startVerts = basePass.verts.Count;
        int startTris = basePass.tris.Count;
        int segments = 0;
        int expected = 0;
        for (float top = WallTopDrop; top < depth; top += 1f)
        {
            ULS_IsoRimControllerModel.WellSlot segmentSlot =
                segments == 0 ? slot : ULS_IsoRimControllerModel.WellSlot.None;
            ULS_IsoRimControllerModel.WriteWell(layer, thing, cell, ModelSide[k], deckLift - (segments + 1), openBack,
                segmentSlot);
            expected += ULS_IsoRimControllerModel.WellModel(openBack, segmentSlot).positions.Length;
            segments++;
        }

        int written = basePass.verts.Count - startVerts;
        if (written != expected)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_IsoRim_WellSegmentVertexCount", written,
                expected, segments));
        }

        if (!openBack)
        {
            ClampToShipEdge(thing.Map, cell, basePass.verts, startVerts);
        }

        if (pass == WallPass.Mark)
        {
            MoveToLitMark(layer, basePass, lit, startVerts, startTris);
        }
    }

    private static void ClampToShipEdge(Map map, IntVec3 cell, List<Vector3> verts, int start)
    {
        if (!OnSubstructure(map, cell))
        {
            return;
        }

        float minX = OnSubstructure(map, cell + IntVec3.West) ? float.NegativeInfinity : cell.x + ShipEdgeInset;
        float maxX = OnSubstructure(map, cell + IntVec3.East) ? float.PositiveInfinity : cell.x + 1 - ShipEdgeInset;
        float minZ = OnSubstructure(map, cell + IntVec3.South) ? float.NegativeInfinity : cell.z + ShipEdgeInset;
        float maxZ = OnSubstructure(map, cell + IntVec3.North) ? float.PositiveInfinity : cell.z + 1 - ShipEdgeInset;
        for (int i = start; i < verts.Count; i++)
        {
            Vector3 v = verts[i];
            v.x = Math.Clamp(v.x, minX, maxX);
            v.z = Math.Clamp(v.z, minZ, maxZ);
            verts[i] = v;
        }
    }

    private static bool OnSubstructure(Map map, IntVec3 cell)
    {
        return cell.InBounds(map) && map.terrainGrid.FoundationAt(cell) is { IsSubstructure: true };
    }

    internal static void CopyToLitMark(SectionLayer layer, LayerSubMesh basePass, Material baseMaterial, int startVerts,
        int startTris)
    {
        CopyRange(basePass, MeshWriter.Sub(layer, wallMarks.MarkOf(baseMaterial)), startVerts, startTris);
    }

    internal static void MoveToLitMark(SectionLayer layer, LayerSubMesh basePass, Material baseMaterial, int startVerts,
        int startTris)
    {
        CopyToLitMark(layer, basePass, baseMaterial, startVerts, startTris);
        TruncateChannel(basePass.colors, startVerts);
        TruncateChannel(basePass.pollution, startVerts);
        TruncateChannel(basePass.uvs, startVerts);
        TruncateChannel(basePass.uvsChannelTwo, startVerts);
        TruncateChannel(basePass.normals, startVerts);
        basePass.verts.RemoveRange(startVerts, basePass.verts.Count - startVerts);
        basePass.tris.RemoveRange(startTris, basePass.tris.Count - startTris);
    }

    private static void TruncateChannel<T>(List<T> channel, int start)
    {
        if (channel.Count > start)
        {
            channel.RemoveRange(start, channel.Count - start);
        }
    }

    private static void CopyRange(LayerSubMesh source, LayerSubMesh target, int startVerts, int startTris)
    {
        int count = source.verts.Count - startVerts;
        int targetStart = target.verts.Count;
        CopyChannel(target.colors, source.colors, startVerts, count, targetStart, "colors");
        CopyChannel(target.pollution, source.pollution, startVerts, count, targetStart, "pollution");
        CopyChannel(target.uvs, source.uvs, startVerts, count, targetStart, "uvs");
        CopyChannel(target.uvsChannelTwo, source.uvsChannelTwo, startVerts, count, targetStart, "uvsChannelTwo");
        CopyChannel(target.normals, source.normals, startVerts, count, targetStart, "normals");
        target.verts.AddRange(source.verts.GetRange(startVerts, count));
        for (int i = startTris; i < source.tris.Count; i++)
        {
            target.tris.Add(source.tris[i] - startVerts + targetStart);
        }
    }

    private static void CopyChannel<T>(List<T> target, List<T> source, int start, int count, int targetVerts,
        string channel)
    {
        if (source.Count == 0 && target.Count == 0)
        {
            return;
        }

        if (source.Count != start + count || target.Count != targetVerts)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_IsoRim_LitMarkChannelMismatch", channel,
                source.Count, start + count, target.Count, targetVerts));
        }

        target.AddRange(source.GetRange(start, count));
    }

    internal static void PrintDepthPlane(SectionLayer layer, IntVec3 cell)
    {
        depthMaterial ??= R3DMaterials.Make("IsoRimDepthPlane", "ULS_LiftDepthRing", 1990);
        float y = -DepthPlaneDrop / View3D.Squash;
        MeshWriter.Quad(MeshWriter.Sub(layer, depthMaterial),
            new Vector3(cell.x, y, cell.z),
            new Vector3(cell.x, y, cell.z + 1f),
            new Vector3(cell.x + 1f, y, cell.z + 1f),
            new Vector3(cell.x + 1f, y, cell.z),
            new Color32(255, 255, 255, 255));
    }

    private static void PrintWallFace(LayerSubMesh subMesh, IntVec3 cell, int k, float depth, float deckLift)
    {
        float squash = View3D.Squash;
        float lift = deckLift / squash;
        Vector2 a = Poly[k];
        Vector2 b = Poly[(k + 1) % 4];
        for (float top = WallTopDrop; top < depth; top += 1f)
        {
            float bottom = Math.Min(depth, top + 1f);
            float vBottom = 1f - (bottom - top);
            float yBottom = lift - bottom / squash;
            float yTop = lift - top / squash;
            MeshWriter.TexturedQuad(subMesh,
                new Vector3(cell.x + a.x, yBottom, cell.z + a.y),
                new Vector3(cell.x + a.x, yTop, cell.z + a.y),
                new Vector3(cell.x + b.x, yTop, cell.z + b.y),
                new Vector3(cell.x + b.x, yBottom, cell.z + b.y),
                new Vector2(0f, vBottom),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, vBottom),
                new Color32(255, 255, 255, 255));
        }
    }
}
