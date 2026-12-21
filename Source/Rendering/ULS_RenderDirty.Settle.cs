namespace Universal_Lift_Structure;

internal sealed partial class ULS_RenderDirty
{
    internal ULS_SettleFacts ActiveTransfer;
    private static ulong definedFlags;

    internal static bool CanFilterHeld => Sections != null && SectionLayers != null &&
        Patch_MapDrawer_MapMeshDirty_LiftDrawPlan.DrawerMap != null;

    internal void CellChanged(MapDrawer drawer, IntVec3 cell, ulong bits, bool things, bool adjacent, bool adjacentSections)
    {
        if (!things && ActiveTransfer == null) return;
        CellRect changed = CellRect.SingleCell(cell).ExpandedBy(adjacent ? 1 : 0);
        changed.ClipInsideMap(Map);
        bool wire = Patch_PowerNetManager_WireUpdate.Active;
        bool touchesHeld = things && (wire || NearHeld(changed));
        if (ActiveTransfer == null && !touchesHeld) return;
        if (Sections?.Invoke(drawer) is not { } grid) return;
        CellRect reach = adjacentSections ? CellRect.SingleCell(cell).ExpandedBy(Section.Size) : changed;
        reach.ClipInsideMap(Map);
        for (int x = reach.minX / Section.Size; x <= reach.maxX / Section.Size; x++)
        {
            for (int z = reach.minZ / Section.Size; z <= reach.maxZ / Section.Size; z++)
            {
                Section section = grid[x, z];
                if (ActiveTransfer != null)
                {
                    ActiveTransfer.Record(section, bits, touchesHeld, changed, wire);
                }
                else if (section.CellRect.Overlaps(changed))
                {
                    MarkHeld(section);
                }
            }
        }
    }

    private bool NearHeld(CellRect changed)
    {
        if (owner.allControllers.Count == 0) return false;
        CellRect near = changed.ExpandedBy(1).ClipInsideMap(Map);
        EdificeGrid edifices = Map.edificeGrid;
        for (int z = near.minZ; z <= near.maxZ; z++)
        {
            int index = Map.cellIndices.CellToIndex(near.minX, z);
            for (int x = near.minX; x <= near.maxX; x++, index++)
            {
                if (owner.HasControllerAtIndex(index) || edifices[index] is { } edifice && ULS_HeldSet.IsHeld(edifice))
                {
                    return true;
                }
            }
        }
        return false;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void MarkHeld(Section section) => section.dirtyFlags |= ULS_MapMeshFlagDefOf.ULS_HeldThings;

    internal void WholeMapChanged(ulong bits)
    {
        bool things = (bits & MapMeshFlagDefOf.Things) != 0;
        if ((!things && ActiveTransfer == null) || Sections?.Invoke(Map.mapDrawer) is not { } grid) return;
        foreach (Section section in grid)
        {
            if (ActiveTransfer != null) ActiveTransfer.Record(section, bits, things, default, true);
            else MarkHeld(section);
        }
    }

    internal void QueueTransfers(ULS_SettleFacts facts)
    {
        foreach (Section section in facts.wholeHeld)
        {
            if (section.GetLayer(typeof(SectionLayer_ULS_HeldThings)) is { Dirty: false }) MarkHeld(section);
        }
        foreach (Thing thing in facts.held) owner.HeldReprint.QueueHeldReprint(thing);
    }

    internal ulong Refill(Section section, ulong bits, ULS_SettleFacts facts)
    {
        View view = CurrentView?.Invoke() ?? View.Flat;
        if (facts == null || !ULS_LiftPresentation.AnimationActive(Map) || !CanFilterHeld || view == View.Unmanaged)
        {
            return (bits & MapMeshFlagDefOf.Things) == 0 ? bits : bits | ULS_MapMeshFlagDefOf.ULS_HeldThings;
        }
        if (definedFlags == 0)
        {
            foreach (MapMeshFlagDef def in DefDatabase<MapMeshFlagDef>.AllDefsListForReading) definedFlags |= def;
        }
        ulong unknown = facts.unknown.GetValueOrDefault(section);
        ulong inputs = bits & definedFlags;
        if ((inputs & MapMeshFlagDefOf.Things) != 0) inputs |= ULS_MapMeshFlagDefOf.ULS_HeldThings;
        Notice notice = new(Map, section.botLeft, Change.Settle, inputs, false, false, null, false, false);
        foreach (SectionLayer layer in SectionLayers(section))
        {
            if ((layer.relevantChangeTypes & notice.bits) == 0) continue;
            Type type = layer.GetType();
            if (view != View.Model || !ModelLayers.TryGetValue(type, out Row row)) Layers.TryGetValue(type, out row);
            bool dirty = row.refill switch
            {
                RefillRule.Things => facts.printed.Contains(section) || (unknown & MapMeshFlagDefOf.Things) != 0,
                RefillRule.Damage => facts.damaged.Contains(section) ||
                    (unknown & ((ulong)MapMeshFlagDefOf.BuildingsDamage | MapMeshFlagDefOf.Buildings)) != 0,
                RefillRule.Terrain => facts.terrain.Contains(section) || (unknown & MapMeshFlagDefOf.Terrain) != 0,
                RefillRule.Held => facts.wholeHeld.Contains(section),
                _ => true
            };
            if (dirty) Wake(notice, section, layer);
        }
        return bits & ~definedFlags;
    }
}
