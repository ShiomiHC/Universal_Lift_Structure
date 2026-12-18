using System.Runtime.CompilerServices;

namespace Universal_Lift_Structure;

internal sealed class ULS_ShaftEdgeStarts
{
    private readonly record struct StructureSouthKey(Building structure, IntVec3 drawCell, Rot4 drawRot,
        int doorOpenBits, int doorStateBits, int graphicId, int linkMask);

    private ULS_GroupLiftRun cachedRun;
    private int cachedViewVersion;

    private readonly Dictionary<StructureSouthKey, (float south, float pinSouth)> structureSouth = new();

    private readonly Dictionary<IntVec3, float> offsets = new();
    private readonly HashSet<IntVec3> pinned = new();
    private readonly HashSet<Building> pinnedStructures = new();
    private bool built;
    private bool building;

    private static int buildSerialSource;

    internal int BuildSerial { get; private set; }

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> partsScratch = new List<ULS_LiftPart>();

    internal bool IsEmpty => cachedRun == null && structureSouth.Count == 0 && offsets.Count == 0 && pinned.Count == 0 && pinnedStructures.Count == 0;

    internal void Invalidate()
    {
        built = false;
    }

    internal void Release()
    {
        built = false;
        cachedRun = null;
        structureSouth.Clear();
        offsets.Clear();
        pinned.Clear();
        pinnedStructures.Clear();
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
            if (!ReferenceEquals(cachedRun, context.run) ||
                context.run != null && context.run.viewVersion != cachedViewVersion)
            {
                structureSouth.Clear();
                cachedRun = context.run;
                cachedViewVersion = context.run?.viewVersion ?? 0;
            }

            offsets.Clear();
            pinned.Clear();
            pinnedStructures.Clear();
            if (context.run != null && !context.inPillarSegment)
            {
                ULS_ShaftBounds bounds = ULS_ShaftBounds.FromContext(context);
                AddStructures(context, bounds);
                ULS_PlatformContentDraw.AddEdgeSouths(context, bounds, this);
                ULS_PlatformPawnDraw.AddEdgeSouths(context.run, bounds, this);
            }

            BuildSerial = ++buildSerialSource;
            built = true;
        }
        finally
        {
            building = false;
        }
    }

    internal bool StructurePinned(Building structure, CellRect rect, ULS_ShaftBounds bounds, float textureSouthOverhang)
    {
        if (!built && !building)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_ShaftEdgeStarts_QueryBeforeBuild"));
        }

        return ULS_LiftOverhang.SouthPinnedBy(cachedRun?.OverhangModelFootprint(structure), rect, bounds,
            textureSouthOverhang);
    }

    internal bool Pinned(Building structure) => pinnedStructures.Contains(structure);

    private void AddStructures(ULS_GroupDrawContext context, ULS_ShaftBounds bounds)
    {
        for (int i = 0; i < context.StructureCount; i++)
        {
            ULS_GroupDrawStructure item = context.StructureAt(i);
            CellRect rect = GenAdj.OccupiedRect(item.drawCell, item.drawRot, item.structure.def.Size);
            (float south, float pinSouth) = ULS_LiftClipRenderer.PartsVaryPerFrame(item.structure)
                ? MeasureStructureSouth(item, rect, bounds)
                : CachedStructureSouth(item, rect, bounds);
            bool pinned = StructurePinned(item.structure, rect, bounds,
                ULS_LiftOverhang.SouthBoundary(rect, bounds) - pinSouth);
            if (pinned)
            {
                pinnedStructures.Add(item.structure);
            }

            Add(rect, bounds, south, pinned);
        }
    }

    private (float south, float pinSouth) CachedStructureSouth(ULS_GroupDrawStructure item, CellRect rect,
        ULS_ShaftBounds bounds)
    {
        Building structure = item.structure;
        int linkMask = structure.Graphic is Graphic_Linked
            ? ULS_LiftClipRenderer.ResolveLinkMask(item.holder, structure, item.drawCell, bounds.Map, item.drawCell)
            : 0;
        var key = new StructureSouthKey(structure, item.drawCell, item.drawRot,
            BitConverter.SingleToInt32Bits(item.doorOpen01), ULS_LiftClipRenderer.DoorStateBits(structure),
            RuntimeHelpers.GetHashCode(structure.Graphic), linkMask);
        if (!structureSouth.TryGetValue(key, out (float south, float pinSouth) measured))
        {
            measured = MeasureStructureSouth(item, rect, bounds);
            structureSouth[key] = measured;
        }

        return measured;
    }

    private static (float south, float pinSouth) MeasureStructureSouth(ULS_GroupDrawStructure item, CellRect rect,
        ULS_ShaftBounds bounds)
    {
        ULS_LiftClipRenderer.CollectParts(item.structure, item.drawRot, item.drawCell, bounds, partsScratch,
            item.doorOpen01, item.holder);
        (float southRel, float pinSouthRel) = ULS_LiftClipRenderer.StructureSouthRel(item.structure, partsScratch);
        partsScratch.Clear();
        float centerZ = ULS_LiftOverhang.RectCenter(rect).z;
        return (centerZ + southRel, centerZ + pinSouthRel);
    }

    internal void Add(CellRect rect, ULS_ShaftBounds bounds, float southZ, bool pinned)
    {
        float overhang = ULS_LiftOverhang.SouthBoundary(rect, bounds) - southZ;
        if (!(overhang > 0f))
        {
            return;
        }

        for (int x = rect.minX; x <= rect.maxX; x++)
        {
            var key = new IntVec3(x, 0, bounds.SouthZ(x, rect.minZ));
            if (pinned)
            {
                this.pinned.Add(key);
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

    internal float StartOffset(CellRect rect, ULS_ShaftBounds bounds, float ownOffset, bool ownPinned) =>
        StartOffset(rect, bounds, ownOffset, ownPinned, out _);

    internal float StartOffset(CellRect rect, ULS_ShaftBounds bounds, float ownOffset, bool ownPinned,
        out bool pinnedStart)
    {
        pinnedStart = ownPinned;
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
                pinnedStart = true;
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
