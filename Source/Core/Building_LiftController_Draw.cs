using System.Runtime.CompilerServices;

namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    internal bool TryGetLiftVisible01(out float visible01)
    {
        ULS_GroupLiftRun run = AttachedLiftRun;
        if (run == null)
        {
            visible01 = 0f;
            return false;
        }

        return run.TryGetStructureVisible01(out visible01);
    }

    private Graphic wrappedLinkedGraphic;
    private Graphic wrappedLinkedGraphicBase;

    public override Graphic Graphic
    {
        get
        {
            Graphic baseGraphic = base.Graphic;
            if (baseGraphic is not Graphic_Linked linked)
            {
                return baseGraphic;
            }

            if (!ReferenceEquals(wrappedLinkedGraphicBase, baseGraphic))
            {
                wrappedLinkedGraphic = new Graphic_ULS_ControllerLinked(linked.SubGraphic) { data = linked.data };
                wrappedLinkedGraphicBase = baseGraphic;
            }

            return wrappedLinkedGraphic;
        }
    }

    internal void DrawLoweredGhost()
    {
        DrawLoweredGhostWith(ULS_LiftPresenter.ForView(Map));
    }

    internal void DrawLoweredGhostWith(ULS_LiftPresenter presenter)
    {
        if (ULS_LiftPresentation.AnimationActive && TryGetLiftVisible01(out _))
        {
            return;
        }

        using var anchorRow = new ULS_DrawAnchorScope(Position);
        if (LoweredEdificeRecord is { thing: Building { Destroyed: false } loweredBuilding } edificeRecord)
        {
            IntVec3 anchor = AnchorOf(edificeRecord);
            Rot4 rotation = RotationOf(edificeRecord);
            DrawLoweredEdificeGhost(presenter, loweredBuilding, anchor, rotation);
        }

        using var _anchored = new PooledList<ULS_LoweredRecord>(out var anchored);
        CollectAnchoredRecords(anchored);
        for (int i = 0; i < anchored.Count; i++)
        {
            ULS_LoweredRecord record = anchored[i];
            Thing lowered = record.thing;
            if (IsGhostContent(lowered))
            {
                presenter.DrawLoweredContentGhost(this, lowered, ULS_LoweredPlacement.Anchor(record),
                    ULS_LoweredPlacement.Rotation(record), ULS_PlatformContentDraw.PoseOf(record, lowered));
            }
        }
    }

    private static bool IsGhostContent(Thing thing) => thing is { Destroyed: false } && ULS_LoweredContents.IsContentKind(thing);

    internal void DirtyLoweredGhost()
    {
        if (Spawned)
        {
            SectionLayer_ULS_LoweredGhosts.DirtyAt(Map, Position);
            ULS_LiftPresenter.NotifyLoweredChanged(this);
        }
    }

    internal int LoweredGhostSignature()
    {
        int hash = ULS_LiftPresentation.AnimationActive && TryGetLiftVisible01(out _) ? 1 : 2;
        if (LoweredEdificeRecord is { } edificeRecord)
        {
            hash = Gen.HashCombineInt(hash, RuntimeHelpers.GetHashCode(edificeRecord));
            hash = Gen.HashCombineInt(hash, RuntimeHelpers.GetHashCode(edificeRecord.thing));
            if (edificeRecord.thing is Building lowered)
            {
                hash = CombineEdificeNeighbors(hash, edificeRecord, lowered);
            }
        }

        if (loweredLinkMaskValues != null)
        {
            for (int i = 0; i < loweredLinkMaskValues.Count; i++)
            {
                hash = Gen.HashCombineInt(hash, loweredLinkMaskValues[i]);
            }
        }

        using var _anchored = new PooledList<ULS_LoweredRecord>(out var anchored);
        CollectAnchoredRecords(anchored);
        for (int i = 0; i < anchored.Count; i++)
        {
            ULS_LoweredRecord record = anchored[i];
            hash = Gen.HashCombineInt(hash, RuntimeHelpers.GetHashCode(record));
            hash = Gen.HashCombineInt(hash, record.rotation.AsInt);
            hash = CombineThing(hash, record.thing);
        }

        return hash;
    }

    private static int CombineThing(int hash, Thing thing)
    {
        if (thing == null)
        {
            return Gen.HashCombineInt(hash, 0);
        }

        hash = Gen.HashCombineInt(hash, RuntimeHelpers.GetHashCode(thing));
        hash = Gen.HashCombineInt(hash, thing.Destroyed ? -1 : thing.stackCount);
        return thing.Destroyed ? hash : Gen.HashCombineInt(hash, RuntimeHelpers.GetHashCode(thing.Graphic));
    }

    private int CombineEdificeNeighbors(int hash, ULS_LoweredRecord record, Building lowered)
    {
        Map map = Map;
        if (map == null)
        {
            return hash;
        }

        foreach (IntVec3 cell in GenAdj.CellsAdjacentCardinal(AnchorOf(record), RotationOf(record), lowered.def.Size))
        {
            Thing neighbor = null;
            if (cell.InBounds(map))
            {
                neighbor = map.edificeGrid[cell];
                if (neighbor == null && ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController other))
                {
                    neighbor = other.CoveringLoweredEdifice;
                }
            }

            hash = Gen.HashCombineInt(hash, neighbor == null ? 0 : RuntimeHelpers.GetHashCode(neighbor));
        }

        return hash;
    }

    private void DrawLoweredEdificeGhost(ULS_LiftPresenter presenter, Building loweredBuilding, IntVec3 drawCell,
        Rot4 rotation)
    {
        presenter.DrawLoweredBuildingGhost(this, loweredBuilding, drawCell, rotation,
            TryGetLoweredLinkDirections(drawCell, out LinkDirections dirs) ? dirs : null);
    }

    internal bool TryGetLoweredLinkDirections(IntVec3 cell, out LinkDirections linkDirections)
    {
        bool found = TryGetLoweredLinkMask(cell, out int mask);
        linkDirections = (LinkDirections)(mask & 0xF);
        return found;
    }

    internal bool TryGetLoweredLinkMask(IntVec3 cell, out int mask)
    {
        mask = 0;

        if (loweredLinkMaskOffsets == null || loweredLinkMaskValues == null)
        {
            return false;
        }

        IntVec3 offset = cell - LoweredAnchor;
        for (int i = 0; i < loweredLinkMaskOffsets.Count; i++)
        {
            if (loweredLinkMaskOffsets[i] == offset)
            {
                mask = loweredLinkMaskValues[i];
                return true;
            }
        }

        return false;
    }
    internal void ClearLoweredLinkMaskCache()
    {
        loweredLinkMaskOffsets?.Clear();
        loweredLinkMaskValues?.Clear();
    }

    internal void CacheLoweredLinkMaskForBuilding(Building building, Map map)
    {
        CacheLoweredLinkMaskForBuilding(building, map, building?.Position ?? IntVec3.Invalid,
            building?.Rotation ?? Rot4.North, null);
    }

    internal void CacheLoweredLinkMaskForBuilding(Building building, Map map, IntVec3 anchor, Rot4 rotation,
        IReadOnlyDictionary<IntVec3, LinkFlags> placedLinks)
    {
        if (building == null || map == null)
        {
            return;
        }

        loweredLinkMaskOffsets ??= new List<IntVec3>();
        loweredLinkMaskValues ??= new List<byte>();

        loweredLinkMaskOffsets.Clear();
        loweredLinkMaskValues.Clear();

        if (building.def?.graphicData == null)
        {
            return;
        }

        if (building.Graphic is not Graphic_Linked || building.def.graphicData.linkFlags == LinkFlags.None)
        {
            return;
        }

        foreach (IntVec3 cell in GenAdj.OccupiedRect(anchor, rotation, building.def.Size))
        {
            loweredLinkMaskOffsets.Add(cell - anchor);
            loweredLinkMaskValues.Add((byte)ULS_LiftClipRenderer.ComputeLinkMask(building, cell, map, anchor,
                placedLinks));
        }
    }
}
