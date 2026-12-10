namespace Universal_Lift_Structure;

internal readonly record struct ULS_CoverClosePlate(IntVec3 cell, float offsetNorth, float northBound);

internal readonly record struct ULS_CoverCloseRib(IntVec3 cell, float offsetEast, float eastBound);

internal readonly record struct ULS_CoverCloseCell(IntVec3 cell, float northBound, float reach, float eastBound);

internal static class ULS_CoverCloseLayout
{
    internal const float RibWidth = 0.15f;
    internal const float RibHeight = 0.06f;

    internal const float TravelDrop = 0.025f;

    [ULS_ScratchBuffer]
    private static readonly List<ULS_CoverCloseCell> staticScratch = new List<ULS_CoverCloseCell>();

    internal static void Collect(HashSet<IntVec3> cells, float slide01, List<ULS_CoverClosePlate> plates,
        List<ULS_CoverCloseRib> ribs)
    {
        plates.Clear();
        ribs.Clear();
        CollectStatic(cells, staticScratch, out float plateTravel, out float reachMax);
        float offsetNorth = PlateOffsetAt(plateTravel, slide01);
        foreach (ULS_CoverCloseCell cell in staticScratch)
        {
            plates.Add(new ULS_CoverClosePlate(cell.cell, offsetNorth, cell.northBound));
            ribs.Add(new ULS_CoverCloseRib(cell.cell, RibOffsetAt(cell.reach, reachMax, slide01), cell.eastBound));
        }

        staticScratch.Clear();
    }

    internal static void CollectStatic(HashSet<IntVec3> cells, List<ULS_CoverCloseCell> into, out float plateTravel,
        out float reachMax)
    {
        into.Clear();
        reachMax = 0f;
        int minZ = int.MaxValue, maxZ = int.MinValue;
        foreach (IntVec3 cell in cells)
        {
            minZ = Math.Min(minZ, cell.z);
            maxZ = Math.Max(maxZ, cell.z);
            float reach = RunEnd(cells, cell, IntVec3.East) - cell.x + 0.5f + RibWidth / 2f;
            into.Add(new ULS_CoverCloseCell(cell, RunEnd(cells, cell, IntVec3.North) + 1f, reach,
                cell.x + reach + 0.5f - RibWidth / 2f));
            reachMax = Math.Max(reachMax, reach);
        }

        plateTravel = maxZ - minZ + 1;
    }

    internal static float PlateOffsetAt(float plateTravel, float slide01)
    {
        return plateTravel * (1f - slide01);
    }

    internal static float RibOffsetAt(float reach, float reachMax, float slide01)
    {
        float travelled = reachMax * slide01;
        float waited = reachMax - reach;
        return reach - Math.Clamp(travelled - waited, 0f, reach);
    }

    internal static int PlateKeepSteps(in ULS_CoverClosePlate plate, int steps)
    {
        float kept = plate.northBound - (plate.cell.z + plate.offsetNorth);
        return Math.Clamp((int)MathF.Floor(kept * steps + 1e-3f), 0, steps);
    }

    internal static int ColumnSouth(HashSet<IntVec3> cells, IntVec3 cell)
    {
        return RunEnd(cells, cell, IntVec3.South);
    }

    internal static int PlateTravel(HashSet<IntVec3> cells)
    {
        int minZ = int.MaxValue, maxZ = int.MinValue;
        foreach (IntVec3 cell in cells)
        {
            minZ = Math.Min(minZ, cell.z);
            maxZ = Math.Max(maxZ, cell.z);
        }

        return cells.Count == 0 ? 0 : maxZ - minZ + 1;
    }

    private static int RunEnd(HashSet<IntVec3> cells, IntVec3 cell, IntVec3 step)
    {
        while (cells.Contains(cell + step))
        {
            cell += step;
        }

        return step.x != 0 ? cell.x : cell.z;
    }

    internal static int Span(List<Building_LiftController> members)
    {
        using var _ = new PooledHashSet<IntVec3>(out var cells);
        foreach (Building_LiftController member in members)
        {
            if (member is { Spawned: true })
            {
                cells.Add(member.Position);
            }
        }

        return Span(cells);
    }

    internal static int Span(ULS_ReadOnlyListView<IntVec3> memberCells)
    {
        using var _ = new PooledHashSet<IntVec3>(out var cells);
        foreach (IntVec3 cell in memberCells)
        {
            cells.Add(cell);
        }

        return Span(cells);
    }

    private static int Span(HashSet<IntVec3> cells)
    {
        int span = 1;
        int minZ = int.MaxValue, maxZ = int.MinValue;
        foreach (IntVec3 cell in cells)
        {
            minZ = Math.Min(minZ, cell.z);
            maxZ = Math.Max(maxZ, cell.z);
            if (!cells.Contains(cell + IntVec3.West))
            {
                span = Math.Max(span, RunLength(cells, cell, IntVec3.East));
            }
        }

        return cells.Count == 0 ? span : Math.Max(span, maxZ - minZ + 1);
    }

    private static int RunLength(HashSet<IntVec3> cells, IntVec3 start, IntVec3 step)
    {
        int length = 1;
        for (IntVec3 cell = start + step; cells.Contains(cell); cell += step)
        {
            length++;
        }

        return length;
    }
}
