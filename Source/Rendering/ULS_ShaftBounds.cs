namespace Universal_Lift_Structure;

internal readonly struct ULS_ShaftBounds
{
    private readonly Map map;

    private readonly HashSet<IntVec3> memberCells;

    private readonly int verdictGroupId;

    private readonly bool verdict;

    private readonly int seamGroupId;

    private readonly ULS_ShaftRowRuns rowRuns;

    private ULS_ShaftBounds(Map map, HashSet<IntVec3> memberCells, int verdictGroupId, bool verdict,
        int seamGroupId = 0, ULS_ShaftRowRuns rowRuns = null)
    {
        this.map = map;
        this.memberCells = memberCells;
        this.verdictGroupId = verdictGroupId;
        this.verdict = verdict;
        this.seamGroupId = seamGroupId;
        this.rowRuns = rowRuns;
    }

    internal Map Map => map;

    internal ULS_ShaftRowRuns RowRuns => rowRuns;

    internal HashSet<IntVec3> MemberCells => memberCells;

    internal static ULS_ShaftBounds Standalone(Map map)
    {
        return new ULS_ShaftBounds(map, null, 0, verdict: false);
    }

    internal static ULS_ShaftBounds ForVerdict(Map map, int groupId)
    {
        return new ULS_ShaftBounds(map, null, groupId, verdict: true);
    }

    internal static ULS_ShaftBounds FromContext(ULS_GroupDrawContext context)
    {
        if (context == null || context.run == null)
        {
            return Standalone(context?.map);
        }

        return new ULS_ShaftBounds(context.map, context.memberCells, 0, verdict: false, context.groupId,
            context.rowRuns);
    }

    internal static ULS_ShaftBounds ForMemberCells(Map map, HashSet<IntVec3> memberCells,
        ULS_ShaftRowRuns rowRuns = null)
    {
        return new ULS_ShaftBounds(map, memberCells, 0, verdict: false, rowRuns: rowRuns);
    }

    internal int SouthZ(int x, int minZ)
    {
        if (memberCells == null)
        {
            return minZ;
        }

        int southZ = minZ;
        while (memberCells.Contains(new IntVec3(x, 0, southZ - 1)))
        {
            southZ--;
        }

        return southZ;
    }

    internal int NorthZ(int x, int maxZ)
    {
        if (memberCells == null)
        {
            return maxZ + 1;
        }

        int northZ = maxZ;
        while (memberCells.Contains(new IntVec3(x, 0, northZ + 1)))
        {
            northZ++;
        }

        return northZ + 1;
    }

    internal int SeamEdgeMask(IntVec3 cell)
    {
        return seamGroupId > 0 && map != null ? ULS_ControllerFrame.SeamEdgeMask(map, cell, seamGroupId) : 0;
    }

    internal bool IsSupport(IntVec3 cell)
    {
        if (memberCells != null)
        {
            return memberCells.Contains(cell);
        }

        return verdict && map != null && verdictGroupId > 0 && cell.InBounds(map) &&
               ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) &&
               controller.ControllerGroupId == verdictGroupId && controller.LiftPhase == ULS_LiftPhase.Raised;
    }
}

internal sealed class ULS_ShaftRowRuns
{
    private readonly Dictionary<IntVec3, int> westStarts = new();
    private readonly Dictionary<IntVec3, int> eastEnds = new();

    internal void Invalidate()
    {
        westStarts.Clear();
        eastEnds.Clear();
    }

    internal bool IsEmpty => westStarts.Count == 0 && eastEnds.Count == 0;

    internal int WestStart(HashSet<IntVec3> memberCells, int x0, int z)
    {
        if (westStarts.TryGetValue(new IntVec3(x0, 0, z), out int known))
        {
            return known;
        }

        int x = x0;
        while (memberCells.Contains(new IntVec3(x - 1, 0, z)))
        {
            x--;
            if (westStarts.TryGetValue(new IntVec3(x, 0, z), out known))
            {
                break;
            }
        }

        int start = westStarts.TryGetValue(new IntVec3(x, 0, z), out known) ? known : x;
        for (int c = x; c <= x0; c++)
        {
            westStarts[new IntVec3(c, 0, z)] = start;
        }

        return start;
    }

    internal int EastEnd(HashSet<IntVec3> memberCells, int x0, int z)
    {
        if (eastEnds.TryGetValue(new IntVec3(x0, 0, z), out int known))
        {
            return known;
        }

        int x = x0;
        while (memberCells.Contains(new IntVec3(x + 1, 0, z)))
        {
            x++;
            if (eastEnds.TryGetValue(new IntVec3(x, 0, z), out known))
            {
                break;
            }
        }

        int end = eastEnds.TryGetValue(new IntVec3(x, 0, z), out known) ? known : x;
        for (int c = x0; c <= x; c++)
        {
            eastEnds[new IntVec3(c, 0, z)] = end;
        }

        return end;
    }
}
