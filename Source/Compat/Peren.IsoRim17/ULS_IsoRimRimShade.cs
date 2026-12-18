using System;
using System.Collections.Generic;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimRimShade
{
    internal readonly record struct Piece(IntVec3 cell, Vector3 a, Vector3 b, Vector3 c, Color32 ca, Color32 cb, Color32 cc);

    private const string MeshName = "uls_iso_rim_shade";

    private readonly ULS_IsoRimLiftPresenter presenter;
    private readonly List<Vector3> positions = new();
    private readonly List<Color32> colors = new();
    private readonly List<int> triangles = new();

    internal ULS_IsoRimRimShade(ULS_IsoRimLiftPresenter presenter)
    {
        this.presenter = presenter;
    }

    internal static List<Piece> Detach(SectionLayer host, HashSet<IntVec3> trayCells)
    {
        List<Piece> pieces = null;
        foreach (LayerSubMesh subMesh in host.subMeshes)
        {
            if (subMesh.material != R3DMaterials.GroundShadow)
            {
                continue;
            }

            List<int> tris = subMesh.tris;
            int kept = 0;
            for (int i = 0; i < tris.Count; i += 3)
            {
                int a = tris[i];
                int b = tris[i + 1];
                int c = tris[i + 2];
                IntVec3 cell = ((subMesh.verts[a] + subMesh.verts[b] + subMesh.verts[c]) / 3f).ToIntVec3();
                if (trayCells.Contains(cell))
                {
                    tris[kept++] = a;
                    tris[kept++] = b;
                    tris[kept++] = c;
                    continue;
                }

                pieces ??= new List<Piece>();
                pieces.Add(new Piece(cell, subMesh.verts[a], subMesh.verts[b], subMesh.verts[c], subMesh.colors[a],
                    subMesh.colors[b], subMesh.colors[c]));
            }

            tris.RemoveRange(kept, tris.Count - kept);
        }

        return pieces;
    }

    internal void Draw(ULS_GroupDrawContext context, CellRect viewRect)
    {
        if (!IsoRimMod.Settings.groundShadows || ULS_MeshDraw.AnchorAboveView ||
            !presenter.states.TryGetValue(context.run, out ULS_IsoRimRunState state))
        {
            return;
        }

        Map map = context.map;
        CellRect wholeMap = CellRect.WholeMap(map);
        ulong key = 14695981039346656037UL;
        bool any = false;
        CellRect drawn = default;
        for (int i = 0; i < context.StructureCount; i++)
        {
            ULS_GroupDrawStructure item = context.StructureAt(i);
            if (!Drawable(context, state, item, wholeMap, out List<Piece> pieces))
            {
                continue;
            }

            key = (key ^ (ulong)(uint)item.structure.thingIDNumber) * 1099511628211UL;
            foreach (Piece piece in pieces)
            {
                key = (key ^ (presenter.Index.IsHole(map, piece.cell) ? 1UL : 2UL)) * 1099511628211UL;
            }

            CellRect reach = item.drawBounds.ExpandedBy(1);
            drawn = any ? drawn.Encapsulate(reach) : reach;
            any = true;
        }

        if (key != state.rimShadeKey)
        {
            Rebuild(context, state, wholeMap);
            state.rimShadeKey = key;
        }

        if (!any || !drawn.Overlaps(viewRect))
        {
            return;
        }

        using (new ULS_IsoRimLiftScope(0f))
        {
            foreach ((float height, Mesh mesh) in state.rimShade)
            {
                int level = ULS_IsoRimPlatformDraw.ShadeLevel((height - context.platformWellDepth) / height);
                if (level > 0)
                {
                    ULS_IsoRimLiftBake.DrawPart(mesh, Matrix4x4.identity, ULS_IsoRimPlatformDraw.ShadeMaterial(level));
                }
            }
        }
    }

    private static bool Drawable(ULS_GroupDrawContext context, ULS_IsoRimRunState state, ULS_GroupDrawStructure item,
        CellRect wholeMap, out List<Piece> pieces)
    {
        pieces = state.bakes.TryGetValue(item.structure, out ULS_IsoRimLiftBake.Baked baked) ? baked?.rimShade : null;
        return pieces != null && state.heights.TryGetValue(item.structure, out float height) && height > 0f &&
               ULS_GroupLiftDraw.ThingDrawable(context.map, item.structure.def, item.drawCell, item.drawBounds, wholeMap);
    }

    private void Rebuild(ULS_GroupDrawContext context, ULS_IsoRimRunState state, CellRect wholeMap)
    {
        Dispose(state);
        SortedSet<float> heights = new SortedSet<float>();
        for (int i = 0; i < context.StructureCount; i++)
        {
            ULS_GroupDrawStructure item = context.StructureAt(i);
            if (Drawable(context, state, item, wholeMap, out _))
            {
                heights.Add(state.heights[item.structure]);
            }
        }

        foreach (float height in heights)
        {
            positions.Clear();
            colors.Clear();
            triangles.Clear();
            for (int i = 0; i < context.StructureCount; i++)
            {
                ULS_GroupDrawStructure item = context.StructureAt(i);
                if (!Drawable(context, state, item, wholeMap, out List<Piece> pieces) ||
                    state.heights[item.structure] != height)
                {
                    continue;
                }

                foreach (Piece piece in pieces)
                {
                    if (!presenter.Index.IsHole(context.map, piece.cell))
                    {
                        Append(piece);
                    }
                }
            }

            if (triangles.Count == 0)
            {
                continue;
            }

            Mesh mesh = ULS_EngineMeshWriter.NewMesh(MeshName);
            ULS_EngineMeshWriter.Write(mesh, positions, triangles, colors: colors);
            state.rimShade.Add((height, mesh));
        }
    }

    private void Append(in Piece piece)
    {
        int start = positions.Count;
        positions.Add(piece.a);
        positions.Add(piece.b);
        positions.Add(piece.c);
        colors.Add(piece.ca);
        colors.Add(piece.cb);
        colors.Add(piece.cc);
        triangles.Add(start);
        triangles.Add(start + 1);
        triangles.Add(start + 2);
    }

    internal static void Dispose(ULS_IsoRimRunState state)
    {
        foreach ((float _, Mesh mesh) in state.rimShade)
        {
            mesh.Dispose();
        }

        state.rimShade.Clear();
        state.rimShadeKey = 0UL;
    }
}
