namespace Universal_Lift_Structure;

internal sealed class ULS_ShaftEdgeStarts
{
    private ULS_GroupLiftRun cachedRun;

    private readonly Dictionary<Thing, float> southByThing = new();

    private readonly Dictionary<IntVec3, float> offsets = new();
    private readonly HashSet<IntVec3> pinned = new();
    private bool built;
    private bool building;

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> partsScratch = new List<ULS_LiftPart>();

    internal bool IsEmpty => cachedRun == null && southByThing.Count == 0 && offsets.Count == 0 && pinned.Count == 0;

    internal void Invalidate()
    {
        built = false;
    }

    internal void Release()
    {
        built = false;
        cachedRun = null;
        southByThing.Clear();
        offsets.Clear();
        pinned.Clear();
    }

    internal void EnsureBuilt(ULS_GroupDrawContext context)
    {
        if (built)
        {
            return;
        }

        if (building)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_ShaftEdgeStarts_BuildReentry"));
        }

        building = true;
        try
        {
            if (!ReferenceEquals(cachedRun, context.run))
            {
                southByThing.Clear();
                cachedRun = context.run;
            }

            offsets.Clear();
            pinned.Clear();
            if (context.run != null && !context.inPillarSegment)
            {
                ULS_ShaftBounds bounds = ULS_ShaftBounds.FromContext(context);
                AddStructures(context, bounds);
                ULS_PlatformContentDraw.AddEdgeSouths(context, bounds, this);
                ULS_PlatformPawnDraw.AddEdgeSouths(context.run, bounds, this);
            }

            built = true;
        }
        finally
        {
            building = false;
        }
    }

    private void AddStructures(ULS_GroupDrawContext context, ULS_ShaftBounds bounds)
    {
        for (int i = 0; i < context.StructureCount; i++)
        {
            ULS_GroupDrawStructure item = context.StructureAt(i);
            CellRect rect = GenAdj.OccupiedRect(item.drawCell, item.drawRot, item.structure.def.Size);
            if (!southByThing.TryGetValue(item.structure, out float south))
            {
                ULS_LiftClipRenderer.CollectParts(item.structure, item.drawRot, item.drawCell, bounds, partsScratch,
                    item.doorOpen01, item.holder);
                south = partsScratch.Count == 0
                    ? float.PositiveInfinity
                    : ULS_LiftOverhang.RectCenter(rect).z + ULS_LiftOverhang.OpaqueUnion(partsScratch, out _).yMin;
                partsScratch.Clear();
                southByThing[item.structure] = south;
            }

            Add(rect, bounds, south, structure: true);
        }
    }

    internal bool TryGetSouth(Thing thing, out float southZ)
    {
        return southByThing.TryGetValue(thing, out southZ);
    }

    internal void SetSouth(Thing thing, float southZ)
    {
        southByThing[thing] = southZ;
    }

    internal void Add(CellRect rect, ULS_ShaftBounds bounds, float southZ, bool structure)
    {
        float overhang = ULS_LiftOverhang.SouthBoundary(rect, bounds) - southZ;
        if (!(overhang > 0f))
        {
            return;
        }

        bool pin = structure && ULS_LiftClipRenderer.SouthPinned(overhang);
        for (int x = rect.minX; x <= rect.maxX; x++)
        {
            var key = new IntVec3(x, 0, bounds.SouthZ(x, rect.minZ));
            if (pin)
            {
                pinned.Add(key);
            }
            else
            {
                offsets[key] = offsets.TryGetValue(key, out float current) ? Math.Min(current, -overhang) : -overhang;
            }
        }
    }

    internal ulong Fingerprint()
    {
        ulong hash = 14695981039346656037UL;
        foreach (KeyValuePair<IntVec3, float> pair in offsets)
        {
            hash = Mix(hash, pair.Key.x);
            hash = Mix(hash, pair.Key.z);
            hash = Mix(hash, BitConverter.SingleToInt32Bits(pair.Value));
        }

        foreach (IntVec3 cell in pinned)
        {
            hash = Mix(hash, cell.x);
            hash = Mix(hash, cell.z);
        }

        return Mix(hash, offsets.Count * 31 + pinned.Count);
    }

    private static ulong Mix(ulong hash, int value)
    {
        unchecked
        {
            return (hash ^ (uint)value) * 1099511628211UL;
        }
    }

    internal float StartOffset(CellRect rect, ULS_ShaftBounds bounds, float ownOffset, bool ownPinned)
    {
        if (!built)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_ShaftEdgeStarts_QueryBeforeBuild"));
        }

        if (ownPinned)
        {
            return 0f;
        }

        float result = Math.Min(ownOffset, 0f);
        for (int x = rect.minX; x <= rect.maxX; x++)
        {
            var key = new IntVec3(x, 0, bounds.SouthZ(x, rect.minZ));
            if (pinned.Contains(key))
            {
                return 0f;
            }

            if (offsets.TryGetValue(key, out float shared))
            {
                result = Math.Min(result, shared);
            }
        }

        return result;
    }
}
