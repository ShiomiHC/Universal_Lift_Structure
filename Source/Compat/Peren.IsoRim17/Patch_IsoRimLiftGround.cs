using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimLiftGround
{
    private static readonly AccessTools.FieldRef<SectionLayer, Section> LayerSection =
        ULS_VisualBinding.FieldRef<SectionLayer, Section>("section",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_GroundCutSectionMissing",
                ULS_IsoRimLocate.Member("SectionLayer.section")));

    private static readonly CutRegion Shared = new();

    private static Map MapWithHoles(SectionLayer layer)
    {
        Map map = LayerSection == null ? null : LayerSection(layer)?.map;
        return map != null && (ULS_IsoRimLiftPresenter.Instance.Index.HasHoles(map) ||
                               View3D.Active && ULS_IsoRimLiftPresenter.Instance.RuinPits.HasPits(map) ||
                               ULS_IsoRimShipFlightHoles.HasTakeoffHoles(map))
            ? map
            : null;
    }

    internal enum GroundCut
    {
        Triangles,
        CellColours,
        Water
    }

    private static readonly (Type type, GroundCut cut)[] GroundLayers =
    {
        (typeof(SectionLayer_Terrain), GroundCut.Triangles),
        (typeof(SectionLayer_TerrainEdges), GroundCut.Triangles),
        (typeof(SectionLayer_TerrainScatter), GroundCut.Triangles),
        (typeof(SectionLayer_IsoRimSinkHoles), GroundCut.Triangles),
        (typeof(SectionLayer_Snow), GroundCut.CellColours),
        (typeof(SectionLayer_Sand), GroundCut.CellColours),
        (typeof(SectionLayer_IsoRimWater), GroundCut.Water)
    };

    internal static bool TryGetGroundCut(SectionLayer layer, out GroundCut cut)
    {
        foreach ((Type layerType, GroundCut layerCut) in GroundLayers)
        {
            if (layerType.IsInstanceOfType(layer))
            {
                cut = layerCut;
                return true;
            }
        }

        cut = default;
        return false;
    }

    internal static IEnumerable<MethodBase> RegenerateOf(GroundCut cut)
    {
        foreach ((Type type, GroundCut layerCut) in GroundLayers)
        {
            if (layerCut == cut)
            {
                yield return AccessTools.Method(type, nameof(SectionLayer.Regenerate));
            }
        }
    }

    internal static CutRegion CutLayer(SectionLayer layer)
    {
        Map map = MapWithHoles(layer);
        if (map == null)
        {
            return null;
        }

        Shared.Build(map);
        CutSubMeshes(layer.subMeshes, Shared);
        return Shared;
    }

    internal static void CutSubMeshes(List<LayerSubMesh> subMeshes, CutRegion region)
    {
        foreach (LayerSubMesh subMesh in subMeshes)
        {
            if (subMesh is not { finalized: true } || !region.Cut(subMesh))
            {
                continue;
            }

            subMesh.finalized = false;
            if (subMesh.tris.Count > 0)
            {
                subMesh.FinalizeMesh(MeshParts.All);
            }
        }
    }

    internal sealed class CutRegion
    {
        private const float Eps = 1e-5f;

        private readonly struct CutRect(float x0, float z0, float x1, float z1)
        {
            internal readonly float x0 = x0, z0 = z0, x1 = x1, z1 = z1;

            internal bool Contains(float x, float z)
            {
                return x > x0 && x < x1 && z > z0 && z < z1;
            }
        }

        private interface IVertexSink
        {
            int Add(int i0, int i1, int i2, Vector3 b);
        }

        private readonly struct SubMeshSink : IVertexSink
        {
            private readonly LayerSubMesh subMesh;
            private readonly bool colors, pollution, uvs, uvs2, normals;

            internal SubMeshSink(LayerSubMesh subMesh)
            {
                this.subMesh = subMesh;
                int n = subMesh.verts.Count;
                colors = subMesh.colors.Count == n;
                pollution = subMesh.pollution.Count == n;
                uvs = subMesh.uvs.Count == n;
                uvs2 = subMesh.uvsChannelTwo.Count == n;
                normals = subMesh.normals.Count == n;
            }

            public int Add(int i0, int i1, int i2, Vector3 b)
            {
                int index = subMesh.verts.Count;
                subMesh.verts.Add(Mix(subMesh.verts, i0, i1, i2, b));
                if (colors)
                {
                    Color32 c0 = subMesh.colors[i0], c1 = subMesh.colors[i1], c2 = subMesh.colors[i2];
                    subMesh.colors.Add(new Color32(MixByte(c0.r, c1.r, c2.r, b), MixByte(c0.g, c1.g, c2.g, b),
                        MixByte(c0.b, c1.b, c2.b, b), MixByte(c0.a, c1.a, c2.a, b)));
                }

                if (pollution)
                {
                    subMesh.pollution.Add(Mix(subMesh.pollution, i0, i1, i2, b));
                }

                if (uvs)
                {
                    subMesh.uvs.Add(Mix(subMesh.uvs, i0, i1, i2, b));
                }

                if (uvs2)
                {
                    subMesh.uvsChannelTwo.Add(Mix(subMesh.uvsChannelTwo, i0, i1, i2, b));
                }

                if (normals)
                {
                    subMesh.normals.Add(Mix(subMesh.normals, i0, i1, i2, b));
                }

                return index;
            }
        }

        private readonly struct WaveSink(List<Vector3> verts, List<Vector2> uvs) : IVertexSink
        {
            public int Add(int i0, int i1, int i2, Vector3 b)
            {
                int index = verts.Count;
                verts.Add(Mix(verts, i0, i1, i2, b));
                uvs.Add(uvs[i0] * b.x + uvs[i1] * b.y + uvs[i2] * b.z);
                return index;
            }
        }

        private readonly Dictionary<IntVec3, List<CutRect>> rectsByCell = new();
        private readonly HashSet<IntVec3> wholeCells = new();
        private readonly Stack<List<CutRect>> listPool = new();
        private readonly List<(IntVec3 cell, int k)> wellSides = new();
        private readonly List<IntVec3> pits = new();
        private readonly List<CutRect> near = new();
        private readonly List<int> appended = new();
        private readonly List<List<Vector3>> pieces = new();
        private readonly List<List<Vector3>> split = new();
        private readonly List<Vector3> piecePoints = new();
        private readonly List<int> pieceIndices = new();

        internal void BuildCells(List<IntVec3> cells)
        {
            Reset();
            foreach (IntVec3 cell in cells)
            {
                AddWholeCell(cell);
            }
        }

        internal void Build(Map map)
        {
            Reset();
            foreach (IntVec3 hole in ULS_IsoRimLiftPresenter.Instance.Index.HolesOf(map))
            {
                AddWholeCell(hole);
            }

            pits.Clear();
            if (View3D.Active)
            {
                ULS_IsoRimLiftPresenter.Instance.RuinPits.CollectPits(map, pits);
            }

            ULS_IsoRimShipFlightHoles.CollectTakeoffHoles(map, pits);
            foreach (IntVec3 pit in pits)
            {
                AddWholeCell(pit);
            }

            pits.Clear();

            wellSides.Clear();
            ULS_IsoRimLiftPresenter.Instance.ShaftFixtures.CollectWellSides(map, wellSides);
            if (wellSides.Count == 0)
            {
                return;
            }

            Model well = ULS_IsoRimControllerModel.Well;
            float band = MathF.Max(-well.minZ, well.maxZ) - 0.5f;
            foreach ((IntVec3 cell, int k) in wellSides)
            {
                IntVec3 neighbor = ULS_IsoRimShaft.Neighbor(cell, k);
                int x = cell.x, z = cell.z;
                CutRect rect = (neighbor.x - x, neighbor.z - z) switch
                {
                    (0, 1) => new CutRect(x, z + 1, x + 1, z + 1 + band),
                    (0, -1) => new CutRect(x, z - band, x + 1, z),
                    (1, 0) => new CutRect(x + 1, z, x + 1 + band, z + 1),
                    _ => new CutRect(x - band, z, x, z + 1)
                };
                Add(neighbor, rect);
            }
        }

        internal bool InWholeCell(Vector3 point)
        {
            return wholeCells.Contains(new IntVec3((int)MathF.Floor(point.x), 0, (int)MathF.Floor(point.z)));
        }

        private void Reset()
        {
            foreach (List<CutRect> list in rectsByCell.Values)
            {
                list.Clear();
                listPool.Push(list);
            }

            rectsByCell.Clear();
            wholeCells.Clear();
        }

        private void AddWholeCell(IntVec3 cell)
        {
            if (wholeCells.Add(cell))
            {
                Add(cell, new CutRect(cell.x, cell.z, cell.x + 1, cell.z + 1));
            }
        }

        private void Add(IntVec3 cell, CutRect rect)
        {
            if (!rectsByCell.TryGetValue(cell, out List<CutRect> list))
            {
                list = listPool.Count > 0 ? listPool.Pop() : new List<CutRect>();
                rectsByCell[cell] = list;
            }

            list.Add(rect);
        }

        internal bool Cut(LayerSubMesh subMesh)
        {
            SubMeshSink sink = new(subMesh);
            return Cut(subMesh.verts, subMesh.tris, ref sink);
        }

        internal bool Cut(List<Vector3> verts, List<Vector2> uvs, List<int> tris)
        {
            WaveSink sink = new(verts, uvs);
            return Cut(verts, tris, ref sink);
        }

        private bool Cut<TSink>(List<Vector3> verts, List<int> tris, ref TSink sink) where TSink : struct, IVertexSink
        {
            int count = tris.Count;
            int kept = 0;
            for (int i = 0; i + 2 < count; i += 3)
            {
                int i0 = tris[i], i1 = tris[i + 1], i2 = tris[i + 2];
                if (!CollectNear(verts[i0], verts[i1], verts[i2]) || !SplitAndDrop(verts[i0], verts[i1], verts[i2]))
                {
                    tris[kept] = i0;
                    tris[kept + 1] = i1;
                    tris[kept + 2] = i2;
                    kept += 3;
                    continue;
                }

                foreach (List<Vector3> piece in pieces)
                {
                    piecePoints.Clear();
                    pieceIndices.Clear();
                    foreach (Vector3 w in piece)
                    {
                        piecePoints.Add(Mix(verts, i0, i1, i2, w));
                        pieceIndices.Add(-1);
                    }

                    for (int j = 2; j < piece.Count; j++)
                    {
                        if (CentroidInRegion(piecePoints[0], piecePoints[j - 1], piecePoints[j]))
                        {
                            continue;
                        }

                        appended.Add(IndexOf(0, i0, i1, i2, piece, ref sink));
                        appended.Add(IndexOf(j - 1, i0, i1, i2, piece, ref sink));
                        appended.Add(IndexOf(j, i0, i1, i2, piece, ref sink));
                    }
                }
            }

            if (kept == count)
            {
                return false;
            }

            tris.RemoveRange(kept, count - kept);
            tris.AddRange(appended);
            appended.Clear();
            return true;
        }

        private int IndexOf<TSink>(int k, int i0, int i1, int i2, List<Vector3> piece, ref TSink sink)
            where TSink : struct, IVertexSink
        {
            if (pieceIndices[k] < 0)
            {
                pieceIndices[k] = sink.Add(i0, i1, i2, piece[k]);
            }

            return pieceIndices[k];
        }

        private bool CentroidInRegion(Vector3 a, Vector3 b, Vector3 c)
        {
            float x = (a.x + b.x + c.x) / 3f;
            float z = (a.z + b.z + c.z) / 3f;
            foreach (CutRect rect in near)
            {
                if (x >= rect.x0 && x <= rect.x1 && z >= rect.z0 && z <= rect.z1)
                {
                    return true;
                }
            }

            return false;
        }

        private bool CollectNear(Vector3 a, Vector3 b, Vector3 c)
        {
            near.Clear();
            float minX = MathF.Min(a.x, MathF.Min(b.x, c.x)), maxX = MathF.Max(a.x, MathF.Max(b.x, c.x));
            float minZ = MathF.Min(a.z, MathF.Min(b.z, c.z)), maxZ = MathF.Max(a.z, MathF.Max(b.z, c.z));
            for (int x = (int)MathF.Floor(minX); x <= (int)MathF.Floor(maxX); x++)
            {
                for (int z = (int)MathF.Floor(minZ); z <= (int)MathF.Floor(maxZ); z++)
                {
                    if (!rectsByCell.TryGetValue(new IntVec3(x, 0, z), out List<CutRect> list))
                    {
                        continue;
                    }

                    foreach (CutRect rect in list)
                    {
                        if (rect.x0 < maxX - Eps && rect.x1 > minX + Eps && rect.z0 < maxZ - Eps && rect.z1 > minZ + Eps)
                        {
                            near.Add(rect);
                        }
                    }
                }
            }

            return near.Count > 0;
        }

        private bool SplitAndDrop(Vector3 a, Vector3 b, Vector3 c)
        {
            pieces.Clear();
            pieces.Add(new List<Vector3> { new(1f, 0f, 0f), new(0f, 1f, 0f), new(0f, 0f, 1f) });
            foreach (CutRect rect in near)
            {
                SplitAll(a, b, c, true, rect.x0);
                SplitAll(a, b, c, true, rect.x1);
                SplitAll(a, b, c, false, rect.z0);
                SplitAll(a, b, c, false, rect.z1);
            }

            int before = pieces.Count;
            pieces.RemoveAll(piece =>
            {
                Vector3 centroid = Vector3.zero;
                foreach (Vector3 w in piece)
                {
                    centroid += a * w.x + b * w.y + c * w.z;
                }

                centroid /= piece.Count;
                foreach (CutRect rect in near)
                {
                    if (rect.Contains(centroid.x, centroid.z))
                    {
                        return true;
                    }
                }

                return false;
            });
            return pieces.Count != before;
        }

        private void SplitAll(Vector3 a, Vector3 b, Vector3 c, bool alongX, float value)
        {
            split.Clear();
            foreach (List<Vector3> piece in pieces)
            {
                bool below = false, above = false;
                foreach (Vector3 w in piece)
                {
                    float d = Coord(a, b, c, w, alongX) - value;
                    below |= d < -Eps;
                    above |= d > Eps;
                }

                if (!below || !above)
                {
                    split.Add(piece);
                    continue;
                }

                List<Vector3> low = new(), high = new();
                for (int i = 0; i < piece.Count; i++)
                {
                    Vector3 current = piece[i], next = piece[(i + 1) % piece.Count];
                    float dc = Coord(a, b, c, current, alongX) - value;
                    float dn = Coord(a, b, c, next, alongX) - value;
                    if (dc <= Eps)
                    {
                        low.Add(current);
                    }

                    if (dc >= -Eps)
                    {
                        high.Add(current);
                    }

                    if (dc < -Eps && dn > Eps || dc > Eps && dn < -Eps)
                    {
                        Vector3 cross = Vector3.Lerp(current, next, dc / (dc - dn));
                        low.Add(cross);
                        high.Add(cross);
                    }
                }

                split.Add(low);
                split.Add(high);
            }

            pieces.Clear();
            pieces.AddRange(split);
        }

        private static float Coord(Vector3 a, Vector3 b, Vector3 c, Vector3 w, bool alongX)
        {
            Vector3 p = a * w.x + b * w.y + c * w.z;
            return alongX ? p.x : p.z;
        }

        private static Vector3 Mix(List<Vector3> list, int i0, int i1, int i2, Vector3 b)
        {
            return list[i0] * b.x + list[i1] * b.y + list[i2] * b.z;
        }

        private static byte MixByte(byte v0, byte v1, byte v2, Vector3 b)
        {
            return (byte)Math.Clamp(MathF.Round(v0 * b.x + v1 * b.y + v2 * b.z), 0f, 255f);
        }
    }

    internal static void ClearCellColours(SectionLayer layer)
    {
        Map map = MapWithHoles(layer);
        if (map == null)
        {
            return;
        }

        Shared.Build(map);
        ClearCellColours(layer.subMeshes, Shared);
    }

    internal static void ClearCellColours(List<LayerSubMesh> subMeshes, CutRegion region)
    {
        foreach (LayerSubMesh subMesh in subMeshes)
        {
            if (subMesh is not { finalized: true })
            {
                continue;
            }

            List<Vector3> verts = subMesh.verts;
            List<Color32> colors = subMesh.colors;
            if (verts.Count == 0 || colors.Count != verts.Count || verts.Count % 9 != 0)
            {
                continue;
            }

            bool changed = false;
            for (int i = 0; i < verts.Count; i += 9)
            {
                if (!region.InWholeCell(verts[i + 8]))
                {
                    continue;
                }

                for (int j = i; j < i + 9; j++)
                {
                    Color32 color = colors[j];
                    color.a = 0;
                    colors[j] = color;
                }

                changed = true;
            }

            if (changed)
            {
                subMesh.finalized = false;
                subMesh.FinalizeMesh(MeshParts.Colors);
            }
        }
    }
}

[HarmonyPatch]
internal static class Patch_IsoRimLiftGround_CutTerrain
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        return ULS_IsoRimLiftGround.RegenerateOf(ULS_IsoRimLiftGround.GroundCut.Triangles);
    }

    private static void Postfix(SectionLayer __instance)
    {
        ULS_IsoRimLiftGround.CutLayer(__instance);
    }
}

[HarmonyPatch]
internal static class Patch_IsoRimLiftGround_ClearSnowSand
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        return ULS_IsoRimLiftGround.RegenerateOf(ULS_IsoRimLiftGround.GroundCut.CellColours);
    }

    private static void Postfix(SectionLayer __instance)
    {
        ULS_IsoRimLiftGround.ClearCellColours(__instance);
    }
}
