namespace Universal_Lift_Structure;

internal static class ULS_LiftOverhang
{
    internal const float Threshold = 11f / 64f;

    internal readonly record struct OverhangSides(float south, float east, float west, float north);

    internal static float SouthBoundary(CellRect rect, ULS_ShaftBounds bounds)
    {
        int southZ = int.MinValue;
        for (int x = rect.minX; x <= rect.maxX; x++)
        {
            southZ = Math.Max(southZ, bounds.SouthZ(x, rect.minZ));
        }

        return southZ;
    }

    internal static Vector3 RectCenter(CellRect rect)
    {
        return new Vector3((rect.minX + rect.maxX + 1) * 0.5f, 0f, (rect.minZ + rect.maxZ + 1) * 0.5f);
    }

    internal static float WestBoundary(CellRect rect, ULS_ShaftBounds bounds)
    {
        if (bounds.RowRuns is { } runs && bounds.MemberCells is { } members && bounds.Map != null)
        {
            int west = int.MinValue;
            for (int z = rect.minZ; z <= rect.maxZ; z++)
            {
                west = Math.Max(west, runs.WestStart(members, rect.minX, z));
            }

            return west;
        }

        int x = rect.minX;
        while (AllSupportCells(x - 1, rect, bounds))
        {
            x--;
        }

        return x;
    }

    internal static float EastBoundary(CellRect rect, ULS_ShaftBounds bounds)
    {
        if (bounds.RowRuns is { } runs && bounds.MemberCells is { } members && bounds.Map != null)
        {
            int east = int.MaxValue;
            for (int z = rect.minZ; z <= rect.maxZ; z++)
            {
                east = Math.Min(east, runs.EastEnd(members, rect.maxX, z));
            }

            return east + 1;
        }

        int x = rect.maxX;
        while (AllSupportCells(x + 1, rect, bounds))
        {
            x++;
        }

        return x + 1;
    }

    private static bool AllSupportCells(int x, CellRect rect, ULS_ShaftBounds bounds)
    {
        if (bounds.Map == null)
        {
            return false;
        }

        for (int z = rect.minZ; z <= rect.maxZ; z++)
        {
            if (!bounds.IsSupport(new IntVec3(x, 0, z)))
            {
                return false;
            }
        }

        return true;
    }

    internal static Rect OpaqueUnion(List<ULS_LiftPart> parts, out bool measured)
    {
        measured = false;
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float minZ = float.MaxValue;
        float maxZ = float.MinValue;
        bool any = false;
        foreach (ULS_LiftPart part in parts)
        {
            if (part.mesh == null)
            {
                continue;
            }

            bool partMeasured = ULS_LiftMeshKernel.MeasureOpaqueRect(part, out Rect rect);
            measured = partMeasured && (!any || measured);
            minX = Math.Min(minX, rect.xMin);
            maxX = Math.Max(maxX, rect.xMax);
            minZ = Math.Min(minZ, rect.yMin);
            maxZ = Math.Max(maxZ, rect.yMax);
            any = true;
        }

        return any ? new Rect(minX, minZ, maxX - minX, maxZ - minZ) : new Rect(0f, 0f, 0f, 0f);
    }

    internal static OverhangSides Measure(Building lowered, Rot4 rot, IntVec3 rootCell, ULS_ShaftBounds bounds)
    {
        if (lowered?.def == null)
        {
            return default;
        }

        ULS_LiftClipRenderer.CollectParts(lowered, rot, rootCell, bounds, measurePartsScratch,
            ULS_LiftClipRenderer.StandingDoorOpen01(lowered));
        return MeasureParts(measurePartsScratch, rot, rootCell, lowered.def.Size, bounds, out _);
    }

    internal static bool CollectUncovered(Building lowered, Rot4 rot, IntVec3 rootCell, ULS_ShaftBounds bounds,
        List<IntVec3> outCells, List<Rect> outBands)
    {
        outCells.Clear();
        outBands.Clear();
        if (lowered?.def == null)
        {
            return false;
        }

        ULS_LiftClipRenderer.CollectParts(lowered, rot, rootCell, bounds, uncoveredPartsScratch,
            ULS_LiftClipRenderer.StandingDoorOpen01(lowered));
        if (uncoveredPartsScratch.Count == 0)
        {
            return false;
        }

        OverhangSides overhang = MeasureParts(uncoveredPartsScratch, rot, rootCell, lowered.def.Size, bounds,
            out Rect opaqueUnion);
        if (ULS_OverhangModelHooks.ModelFootprint?.Invoke(lowered) is { } modelFootprint)
        {
            opaqueUnion = modelFootprint;
            overhang = SidesOf(opaqueUnion, GenAdj.OccupiedRect(rootCell, rot, lowered.def.Size), bounds);
        }

        bool southOver = overhang.south > Threshold;
        bool eastOver = overhang.east > Threshold;
        bool westOver = overhang.west > Threshold;
        if (!southOver && !eastOver && !westOver)
        {
            return false;
        }

        CellRect rect = GenAdj.OccupiedRect(rootCell, rot, lowered.def.Size);
        Vector3 center = GenThing.TrueCenter(rootCell, rot, lowered.def.Size, 0f);
        float unionMinX = center.x + opaqueUnion.xMin;
        float unionMaxX = center.x + opaqueUnion.xMax;
        float unionMinZ = center.z + opaqueUnion.yMin;
        float unionMaxZ = center.z + opaqueUnion.yMax;
        float bandMinX = westOver ? unionMinX : Math.Max(unionMinX, rect.minX);
        float bandMaxX = eastOver ? unionMaxX : Math.Min(unionMaxX, rect.maxX + 1);
        float bandMinZ = southOver ? unionMinZ : Math.Max(unionMinZ, rect.minZ);
        float bandMaxZ = Math.Min(unionMaxZ, rect.maxZ + 1);
        int cellMinX = westOver ? (int)MathF.Floor(bandMinX) : rect.minX;
        int cellMaxX = eastOver ? (int)MathF.Ceiling(bandMaxX) - 1 : rect.maxX;
        int cellMinZ = southOver ? (int)MathF.Floor(bandMinZ) : rect.minZ;
        int cellMaxZ = (int)MathF.Ceiling(bandMaxZ) - 1;

        bool southMissing = false;
        bool eastMissing = false;
        bool westMissing = false;
        for (int x = cellMinX; x <= cellMaxX; x++)
        {
            for (int z = cellMinZ; z <= cellMaxZ; z++)
            {
                if (x >= rect.minX && x <= rect.maxX && z >= rect.minZ && z <= rect.maxZ)
                {
                    continue;
                }

                bool onEast = x > rect.maxX && eastOver;
                bool onWest = x < rect.minX && westOver;
                bool onSouth = z < rect.minZ && southOver;
                if (!onEast && !onWest && !onSouth)
                {
                    continue;
                }

                IntVec3 cell = new IntVec3(x, 0, z);
                if (bounds.IsSupport(cell))
                {
                    continue;
                }

                southMissing |= onSouth;
                eastMissing |= onEast;
                westMissing |= onWest;
                if (cell.InBounds(bounds.Map))
                {
                    outCells.Add(cell);
                }
            }
        }

        if (southMissing)
        {
            outBands.Add(new Rect(bandMinX, unionMinZ, bandMaxX - bandMinX, rect.minZ - unionMinZ));
        }

        if (eastMissing)
        {
            outBands.Add(new Rect(rect.maxX + 1, bandMinZ, unionMaxX - (rect.maxX + 1), bandMaxZ - bandMinZ));
        }

        if (westMissing)
        {
            outBands.Add(new Rect(unionMinX, bandMinZ, rect.minX - unionMinX, bandMaxZ - bandMinZ));
        }

        return southMissing || eastMissing || westMissing;
    }

    internal static OverhangSides MeasureParts(List<ULS_LiftPart> parts, Rot4 rot, IntVec3 rootCell,
        IntVec2 size, ULS_ShaftBounds bounds, out Rect opaqueUnion)
    {
        if (parts.Count == 0)
        {
            opaqueUnion = default;
            return default;
        }

        opaqueUnion = OpaqueUnion(parts, out _);
        return SidesOf(opaqueUnion, GenAdj.OccupiedRect(rootCell, rot, size), bounds);
    }

    private static OverhangSides SidesOf(Rect union, CellRect rect, ULS_ShaftBounds bounds)
    {
        Vector3 center = RectCenter(rect);
        ULS_SideClipFrame side = ULS_SideClipFrame.For(rect, bounds, center.x);
        float southRel = SouthBoundary(rect, bounds) - center.z;
        float northRel = rect.maxZ + 1 - center.z;
        return new OverhangSides(
            southRel - union.yMin,
            union.xMax - side.east,
            side.west - union.xMin,
            union.yMax - northRel);
    }

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> measurePartsScratch = new List<ULS_LiftPart>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> uncoveredPartsScratch = new List<ULS_LiftPart>();
}

internal readonly struct ULS_SideClipFrame
{
    internal readonly float west;
    internal readonly float east;
    internal readonly int bandDepth;
    internal readonly int bandOffset;

    private ULS_SideClipFrame(float west, float east, int bandDepth, int bandOffset)
    {
        this.west = west;
        this.east = east;
        this.bandDepth = bandDepth;
        this.bandOffset = bandOffset;
    }

    internal static ULS_SideClipFrame For(CellRect rect, ULS_ShaftBounds bounds, float originX)
    {
        return new ULS_SideClipFrame(ULS_LiftOverhang.WestBoundary(rect, bounds) - originX,
            ULS_LiftOverhang.EastBoundary(rect, bounds) - originX, rect.Height,
            rect.minZ - (int)ULS_LiftOverhang.SouthBoundary(rect, bounds));
    }

    internal ULS_LiftClipLines Lines(float south, float visible01)
    {
        return new ULS_LiftClipLines(south, west, east,
            ULS_LiftClipRenderer.SideClipTopZ(south, visible01, bandDepth) + bandOffset);
    }
}

public readonly record struct ULS_OverhangBand(Building owner, Rect band);
