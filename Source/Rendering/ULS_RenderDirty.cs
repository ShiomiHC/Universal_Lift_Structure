using static Universal_Lift_Structure.ULS_MapMeshFlagDefOf;

namespace Universal_Lift_Structure;

internal sealed partial class ULS_RenderDirty(ULS_ControllerGroupMapComponent owner)
{
    private Map Map => owner.map;

    internal static ulong Walls, Fixtures, Pits;

    internal static MapMeshFlagDef[] CoreFlags => [ULS_LayerWake, ULS_HeldThings, ULS_HeldSunShadows, ULS_HeldEdgeShadows,
        ULS_MapMeshFlagDefOf.ULS_ControllerCover, ULS_ControllerGlow, ULS_WaterDeckUnderside, ULS_OverviewCellMarks, ULS_LoweredGhosts];

    internal static void Check(MapMeshFlagDef[] flags)
    {
        foreach (MapMeshFlagDef flag in flags)
        {
            if ((ulong)flag == 0)
            {
                ULS_LogText.Report("ULS_Log_Error_Visual_MeshFlag_Zero", flag.defName);
            }

            foreach (MapMeshFlagDef other in DefDatabase<MapMeshFlagDef>.AllDefsListForReading)
            {
                if (other != flag && ((ulong)flag & (ulong)other) != 0)
                {
                    Collision(flag, other.defName);
                }
            }
        }
    }

    internal static void Collision(MapMeshFlagDef flag, string other)
    {
        ULS_LogText.Report("ULS_Log_Error_Visual_MeshFlag_Collision", flag.defName, other);
    }

    internal void WholeHeld(IntVec3 cell)
    {
        Mark(cell, ULS_HeldThings);
        owner.RenderView.CellIndex.Report(CellRect.SingleCell(cell), ULS_CellChangeKind.Things);
    }

    internal void RaisedDeck(IntVec3 cell) => Mark(cell, LookFlags, true);
    internal void Wall(IntVec3 cell, bool adjacent = false) => Mark(cell, Walls, adjacent);

    internal void Ruin(CellRect rect)
    {
        foreach (IntVec3 cell in rect.ExpandedBy(1))
        {
            Mark(cell, Pits);
        }
    }

    internal void Ghost(IntVec3 cell)
    {
        owner.BumpLoweredContent();
        Mark(cell, ULS_LoweredGhosts);
    }

    internal void Coverage(IntVec3 cell) => Mark(cell, ULS_OverviewCellMarks);

    internal void ShaftSections(CellRect area, bool walls)
    {
        const int sectionSize = Section.Size;
        for (int x = area.minX;; x = Math.Min(x + sectionSize, area.maxX))
        {
            for (int z = area.minZ;; z = Math.Min(z + sectionSize, area.maxZ))
            {
                Mark(new IntVec3(x, 0, z), walls ? Walls : Fixtures);
                if (z == area.maxZ)
                {
                    break;
                }
            }

            if (x == area.maxX)
            {
                break;
            }
        }
    }
}
