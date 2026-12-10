namespace Universal_Lift_Structure;

internal static class ULS_SunShadowCellDigest
{
    private const float Tolerance = 1e-3f;

    internal static bool Compute(Section section, SectionLayer layer, ulong[] digest)
    {
        Array.Clear(digest);
        int baseX = section.botLeft.x;
        int baseZ = section.botLeft.z;
        foreach (LayerSubMesh subMesh in layer.subMeshes)
        {
            if (subMesh.material != MatBases.SunShadow || subMesh.disabled)
            {
                continue;
            }

            List<Vector3> verts = subMesh.verts;
            List<Color32> colors = subMesh.colors;
            List<int> tris = subMesh.tris;
            bool hasColors = colors.Count == verts.Count;
            for (int t = 0; t + 2 < tris.Count; t += 3)
            {
                Vector3 a = verts[tris[t]];
                Vector3 b = verts[tris[t + 1]];
                Vector3 c = verts[tris[t + 2]];
                float minX = Math.Min(a.x, Math.Min(b.x, c.x));
                float minZ = Math.Min(a.z, Math.Min(b.z, c.z));
                float maxX = Math.Max(a.x, Math.Max(b.x, c.x));
                float maxZ = Math.Max(a.z, Math.Max(b.z, c.z));
                int x = Math.Min((int)MathF.Floor(minX + Tolerance) - baseX, Section.Size - 1);
                int z = Math.Min((int)MathF.Floor(minZ + Tolerance) - baseZ, Section.Size - 1);
                if (x < 0 || z < 0 || maxX > baseX + x + 1 + Tolerance || maxZ > baseZ + z + 1 + Tolerance)
                {
                    return false;
                }

                ulong hash = digest[x * Section.Size + z];
                hash = Mix(hash, a);
                hash = Mix(hash, b);
                hash = Mix(hash, c);
                if (hasColors)
                {
                    hash = Mix(hash, (ulong)colors[tris[t]].a << 16 | (ulong)colors[tris[t + 1]].a << 8 |
                                     colors[tris[t + 2]].a);
                }

                digest[x * Section.Size + z] = hash == 0 ? 1 : hash;
            }
        }

        return true;
    }

    internal static CellRect Changed(Section section, ulong[] previous, ulong[] current)
    {
        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
        for (int x = 0; x < Section.Size; x++)
        {
            for (int z = 0; z < Section.Size; z++)
            {
                int index = x * Section.Size + z;
                if (previous[index] == current[index])
                {
                    continue;
                }

                minX = Math.Min(minX, x);
                minZ = Math.Min(minZ, z);
                maxX = Math.Max(maxX, x);
                maxZ = Math.Max(maxZ, z);
            }
        }

        return minX == int.MaxValue
            ? CellRect.Empty
            : CellRect.FromLimits(section.botLeft.x + minX, section.botLeft.z + minZ, section.botLeft.x + maxX,
                section.botLeft.z + maxZ);
    }

    private static ulong Mix(ulong hash, Vector3 v)
    {
        hash = Mix(hash, BitConverter.SingleToUInt32Bits(v.x));
        hash = Mix(hash, BitConverter.SingleToUInt32Bits(v.y));
        return Mix(hash, BitConverter.SingleToUInt32Bits(v.z));
    }

    private static ulong Mix(ulong hash, ulong value)
    {
        return (hash ^ value) * 1099511628211UL + 0x9E3779B97F4A7C15UL;
    }
}
