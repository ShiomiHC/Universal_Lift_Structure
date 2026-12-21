using static Universal_Lift_Structure.ULS_LiftRenderView;
using F = Universal_Lift_Structure.ULS_MapMeshFlagDefOf;

namespace Universal_Lift_Structure;

internal sealed partial class ULS_RenderDirty
{
    internal static ulong AllFlags => LookFlags | F.ULS_LoweredGhosts | F.ULS_HeldThings | F.ULS_HeldSunShadows |
        F.ULS_HeldEdgeShadows | Walls | Fixtures | Pits;

    private readonly record struct LiftRule(ulong frame, ulong content, bool adjacent, bool drive);

    private static ulong ContentFlags => (ulong)F.ULS_OverviewCellMarks | F.ULS_LoweredGhosts;
    private static LiftRule StartRule(Map map) => new(FrameFlags, ContentFlags, false, ULS_LiftPresentation.AnimationActive(map));
    private static LiftRule FinishRule(Map map) => StartRule(map);
    private static LiftRule ReprintRule => new(FrameFlags, ContentFlags, true, false);
    private static LiftRule ThresholdRule(Map map) => ULS_LiftPresentation.AnimationActive(map) ? default : new(LookFlags, 0, true, false);
    private static LiftRule PillarRule => new(FrameFlags, 0, true, true);
    private static LiftRule SegmentRule => new(0, F.ULS_LoweredGhosts, false, false);
    private static LiftRule HideRule(Map map) => new(LookFlags | Walls | Fixtures, 0, true, ULS_LiftPresentation.AnimationActive(map));
    private static LiftRule LegacyRule => new(FrameFlags, ContentFlags | Walls | Fixtures, true, false);
    private static LiftRule AnimationRule => new(AllFlags & ~Pits, 0, false, false);

    private static bool FrameAdjacent(LiftRule rule, Building_LiftController member, bool ground) =>
        rule.adjacent || ground || MayToggleShown(member);

    private void Shadows(Building structure, CellRect footprint, bool wide = false)
    {
        bool sun = structure?.def.staticSunShadowHeight > 0f;
        bool edge = CastsNeighborEdgeShadow(structure);
        if (sun && ULS_DrawCompatHooks.NorthShadowStrip?.Invoke() == true)
        {
            for (int x = footprint.minX; x <= footprint.maxX; x++)
            {
                IntVec3 cell = new(x, 0, footprint.minZ - 1);
                Mark(cell, F.ULS_HeldSunShadows);
                Notify(wide ? Change.Reprint : Change.StartStop, cell, MapMeshFlagDefOf.Buildings, south: true);
            }
        }

        foreach (IntVec3 cell in footprint)
        {
            if (sun)
            {
                Mark(cell, F.ULS_HeldSunShadows, wide);
            }
            if (edge)
            {
                Mark(cell, F.ULS_HeldEdgeShadows, true);
            }
        }
    }

    internal void Registration(IntVec3 cell)
    {
        Mark(cell, F.ULS_HeldThings);
        if (Map.edificeGrid[cell] is { } building && building.Position == cell)
        {
            foreach (IntVec3 covered in building.OccupiedRect())
            {
                Mark(covered, F.ULS_HeldThings);
            }
        }
    }

    internal void Hide(Building_LiftController controller)
    {
        LiftRule rule = HideRule(Map);
        CellRect rect = controller.OccupiedRect();
        foreach (IntVec3 cell in rect.ExpandedBy(rule.adjacent ? 1 : 0).ClipInsideMap(Map))
        {
            Notify(Change.Hide, cell, MapMeshFlagDefOf.Buildings, true, water: Comp_ULS_ControllerDeck.IsWaterVariant(controller));
            Notify(Change.Hide, cell, MapMeshFlagDefOf.Things, water: Comp_ULS_ControllerDeck.IsWaterVariant(controller));
            Mark(cell, rule.frame);
        }
        if (controller.AttachedLiftRun is { } run)
        {
            ULS_LiftPresenter.NotifyShaftFixturesChanged(run);
        }
        else
        {
            ULS_LiftPresenter.NotifyLoweredChanged(controller);
        }

        if (rule.drive && !Comp_ULS_ControllerDeck.IsWaterVariant(controller))
        {
            QueueHeldNeighborhood(rect);
        }
    }

    internal void Legacy(IntVec3 cell)
    {
        Notify(Change.Legacy, cell, MapMeshFlagDefOf.Things, true, true);
        Notify(Change.Legacy, cell, MapMeshFlagDefOf.Buildings, true, true);
        LiftRule rule = LegacyRule;
        Mark(cell, rule.frame | rule.content, rule.adjacent);
        if (Map.edificeGrid[cell] is { } structure && structure.Position == cell)
        {
            Shadows(structure, structure.OccupiedRect(), rule.adjacent);
        }
    }

    internal void Detach(Building_LiftController member, bool ownedGround, Building structure, CellRect footprint)
    {
        LiftRule rule = FinishRule(Map);
        bool adjacent = FrameAdjacent(rule, member, ownedGround);
        DirtyStructureAppearance(footprint, structure, Change.StartStop, thingsAdjacent: adjacent,
            buildingsAdjacent: CastsNeighborEdgeShadow(structure),
            powerGrid: structure != null && PrintsPowerGrid(structure) || owner.RenderView.CellsPrintPowerGrid(footprint),
            things: !rule.drive);
        foreach (IntVec3 cell in member.OccupiedRect())
        {
            Mark(cell, rule.frame, adjacent);
            Mark(cell, rule.content);
        }
        Shadows(structure, footprint);
        if (rule.drive)
        {
            DriveDetachedHeld(footprint, structure, MayToggleShown(member));
        }
    }

    internal void Segment(Building_LiftController member, CellRect footprint, bool edge)
    {
        foreach (IntVec3 cell in footprint)
        {
            if (edge)
            {
                Mark(cell, F.ULS_HeldEdgeShadows, true);
            }
            Notify(Change.Segment, cell, MapMeshFlagDefOf.Buildings, edge);
        }
        foreach (IntVec3 cell in member.OccupiedRect())
        {
            Mark(cell, SegmentRule.content);
            Notify(Change.Segment, cell, MapMeshFlagDefOf.Things);
        }
    }

    internal void Pillar(Building_LiftController member)
    {
        CellRect rect = member.OccupiedRect();
        LiftRule rule = PillarRule;
        if (rule.drive)
        {
            QueueHeldNeighborhood(rect);
        }
        foreach (IntVec3 cell in rect)
        {
            Mark(cell, rule.frame, rule.adjacent);
            Notify(Change.Segment, cell, (ulong)MapMeshFlagDefOf.Things | MapMeshFlagDefOf.Terrain, rule.adjacent);
        }
    }

    internal void SyncLightBlockers(List<(Building structure, bool blocks)> changes)
    {
        Section[,] grid = Sections?.Invoke(Map.mapDrawer);
        using var _ = new PooledList<ulong>(out var before);
        if (grid != null)
        {
            foreach (Section section in grid)
            {
                before.Add(section.dirtyFlags);
            }
        }

        foreach ((Building structure, bool blocks) in changes)
        {
            SetLightBlocking(structure, blocks);
        }

        if (grid != null)
        {
            int index = 0;
            foreach (Section section in grid)
            {
                section.dirtyFlags &= before[index++] | (ulong)MapMeshFlagDefOf.GroundGlow;
            }
        }
    }

    internal static void SetLightBlocking(Building structure, bool blocks)
    {
        GlowGrid glow = structure.Map.glowGrid;
        foreach (IntVec3 cell in structure.OccupiedRect())
        {
            if (blocks)
            {
                glow.LightBlockerAdded(cell);
            }
            else
            {
                glow.LightBlockerRemoved(cell);
            }
        }
    }

    internal void DirtyInFlightMembershipFlip(Building structure)
    {
        if (structure.Spawned && structure.Map != owner.map)
        {
            return;
        }

        DirtyCrackSources(structure);
        if (!structure.Spawned)
        {
            return;
        }

        CellRect footprint = structure.OccupiedRect();
        bool held = ULS_HeldSet.IsHeld(structure);
        if (held)
        {
            owner.HeldReprint.QueueHeldReprint(structure);
            owner.RenderView.CellIndex.Report(footprint, ULS_CellChangeKind.Things);
        }

        Shadows(structure, footprint);
        DirtyStructureAppearance(footprint, structure, Change.StartStop, thingsAdjacent: false,
            buildingsAdjacent: CastsNeighborEdgeShadow(structure), powerGrid: PrintsPowerGrid(structure),
            things: !held);
    }

    private void DirtyCrackSources(Building structure)
    {
        if (!Damaged(structure) || !BuildingsDamageSectionLayerUtility.UsesLinkableCornersAndEdges(structure) ||
            (CurrentView?.Invoke() ?? View.Flat) != View.Flat)
        {
            return;
        }

        DirtySource(structure.Position + IntVec3.West);
        DirtySource(structure.Position + IntVec3.South);

        void DirtySource(IntVec3 cell)
        {
            if (cell.InBounds(Map) && Map.edificeGrid[cell] is { } neighbor && neighbor.def == structure.def && Damaged(neighbor))
            {
                Notify(Change.StartStop, cell, MapMeshFlagDefOf.BuildingsDamage);
            }
        }
    }

    private void DirtyStructureAppearance(CellRect cells, Building structure, Change change, bool thingsAdjacent,
        bool buildingsAdjacent = true, bool powerGrid = true, bool things = true)
    {
        ulong flags = (things ? (ulong)MapMeshFlagDefOf.Things : 0UL) |
                      (ulong)MapMeshFlagDefOf.BuildingsDamage |
                      (powerGrid ? (ulong)MapMeshFlagDefOf.PowerGrid : 0UL);
        foreach (IntVec3 cell in cells)
        {
            DirtyPresentationCell(change, cell, flags, thingsAdjacent, buildingsAdjacent, structure);
        }
    }

    private void DirtyPresentationCell(Change change, IntVec3 cell, ulong ownFlags, bool ownAdjacent, bool buildingsAdjacent,
        Building structure = null)
    {
        if (!cell.InBounds(owner.map))
        {
            return;
        }

        ulong buildings = (ulong)MapMeshFlagDefOf.Buildings;
        if (ownAdjacent == buildingsAdjacent)
        {
            Notify(change, cell, ownFlags | buildings, ownAdjacent, structure: structure);
            return;
        }

        Notify(change, cell, ownFlags, ownAdjacent, structure: structure);
        Notify(change, cell, buildings, buildingsAdjacent, structure: structure);
    }

    internal void Run(ULS_GroupLiftRun run, bool handOver, bool narrow, bool ownedGround)
    {
        Map currentMap = Map;
        Change change = narrow ? Change.StartStop : Change.Reprint;
        LiftRule rule = handOver ? ThresholdRule(Map) : narrow ? StartRule(Map) : ReprintRule;
        if (handOver)
        {
            if (rule.frame != 0)
            {
                DirtyMemberCells(run, rule.frame, rule.adjacent);
            }

            return;
        }

        ULS_LiftPresenter.NotifyShaftFixturesChanged(run);
        bool powerGrid = owner.RenderView.RunPrintsPowerGrid(run);
        ulong flags = (ulong)MapMeshFlagDefOf.Things |
                      (ulong)MapMeshFlagDefOf.BuildingsDamage |
                      (powerGrid ? (ulong)MapMeshFlagDefOf.PowerGrid : 0UL);
        bool groundAdjacent = ownedGround || run.ownsGround;

        bool heldDrive = rule.drive;
        if (heldDrive)
        {
            flags &= ~(ulong)MapMeshFlagDefOf.Things;
        }

        bool shadowStructure = !narrow;
        if (narrow)
        {
            foreach (Building structure in run.structureRecords.Keys)
            {
                shadowStructure |= CastsNeighborEdgeShadow(structure);
            }
        }

        for (int i = 0; i < run.members.Count; i++)
        {
            if (run.members[i] is not { Spawned: true } member)
            {
                continue;
            }

            ulong memberFlags = (Comp_ULS_ControllerDeck.IsWaterVariant(member)
                ? flags | (ulong)MapMeshFlagDefOf.Terrain
                : flags);
            bool ownAdjacent = FrameAdjacent(rule, member, groundAdjacent);
            foreach (IntVec3 cell in member.OccupiedRect())
            {
                Mark(cell, rule.content, rule.adjacent);
                Mark(cell, rule.frame, ownAdjacent);
                DirtyPresentationCell(change, cell, memberFlags, ownAdjacent, shadowStructure);
            }

            if (heldDrive)
            {
                CellRect rect = member.OccupiedRect();
                bool thingsAdjacent = MayToggleShown(member);
                QueueHeldNeighborhood(rect);
                owner.RenderView.CellIndex.Report(thingsAdjacent ? rect.ExpandedBy(1) : rect, ULS_CellChangeKind.Things);
                if (ULS_HeldSet.CellsHaveUnheldPrint(currentMap, rect))
                {
                    DirtyThingsCells(rect, thingsAdjacent);
                }
            }
        }

        foreach (KeyValuePair<Building, ULS_LiftStructureRecord> pair in run.structureRecords)
        {
            Building structure = pair.Key;
            if (structure?.def == null || !pair.Value.expectedPosition.IsValid)
            {
                continue;
            }

            Rot4 rotation = run.TryGetStructureDrawPose(structure, out _, out Rot4 drawRot)
                ? drawRot
                : structure.Rotation;
            CellRect footprint = GenAdj.OccupiedRect(pair.Value.expectedPosition, rotation, structure.def.Size);
            bool driveStructure = heldDrive && (!run.OnMap(structure) || ULS_HeldSet.IsHeld(structure));
            if (driveStructure)
            {
                if (run.OnMap(structure))
                {
                    owner.HeldReprint.QueueHeldReprint(structure);
                }

                owner.RenderView.CellIndex.Report(footprint, ULS_CellChangeKind.Things);
            }

            Shadows(structure, footprint, !narrow);
            DirtyStructureAppearance(footprint, run.OnMap(structure) ? structure : null, change, thingsAdjacent: !narrow,
                buildingsAdjacent: !narrow || CastsNeighborEdgeShadow(structure), powerGrid: powerGrid,
                things: !driveStructure);
        }
    }

    private void DirtyMemberCells(ULS_GroupLiftRun run, ulong flags, bool adjacent)
    {
        Map currentMap = owner.map;
        for (int i = 0; i < run.members.Count; i++)
        {
            if (run.members[i] is not { Spawned: true } member)
            {
                continue;
            }

            ulong memberFlags = (ulong)MapMeshFlagDefOf.Things;
            if (Comp_ULS_ControllerDeck.IsWaterVariant(member))
            {
                memberFlags |= MapMeshFlagDefOf.Terrain;
            }
            foreach (IntVec3 cell in member.OccupiedRect())
            {
                if (cell.InBounds(currentMap))
                {
                    Mark(cell, flags, adjacent);
                    Notify(Change.Threshold, cell, memberFlags, adjacent);
                }
            }
        }
    }

    private void QueueHeldNeighborhood(CellRect cells)
    {
        foreach (IntVec3 cell in cells.ExpandedBy(1))
        {
            if (!cell.InBounds(owner.map) || owner.PassageControllerAt(cell) is not { } controller)
            {
                continue;
            }

            owner.HeldReprint.QueueHeldReprint(controller);
            if (cells.Contains(cell) && Comp_ULS_ControllerDeck.IsWaterVariant(controller) &&
                owner.map.edificeGrid[cell] is { } edifice && edifice.Position == cell)
            {
                owner.HeldReprint.QueueHeldReprint(edifice);
            }
        }
    }

    private void DriveDetachedHeld(CellRect cells, Building heldStructure, bool thingsAdjacent)
    {
        QueueHeldNeighborhood(cells);
        owner.RenderView.CellIndex.Report(thingsAdjacent ? cells.ExpandedBy(1) : cells, ULS_CellChangeKind.Things);
        if (heldStructure != null)
        {
            owner.HeldReprint.QueueHeldReprint(heldStructure);
        }

        if (ULS_HeldSet.CellsHaveUnheldPrint(owner.map, cells))
        {
            DirtyThingsCells(cells, thingsAdjacent);
        }
    }

    private void DirtyThingsCells(CellRect cells, bool adjacent)
    {
        foreach (IntVec3 cell in cells)
        {
            if (cell.InBounds(owner.map))
            {
                Notify(Change.StartStop, cell, MapMeshFlagDefOf.Things, adjacent);
            }
        }
    }

    internal void DirtyAllHeldCells()
    {
        void Reprint(IntVec3 cell)
        {
            Mark(cell, AnimationRule.frame);
            Notify(Change.Animation, cell, MapMeshFlagDefOf.Things);
            Notify(Change.Animation, cell, MapMeshFlagDefOf.Buildings, true);
        }

        foreach (Building_LiftController controller in owner.allControllers)
        {
            if (controller is not { Spawned: true })
            {
                continue;
            }

            foreach (IntVec3 cell in controller.OccupiedRect())
            {
                Reprint(cell);
            }

            if (owner.map.edificeGrid[controller.Position] is { } edifice && edifice.Position == controller.Position)
            {
                foreach (IntVec3 cell in edifice.OccupiedRect())
                {
                    if (cell.InBounds(owner.map))
                    {
                        Reprint(cell);
                    }
                }
            }
        }
    }
}
