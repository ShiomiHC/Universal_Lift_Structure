namespace Universal_Lift_Structure;

internal static class ULS_SunShadowSkip
{
    private const float DegenerateDoubleArea = 1e-4f;

    private const float GridEpsilon = 1e-3f;

    internal static Building NullIfInFlight(Building building)
    {
        return ULS_DrawSuppression.InFlight(building) ? null : building;
    }

    internal static int CullInFlight(LayerSubMesh subMesh, Map map, int fromTri)
    {
        List<int> tris = subMesh.tris;
        List<Vector3> verts = subMesh.verts;
        int write = fromTri * 3;
        int culled = 0;
        for (int read = fromTri * 3; read + 2 < tris.Count; read += 3)
        {
            Vector3 a = verts[tris[read]];
            Vector3 b = verts[tris[read + 1]];
            Vector3 c = verts[tris[read + 2]];
            if (OwnedByInFlight(map, a, b, c))
            {
                culled++;
                continue;
            }

            tris[write] = tris[read];
            tris[write + 1] = tris[read + 1];
            tris[write + 2] = tris[read + 2];
            write += 3;
        }

        if (culled == 0)
        {
            return 0;
        }

        tris.RemoveRange(write, tris.Count - write);
        subMesh.finalized = false;
        subMesh.FinalizeMesh(MeshParts.Verts | MeshParts.Tris | MeshParts.Colors);
        subMesh.mesh.bounds = new Bounds(Vector3.zero, new Vector3(1000f, 1000f, 1000f));
        return culled;
    }

    private static bool OwnedByInFlight(Map map, Vector3 a, Vector3 b, Vector3 c)
    {
        float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
        if (Math.Abs(area) >= DegenerateDoubleArea)
        {
            IntVec3 cell = new IntVec3((int)MathF.Floor((a.x + b.x + c.x) / 3f), 0,
                (int)MathF.Floor((a.z + b.z + c.z) / 3f));
            return InFlightAt(map, cell);
        }

        IntVec3 first;
        IntVec3 second;
        if (Math.Abs(a.x - b.x) < GridEpsilon && Math.Abs(a.x - c.x) < GridEpsilon)
        {
            int x = (int)MathF.Round(a.x);
            int z = (int)MathF.Floor(Math.Min(a.z, Math.Min(b.z, c.z)) + GridEpsilon);
            first = new IntVec3(x - 1, 0, z);
            second = new IntVec3(x, 0, z);
        }
        else
        {
            int z = (int)MathF.Round(a.z);
            int x = (int)MathF.Floor(Math.Min(a.x, Math.Min(b.x, c.x)) + GridEpsilon);
            first = new IntVec3(x, 0, z - 1);
            second = new IntVec3(x, 0, z);
        }

        float firstHeight = ShadowHeightAt(map, first);
        float secondHeight = ShadowHeightAt(map, second);
        if (firstHeight > secondHeight)
        {
            return InFlightAt(map, first);
        }

        if (secondHeight > firstHeight)
        {
            return InFlightAt(map, second);
        }

        return InFlightAt(map, first) || InFlightAt(map, second);
    }

    private static float ShadowHeightAt(Map map, IntVec3 cell)
    {
        return cell.InBounds(map) ? map.edificeGrid[cell]?.def.staticSunShadowHeight ?? 0f : 0f;
    }

    private static bool InFlightAt(Map map, IntVec3 cell)
    {
        return cell.InBounds(map) && map.edificeGrid[cell] is { } building && ULS_DrawSuppression.InFlight(building);
    }
}
