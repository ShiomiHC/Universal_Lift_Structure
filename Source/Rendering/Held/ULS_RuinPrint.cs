namespace Universal_Lift_Structure;

internal static class ULS_RuinPrint
{
    private const float Unit = 1f / 256f;
    private const int Over = 20;
    private const int Gutter = 2;
    private const int SlotPad = 4;
    private const int Quad = 128 + Over;
    private const int CellTile = 256 + 2 * Over;
    private const int BaseSlot = Quad + 2 * Gutter + 2 * SlotPad;
    private const int TileSlot = CellTile + 2 * SlotPad;
    private const int DebrisVariants = 2;
    private const int DebrisCols = 8;
    private const int SeamVariants = 3;

    private const float DebrisLift = Altitudes.AltInc * 0.1f;
    private const float JunctionLift = Altitudes.AltInc * 0.15f;
    private const float SeamLift = Altitudes.AltInc * 0.2f;

    private static readonly IntVec3[][] QuadNeighbours =
    {
        new[] { IntVec3.North, IntVec3.East, IntVec3.NorthEast },
        new[] { IntVec3.South, IntVec3.East, IntVec3.SouthEast },
        new[] { IntVec3.South, IntVec3.West, IntVec3.SouthWest },
        new[] { IntVec3.North, IntVec3.West, IntVec3.NorthWest },
    };

    private static readonly IntVec3[] MaskDirs = { IntVec3.North, IntVec3.East, IntVec3.South, IntVec3.West };

    private static readonly Vector3[] verts = new Vector3[4];
    private static readonly Vector2[] uvs = new Vector2[4];

    internal static Building_ULS_ControllerRuin OwnerAt(Map map, IntVec3 cell)
    {
        Building_ULS_ControllerRuin owner = null;
        List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
        for (int i = 0; i < things.Count; i++)
        {
            if (things[i] is not Building_ULS_ControllerRuin ruin)
            {
                continue;
            }

            if (owner == null || (ruin.IsMultiCell && !owner.IsMultiCell) ||
                (ruin.IsMultiCell == owner.IsMultiCell && ruin.thingIDNumber < owner.thingIDNumber))
            {
                owner = ruin;
            }
        }

        return owner;
    }

    internal static bool HasRuin(Map map, IntVec3 cell)
    {
        return cell.InBounds(map) && OwnerAt(map, cell) != null;
    }

    internal static void DirtyAround(Map map, CellRect rect)
    {
        foreach (IntVec3 cell in rect.ExpandedBy(1).ClipInsideMap(map))
        {
            map.mapDrawer.MapMeshDirty(cell, MapMeshFlagDefOf.Things);
            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is Building_ULS_ControllerRuin ruin && ruin.Position != cell)
                {
                    map.mapDrawer.MapMeshDirty(ruin.Position, MapMeshFlagDefOf.Things);
                }
            }
        }

        ULS_LiftPresenter.NotifyRuinCellsChanged(map, rect);
    }

    internal static int QuadState(Map map, IntVec3 cell, int q, Func<Map, IntVec3, bool> has)
    {
        IntVec3[] n = QuadNeighbours[q];
        bool v = has(map, cell + n[0]);
        bool h = has(map, cell + n[1]);
        return !v && !h ? 0 : !v ? 1 : !h ? 2 : has(map, cell + n[2]) ? 4 : 3;
    }

    internal static void PrintCell(SectionLayer layer, Map map, IntVec3 cell, float altitude)
    {
        for (int q = 0; q < 4; q++)
        {
            int state = QuadState(map, cell, q, HasRuin);
            int ux = q is 0 or 1 ? 128 : -Over;
            int uy = q is 1 or 2 ? 128 : -Over;
            Print(layer, ULS_Materials.RuinBase, cell, altitude, ux, uy, Quad,
                state * BaseSlot + SlotPad + Gutter, q * BaseSlot + SlotPad + Gutter);
        }

        int mask = 0;
        for (int i = 0; i < 4; i++)
        {
            if (HasRuin(map, cell + MaskDirs[i]))
            {
                mask |= 1 << i;
            }
        }

        int tile = mask * DebrisVariants + (int)(Hash(cell, 0) % DebrisVariants);
        Print(layer, ULS_Materials.RuinDebris, cell, altitude + DebrisLift, -Over, -Over, CellTile,
            tile % DebrisCols * TileSlot + SlotPad, tile / DebrisCols * TileSlot + SlotPad);

        if (HasRuin(map, cell + IntVec3.East) && HasRuin(map, cell + IntVec3.South) &&
            HasRuin(map, cell + IntVec3.SouthEast))
        {
            int variant = (int)(Hash(cell, 3) % SeamVariants);
            Print(layer, ULS_Materials.RuinSeam, cell, altitude + JunctionLift, 256 - CellTile / 2,
                256 - CellTile / 2, CellTile, variant * TileSlot + SlotPad, 2 * TileSlot + SlotPad);
        }

        for (int d = 0; d < 2; d++)
        {
            if (!HasRuin(map, cell + (d == 0 ? IntVec3.East : IntVec3.South)))
            {
                continue;
            }

            int variant = (int)(Hash(cell, 1 + d) % SeamVariants);
            int cx = d == 0 ? 256 : 128;
            int cy = d == 0 ? 128 : 256;
            Print(layer, ULS_Materials.RuinSeam, cell, altitude + SeamLift, cx - CellTile / 2, cy - CellTile / 2,
                CellTile, variant * TileSlot + SlotPad, d * TileSlot + SlotPad);
        }
    }

    private static void Print(SectionLayer layer, Material material, IntVec3 cell, float altitude, int ux, int uy,
        int size, int px, int py)
    {
        Texture texture = material.mainTexture;
        float x0 = cell.x + ux * Unit;
        float x1 = x0 + size * Unit;
        float z1 = cell.z + 1 - uy * Unit;
        float z0 = z1 - size * Unit;
        float u0 = (float)px / texture.width;
        float u1 = (float)(px + size) / texture.width;
        float vTop = 1f - (float)py / texture.height;
        float vBottom = 1f - (float)(py + size) / texture.height;

        verts[0] = new Vector3(x0, altitude, z0);
        verts[1] = new Vector3(x0, altitude, z1);
        verts[2] = new Vector3(x1, altitude, z1);
        verts[3] = new Vector3(x1, altitude, z0);
        uvs[0] = new Vector2(u0, vBottom);
        uvs[1] = new Vector2(u0, vTop);
        uvs[2] = new Vector2(u1, vTop);
        uvs[3] = new Vector2(u1, vBottom);

        LayerSubMesh subMesh = layer.GetSubMesh(material);
        int count = subMesh.verts.Count;
        for (int i = 0; i < 4; i++)
        {
            subMesh.verts.Add(verts[i]);
            subMesh.uvs.Add(new Vector3(uvs[i].x, uvs[i].y, 0f));
            subMesh.colors.Add(new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue));
        }

        subMesh.tris.Add(count);
        subMesh.tris.Add(count + 1);
        subMesh.tris.Add(count + 2);
        subMesh.tris.Add(count);
        subMesh.tris.Add(count + 2);
        subMesh.tris.Add(count + 3);
    }

    internal static uint Hash(IntVec3 cell, int salt)
    {
        unchecked
        {
            uint h = (uint)cell.x * 0x9E3779B1u + (uint)cell.z * 0x85EBCA77u + (uint)salt * 0xC2B2AE3Du;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            return h;
        }
    }
}
