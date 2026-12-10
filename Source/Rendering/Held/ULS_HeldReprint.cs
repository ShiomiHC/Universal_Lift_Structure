namespace Universal_Lift_Structure;

internal sealed class ULS_HeldReprint
{
    private readonly ULS_ControllerGroupMapComponent groupComp;

    internal ULS_HeldReprint(ULS_ControllerGroupMapComponent groupComp)
    {
        this.groupComp = groupComp;
    }

    private SectionLayer_ThingsGeneral heldPrintDraft;

    internal SectionLayer_ThingsGeneral HeldPrintDraft =>
        heldPrintDraft ??= new SectionLayer_ThingsGeneral(groupComp.map.mapDrawer.SectionAt(IntVec3.Zero));

    internal void DirtyAllHeldCells()
    {
        ulong flags = (ulong)MapMeshFlagDefOf.Things;
        foreach (Building_LiftController controller in groupComp.allControllers)
        {
            if (controller is not { Spawned: true })
            {
                continue;
            }

            foreach (IntVec3 cell in controller.OccupiedRect())
            {
                groupComp.map.mapDrawer.MapMeshDirty(cell, flags | (ulong)ULS_MapMeshFlagDefOf.ULS_ControllerLook,
                    regenAdjacentCells: false, regenAdjacentSections: false);
                groupComp.map.mapDrawer.MapMeshDirty(cell, (ulong)MapMeshFlagDefOf.Buildings, regenAdjacentCells: true,
                    regenAdjacentSections: false);
            }

            if (groupComp.map.edificeGrid[controller.Position] is { } edifice && edifice.Position == controller.Position)
            {
                foreach (IntVec3 cell in edifice.OccupiedRect())
                {
                    if (cell.InBounds(groupComp.map))
                    {
                        groupComp.map.mapDrawer.MapMeshDirty(cell, flags, regenAdjacentCells: false, regenAdjacentSections: false);
                        groupComp.map.mapDrawer.MapMeshDirty(cell, (ulong)MapMeshFlagDefOf.Buildings, regenAdjacentCells: true,
                            regenAdjacentSections: false);
                    }
                }
            }
        }
    }

    internal void DirtyHeldShadowFootprint(IntVec3 controllerPosition)
    {
        if (!ULS_LiftPresentation.AnimationActive || !controllerPosition.InBounds(groupComp.map) ||
            groupComp.map.edificeGrid[controllerPosition] is not { } edifice || edifice.Position != controllerPosition)
        {
            return;
        }

        foreach (IntVec3 cell in edifice.OccupiedRect())
        {
            if (cell.InBounds(groupComp.map))
            {
                groupComp.map.mapDrawer.MapMeshDirty(cell, (ulong)MapMeshFlagDefOf.Buildings, regenAdjacentCells: true,
                    regenAdjacentSections: false);
            }
        }
    }

    internal bool FillHeldEdgeShadowMask(Section section, bool[] mask)
    {
        if (!ULS_LiftPresentation.AnimationActive || groupComp.allControllers.Count == 0)
        {
            return false;
        }

        CellRect rect = section.CellRect;
        bool any = false;
        foreach (IntVec3 caster in rect.ExpandedBy(1))
        {
            if (!caster.InBounds(groupComp.map) || groupComp.map.edificeGrid[caster] is not { } building || !building.def.castEdgeShadows ||
                !(ULS_HeldSet.IsHeld(building) || groupComp.RenderView.IsInFlightStructure(building)))
            {
                continue;
            }

            if (!any)
            {
                Array.Clear(mask);
                any = true;
            }

            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    IntVec3 cell = new IntVec3(caster.x + dx, 0, caster.z + dz);
                    if (rect.Contains(cell))
                    {
                        mask[cell.x - section.botLeft.x + (cell.z - section.botLeft.z) * Section.Size] = true;
                    }
                }
            }
        }

        return any;
    }

    private readonly Dictionary<Thing, SectionLayer_ULS_HeldThings> heldPieceLayers =
        new Dictionary<Thing, SectionLayer_ULS_HeldThings>();

    private readonly Dictionary<IntVec3, int> heldThingsLayerRevisions = new Dictionary<IntVec3, int>();

    private readonly List<Thing> heldReprintQueue = new List<Thing>();
    private readonly HashSet<Thing> heldReprintQueued = new HashSet<Thing>();
    private readonly HashSet<SectionLayer_ULS_HeldThings> heldSpliceScratch = new HashSet<SectionLayer_ULS_HeldThings>();

    internal void NoteHeldPiece(Thing thing, SectionLayer_ULS_HeldThings layer)
    {
        heldPieceLayers[thing] = layer;
    }

    internal void ForgetHeldPiece(Thing thing, SectionLayer_ULS_HeldThings layer)
    {
        if (heldPieceLayers.TryGetValue(thing, out SectionLayer_ULS_HeldThings owner) && ReferenceEquals(owner, layer))
        {
            heldPieceLayers.Remove(thing);
        }
    }

    internal void NoteHeldThingsLayerChanged(Section section)
    {
        heldThingsLayerRevisions.TryGetValue(section.botLeft, out int revision);
        heldThingsLayerRevisions[section.botLeft] = revision + 1;
        groupComp.RenderView.CellIndex.Report(section.CellRect, ULS_CellChangeKind.HeldLayer);
    }

    internal int HeldThingsLayerRevision(Section section)
    {
        heldThingsLayerRevisions.TryGetValue(section.botLeft, out int revision);
        return revision;
    }

    internal void QueueHeldReprint(Thing thing)
    {
        if (thing != null && heldReprintQueued.Add(thing))
        {
            heldReprintQueue.Add(thing);
        }
    }

    internal void QueueHeldNeighborhood(CellRect cells)
    {
        foreach (IntVec3 cell in cells.ExpandedBy(1))
        {
            if (cell.InBounds(groupComp.map) && groupComp.PassageControllerAt(cell) is { } controller)
            {
                QueueHeldReprint(controller);
            }
        }
    }

    internal void FlushHeldReprints()
    {
        if (heldReprintQueue.Count == 0)
        {
            return;
        }

        heldSpliceScratch.Clear();
        for (int i = 0; i < heldReprintQueue.Count; i++)
        {
            Thing thing = heldReprintQueue[i];
            heldPieceLayers.TryGetValue(thing, out SectionLayer_ULS_HeldThings owner);
            if (!ULS_HeldSet.IsHeld(thing) ||
                !ULS_HeldSet.PassesThingsLayerFilter(thing, groupComp.map, requireAddToMapMesh: true))
            {
                if (owner != null)
                {
                    owner.RemovePiece(thing);
                    heldPieceLayers.Remove(thing);
                    heldSpliceScratch.Add(owner);
                }

                continue;
            }

            Section section = groupComp.map.mapDrawer.SectionAt(thing.Position);
            if (section.GetLayer(typeof(SectionLayer_ULS_HeldThings)) is not SectionLayer_ULS_HeldThings layer)
            {
                throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_HeldLayer_LayerMissing",
                    section.botLeft));
            }

            bool rebuildPending = layer.Dirty || (section.dirtyFlags & (ulong)MapMeshFlagDefOf.Things) != 0UL;
            if (ReferenceEquals(owner, layer))
            {
                if (rebuildPending)
                {
                    continue;
                }

                layer.Reprint(groupComp, thing);
                heldSpliceScratch.Add(layer);
                continue;
            }

            if (owner != null)
            {
                owner.RemovePiece(thing);
                heldPieceLayers.Remove(thing);
                heldSpliceScratch.Add(owner);
            }

            if (rebuildPending || thing is Building building && groupComp.RenderView.IsInFlightStructure(building) &&
                groupComp.RenderView.HasDeferredThingsDirty(section))
            {
                continue;
            }

            ULS_LogText.Report("ULS_Log_Error_Visual_HeldLayer_PieceMissing", thing.LabelCap, thing.Position);
            groupComp.map.mapDrawer.MapMeshDirty(thing.Position, (ulong)MapMeshFlagDefOf.Things, regenAdjacentCells: false,
                regenAdjacentSections: false);
        }

        heldReprintQueue.Clear();
        heldReprintQueued.Clear();
        foreach (SectionLayer_ULS_HeldThings layer in heldSpliceScratch)
        {
            layer.ApplyPendingSplice(groupComp);
        }

        heldSpliceScratch.Clear();
    }

    internal void DriveDetachedHeld(CellRect cells, Building heldStructure, bool thingsAdjacent)
    {
        QueueHeldNeighborhood(cells);
        groupComp.RenderView.CellIndex.Report(thingsAdjacent ? cells.ExpandedBy(1) : cells, ULS_CellChangeKind.Things);
        if (heldStructure != null)
        {
            QueueHeldReprint(heldStructure);
        }

        if (ULS_HeldSet.CellsHaveUnheldPrint(groupComp.map, cells))
        {
            DirtyThingsCells(cells, thingsAdjacent);
        }
    }

    internal void DirtyThingsCells(CellRect cells, bool adjacent)
    {
        foreach (IntVec3 cell in cells)
        {
            if (cell.InBounds(groupComp.map))
            {
                groupComp.map.mapDrawer.MapMeshDirty(cell, (ulong)MapMeshFlagDefOf.Things, adjacent, regenAdjacentSections: false);
            }
        }
    }
}
