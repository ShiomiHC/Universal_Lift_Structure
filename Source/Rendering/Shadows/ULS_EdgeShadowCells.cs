namespace Universal_Lift_Structure;

internal static class ULS_EdgeShadowCells
{
    private const float InDist = 0.45f;

    private static readonly Color32 Shadowed = new Color32(195, 195, 195, byte.MaxValue);

    private static readonly Color32 Lit = new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue);

    private static readonly bool[] Corner = new bool[4];
    private static readonly bool[] Side = new bool[4];
    private static readonly bool[] Diagonal = new bool[4];

    private static Building CasterAt(Map map, ULS_ControllerGroupMapComponent holeComp, IntVec3 cell)
    {
        Building building = map.edificeGrid[cell];
        if (building == null || !building.def.castEdgeShadows)
        {
            return null;
        }

        return holeComp != null && holeComp.RenderView.IsEdgeShadowHole(building.Position) ? null : building;
    }

    internal static void PrintCell(LayerSubMesh sm, Map map, ULS_ControllerGroupMapComponent holeComp, int i, int j, float y)
    {
        IntVec3 cell = new IntVec3(i, 0, j);
        if (CasterAt(map, holeComp, cell) != null)
        {
            sm.verts.Add(new Vector3(i, y, j));
            sm.verts.Add(new Vector3(i, y, j + 1));
            sm.verts.Add(new Vector3(i + 1, y, j + 1));
            sm.verts.Add(new Vector3(i + 1, y, j));
            sm.colors.Add(Shadowed);
            sm.colors.Add(Shadowed);
            sm.colors.Add(Shadowed);
            sm.colors.Add(Shadowed);
            int count = sm.verts.Count;
            sm.tris.Add(count - 4);
            sm.tris.Add(count - 3);
            sm.tris.Add(count - 2);
            sm.tris.Add(count - 4);
            sm.tris.Add(count - 2);
            sm.tris.Add(count - 1);
            return;
        }

        for (int k = 0; k < 4; k++)
        {
            Corner[k] = false;
            Side[k] = false;
            Diagonal[k] = false;
        }

        IntVec3[] cardinal = GenAdj.CardinalDirectionsAround;
        for (int k = 0; k < 4; k++)
        {
            IntVec3 c = cell + cardinal[k];
            if (c.InBounds(map) && CasterAt(map, holeComp, c) != null)
            {
                Side[k] = true;
                Corner[(k + 3) % 4] = true;
                Corner[k] = true;
            }
        }

        IntVec3[] diagonals = GenAdj.DiagonalDirectionsAround;
        for (int l = 0; l < 4; l++)
        {
            if (Corner[l])
            {
                continue;
            }

            IntVec3 c = cell + diagonals[l];
            if (c.InBounds(map) && CasterAt(map, holeComp, c) != null)
            {
                Corner[l] = true;
                Diagonal[l] = true;
            }
        }

        int count2 = sm.verts.Count;
        if (Corner[0])
        {
            if (Side[0] || Side[1])
            {
                float dz = Side[0] ? InDist : 0f;
                float dx = Side[1] ? InDist : 0f;
                sm.verts.Add(new Vector3(i, y, j));
                sm.colors.Add(Shadowed);
                sm.verts.Add(new Vector3(i + dx, y, j + dz));
                sm.colors.Add(Lit);
                if (Corner[1] && !Diagonal[1])
                {
                    Join(sm, sm.verts.Count);
                }
            }
            else
            {
                sm.verts.Add(new Vector3(i, y, j));
                sm.verts.Add(new Vector3(i, y, j + InDist));
                sm.verts.Add(new Vector3(i + InDist, y, j));
                Wedge(sm);
            }
        }

        if (Corner[1])
        {
            if (Side[1] || Side[2])
            {
                float dx = Side[1] ? InDist : 0f;
                float dz = Side[2] ? -InDist : 0f;
                sm.verts.Add(new Vector3(i, y, j + 1));
                sm.colors.Add(Shadowed);
                sm.verts.Add(new Vector3(i + dx, y, j + 1 + dz));
                sm.colors.Add(Lit);
                if (Corner[2] && !Diagonal[2])
                {
                    Join(sm, sm.verts.Count);
                }
            }
            else
            {
                sm.verts.Add(new Vector3(i, y, j + 1));
                sm.verts.Add(new Vector3(i + InDist, y, j + 1));
                sm.verts.Add(new Vector3(i, y, j + 1 - InDist));
                Wedge(sm);
            }
        }

        if (Corner[2])
        {
            if (Side[2] || Side[3])
            {
                float dz = Side[2] ? -InDist : 0f;
                float dx = Side[3] ? -InDist : 0f;
                sm.verts.Add(new Vector3(i + 1, y, j + 1));
                sm.colors.Add(Shadowed);
                sm.verts.Add(new Vector3(i + 1 + dx, y, j + 1 + dz));
                sm.colors.Add(Lit);
                if (Corner[3] && !Diagonal[3])
                {
                    Join(sm, sm.verts.Count);
                }
            }
            else
            {
                sm.verts.Add(new Vector3(i + 1, y, j + 1));
                sm.verts.Add(new Vector3(i + 1, y, j + 1 - InDist));
                sm.verts.Add(new Vector3(i + 1 - InDist, y, j + 1));
                Wedge(sm);
            }
        }

        if (!Corner[3])
        {
            return;
        }

        if (Side[3] || Side[0])
        {
            float dx = Side[3] ? -InDist : 0f;
            float dz = Side[0] ? InDist : 0f;
            sm.verts.Add(new Vector3(i + 1, y, j));
            sm.colors.Add(Shadowed);
            sm.verts.Add(new Vector3(i + 1 + dx, y, j + dz));
            sm.colors.Add(Lit);
            if (Corner[0] && !Diagonal[0])
            {
                Join(sm, count2);
            }
        }
        else
        {
            sm.verts.Add(new Vector3(i + 1, y, j));
            sm.verts.Add(new Vector3(i + 1 - InDist, y, j));
            sm.verts.Add(new Vector3(i + 1, y, j + InDist));
            Wedge(sm);
        }
    }

    private static void Join(LayerSubMesh sm, int idx)
    {
        sm.tris.Add(sm.verts.Count - 2);
        sm.tris.Add(idx);
        sm.tris.Add(sm.verts.Count - 1);
        sm.tris.Add(sm.verts.Count - 1);
        sm.tris.Add(idx);
        sm.tris.Add(idx + 1);
    }

    private static void Wedge(LayerSubMesh sm)
    {
        sm.colors.Add(Shadowed);
        sm.colors.Add(Lit);
        sm.colors.Add(Lit);
        sm.tris.Add(sm.verts.Count - 3);
        sm.tris.Add(sm.verts.Count - 2);
        sm.tris.Add(sm.verts.Count - 1);
    }
}
