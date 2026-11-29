namespace Universal_Lift_Structure;

internal static class ULS_LayerPrint
{
    [ULS_ScratchBuffer]
    private static readonly List<Vector3> Verts = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector2> Uvs = new List<Vector2>();

    [ULS_ScratchBuffer]
    private static readonly List<int> Tris = new List<int>();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> Colors = new List<Color32>();

    internal static void PrintMesh(SectionLayer layer, Material material, Mesh mesh, Vector3 offset)
    {
        LayerSubMesh subMesh = Read(layer, material, mesh, out int baseIndex);
        for (int i = 0; i < Verts.Count; i++)
        {
            subMesh.verts.Add(Verts[i] + offset);
        }

        Append(subMesh, baseIndex);
    }

    internal static void PrintMesh(SectionLayer layer, Material material, Mesh mesh, Matrix4x4 toWorld)
    {
        LayerSubMesh subMesh = Read(layer, material, mesh, out int baseIndex);
        for (int i = 0; i < Verts.Count; i++)
        {
            subMesh.verts.Add(toWorld.MultiplyPoint3x4(Verts[i]));
        }

        Append(subMesh, baseIndex);
    }

    internal static void PrintMesh(SectionLayer layer, Material material, Mesh mesh, Matrix4x4 toWorld, Color tint)
    {
        LayerSubMesh subMesh = Read(layer, material, mesh, out int baseIndex);
        for (int i = 0; i < Verts.Count; i++)
        {
            subMesh.verts.Add(toWorld.MultiplyPoint3x4(Verts[i]));
        }

        for (int i = 0; i < Verts.Count; i++)
        {
            Color source = i < Colors.Count ? Colors[i] : Color.white;
            Color32 tinted = new Color(source.r * tint.r, source.g * tint.g, source.b * tint.b, source.a * tint.a);
            if (i < Colors.Count)
            {
                Colors[i] = tinted;
            }
            else
            {
                Colors.Add(tinted);
            }
        }

        Append(subMesh, baseIndex);
    }

    internal static void PrintRaw(SectionLayer layer, Material material, List<Vector3> verts, List<Color32> colors,
        List<int> tris, Matrix4x4 toWorld)
    {
        LayerSubMesh subMesh = layer.GetSubMesh(material);
        int baseIndex = subMesh.verts.Count;
        for (int i = 0; i < verts.Count; i++)
        {
            subMesh.verts.Add(toWorld.MultiplyPoint3x4(verts[i]));
            subMesh.uvs.Add(Vector3.zero);
            subMesh.colors.Add(colors[i]);
        }

        foreach (int index in tris)
        {
            subMesh.tris.Add(baseIndex + index);
        }
    }

    private static LayerSubMesh Read(SectionLayer layer, Material material, Mesh mesh, out int baseIndex)
    {
        LayerSubMesh subMesh = layer.GetSubMesh(material);
        baseIndex = subMesh.verts.Count;
        ULS_EngineMeshReader.Positions(mesh, Verts);
        ULS_EngineMeshReader.Uv0(mesh, Uvs);
        ULS_EngineMeshReader.Triangles(mesh, Tris);
        ULS_EngineMeshReader.Colors(mesh, Colors);
        return subMesh;
    }

    private static void Append(LayerSubMesh subMesh, int baseIndex)
    {
        for (int i = 0; i < Verts.Count; i++)
        {
            subMesh.uvs.Add(i < Uvs.Count ? new Vector3(Uvs[i].x, Uvs[i].y, 0f) : Vector3.zero);
            subMesh.colors.Add(i < Colors.Count
                ? Colors[i]
                : new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue));
        }

        foreach (int index in Tris)
        {
            subMesh.tris.Add(baseIndex + index);
        }
    }
}
