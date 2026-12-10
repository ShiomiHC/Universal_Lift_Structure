using System.Collections.Generic;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimSkyPlane
{
    private readonly Mesh[] meshes = new Mesh[2];
    private int current = -1;
    private int builtFrame = -1;
    private Map builtMap;
    private int builtWidth;
    private int builtRows;
    private readonly HashSet<IntVec3> builtHoles = new();

    [ULS_ScratchBuffer]
    private static readonly List<IntVec3> holeScratch = new();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> positionScratch = new();

    [ULS_ScratchBuffer]
    private static readonly List<int> triangleScratch = new();

    internal bool CachesEmpty => meshes[0] == null && meshes[1] == null && builtMap == null;

    internal void ClearCaches()
    {
        for (int i = 0; i < meshes.Length; i++)
        {
            meshes[i]?.Dispose();
            meshes[i] = null;
        }

        current = -1;
        builtFrame = -1;
        builtMap = null;
        builtHoles.Clear();
    }

    internal void ForgetMap(Map map)
    {
        if (ReferenceEquals(builtMap, map))
        {
            ClearCaches();
        }
    }

    internal void Resolve(Map map, ref Mesh plane)
    {
        ULS_IsoRimLiftIndex index = ULS_IsoRimLiftPresenter.Instance.Index;
        if (!index.HasHoles(map))
        {
            return;
        }

        IReadOnlyCollection<IntVec3> holes = index.HolesOf(map);
        int width = map.Size.x;
        int rows = Floors.DrawnRows(map);
        bool same = current >= 0 && ReferenceEquals(builtMap, map) && builtWidth == width && builtRows == rows &&
                    builtHoles.SetEquals(holes);
        if (!same && builtFrame != RealTime.frameCount)
        {
            Build(map, holes, width, rows);
        }

        if (current >= 0 && ReferenceEquals(builtMap, map))
        {
            plane = meshes[current];
        }
    }

    private void Build(Map map, IReadOnlyCollection<IntVec3> holes, int width, int rows)
    {
        builtMap = map;
        builtWidth = width;
        builtRows = rows;
        builtHoles.Clear();
        builtHoles.UnionWith(holes);
        builtFrame = RealTime.frameCount;

        holeScratch.Clear();
        foreach (IntVec3 cell in holes)
        {
            if (cell.x >= 0 && cell.x < width && cell.z >= 0 && cell.z < rows)
            {
                holeScratch.Add(cell);
            }
        }

        holeScratch.Sort((a, b) => a.z != b.z ? a.z.CompareTo(b.z) : a.x.CompareTo(b.x));
        positionScratch.Clear();
        triangleScratch.Clear();
        int rowCursor = 0;
        int i = 0;
        while (i < holeScratch.Count)
        {
            int z = holeScratch[i].z;
            AddQuad(0, rowCursor, width, z);
            int xCursor = 0;
            for (; i < holeScratch.Count && holeScratch[i].z == z; i++)
            {
                AddQuad(xCursor, z, holeScratch[i].x, z + 1);
                xCursor = holeScratch[i].x + 1;
            }

            AddQuad(xCursor, z, width, z + 1);
            rowCursor = z + 1;
        }

        AddQuad(0, rowCursor, width, rows);

        int next = current < 0 ? 0 : 1 - current;
        meshes[next] ??= ULS_EngineMeshWriter.NewMesh("ULS_SkyDepthPlane");
        ULS_EngineMeshWriter.Write(meshes[next], positionScratch, triangleScratch);
        current = next;
    }

    private static void AddQuad(int x0, int z0, int x1, int z1)
    {
        if (x1 <= x0 || z1 <= z0)
        {
            return;
        }

        int b = positionScratch.Count;
        positionScratch.Add(new Vector3(x0, 0f, z0));
        positionScratch.Add(new Vector3(x0, 0f, z1));
        positionScratch.Add(new Vector3(x1, 0f, z1));
        positionScratch.Add(new Vector3(x1, 0f, z0));
        triangleScratch.Add(b);
        triangleScratch.Add(b + 1);
        triangleScratch.Add(b + 2);
        triangleScratch.Add(b);
        triangleScratch.Add(b + 2);
        triangleScratch.Add(b + 3);
    }
}
