using System;
using System.Collections.Generic;
using IsoRim;
using RimWorld;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimShaftFixtures
{
    private readonly ULS_IsoRimLiftPresenter presenter;

    private readonly List<Building_LiftController> memberScratch = new();
    private readonly HashSet<IntVec3> fixtureMemberScratch = new();
    private readonly HashSet<IntVec3> fixturePlaneScratch = new();
    private readonly List<IntVec3> pitScratch = new();
    private readonly List<ULS_IsoRimRuinModel.Placement> ruinPartScratch = new();
    private readonly HashSet<IntVec3> wellSideScratch = new();

    internal ULS_IsoRimShaftFixtures(ULS_IsoRimLiftPresenter presenter)
    {
        this.presenter = presenter;
    }

    private float ShaftDepth(ULS_GroupLiftRun run) => presenter.ShaftDepth(run);

    private static int FixtureReach(float depth)
    {
        int byWallHeight = Math.Max(2, (int)MathF.Ceiling(depth / Math.Max(0.01f, View3D.WallHeight)));
        return Math.Max(byWallHeight, (int)MathF.Ceiling(depth * MathF.Sqrt(3f)) + 1);
    }

    internal int PrintShaftWalls(SectionLayer layer, Map map, CellRect area, List<Building_LiftController> uppers)
    {
        int printedReach = 0;
        if (ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
            {
                if (run.settled || !presenter.Accepts(run) || !run.TryGetStructureVisible01(out _))
                {
                    continue;
                }

                run.CollectMemberCells(fixtureMemberScratch);
                float depth = ShaftDepth(run);
                int reach = FixtureReach(depth);
                bool wellModel = WellModelFor(map, fixtureMemberScratch);
                foreach (IntVec3 cell in fixtureMemberScratch)
                {
                    if (area.Contains(cell) && ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController member) &&
                        (member.def.seeThroughFog || !map.fogGrid.IsFogged(cell)))
                    {
                        PrintCellWalls(layer, map, run, member, cell, depth, wellModel, ULS_IsoRimShaft.WallPass.Base);
                        printedReach = Math.Max(printedReach, reach);
                    }
                }

                fixtureMemberScratch.Clear();
            }
        }

        return Math.Max(printedReach, ULS_IsoRimWallColumn.Print(layer, map, area, uppers));
    }

    internal int PrintShaftFixtures(SectionLayer layer, Map map, CellRect area)
    {
        int groundRows = ULS_IsoRimFloorBand.GroundRows(map);
        int printedReach = 0;
        if (ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
            {
                if (run.settled || !presenter.Accepts(run) || !run.TryGetStructureVisible01(out _))
                {
                    continue;
                }

                run.CollectMemberCells(fixtureMemberScratch);
                float depth = ShaftDepth(run);
                int reach = FixtureReach(depth);
                bool wellModel = WellModelFor(map, fixtureMemberScratch);
                foreach (IntVec3 cell in fixtureMemberScratch)
                {
                    if (area.Contains(cell) && ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController member) &&
                        (member.def.seeThroughFog || !map.fogGrid.IsFogged(cell)))
                    {
                        PrintCellWalls(layer, map, run, member, cell, depth, wellModel, ULS_IsoRimShaft.WallPass.Mark);
                        printedReach = Math.Max(printedReach, reach);
                    }

                    CellRect planeRect = CellRect.SingleCell(cell).ExpandedBy(reach);
                    if (!planeRect.Overlaps(area))
                    {
                        continue;
                    }

                    foreach (IntVec3 planeCell in planeRect.ClipInsideRect(area))
                    {
                        if (TakesDepthPlane(map, groundRows, planeCell, cell) && fixturePlaneScratch.Add(planeCell))
                        {
                            ULS_IsoRimShaft.PrintDepthPlane(layer, planeCell);
                        }
                    }
                }

                fixtureMemberScratch.Clear();
            }
        }

        printedReach = Math.Max(printedReach, PrintRuinPits(layer, map, area));
        fixturePlaneScratch.Clear();
        return printedReach;
    }

    internal int PrintRuinPitParts(SectionLayer layer, Map map, CellRect area)
    {
        presenter.RuinPits.CollectPits(map, pitScratch);
        int printedReach = 0;
        foreach (IntVec3 pit in pitScratch)
        {
            if (area.Contains(pit) && !map.fogGrid.IsFogged(pit))
            {
                ULS_IsoRimRuinModel.PrintCell(layer, map, pit, presenter.RuinPits.IsPitOf, ruinPartScratch);
                printedReach = FixtureReach(ULS_IsoRimRuinPits.Depth);
            }
        }

        pitScratch.Clear();
        return printedReach;
    }

    private int PrintRuinPits(SectionLayer layer, Map map, CellRect area)
    {
        int groundRows = ULS_IsoRimFloorBand.GroundRows(map);
        presenter.RuinPits.CollectPits(map, pitScratch);
        int reach = FixtureReach(ULS_IsoRimRuinPits.Depth);
        int printedReach = 0;
        foreach (IntVec3 pit in pitScratch)
        {
            if (area.Contains(pit) && !map.fogGrid.IsFogged(pit))
            {
                ULS_IsoRimRuinModel.PrintCellMark(layer, map, pit, presenter.RuinPits.IsPitOf, ruinPartScratch);
                printedReach = reach;
            }

            CellRect planeRect = CellRect.SingleCell(pit).ExpandedBy(reach);
            if (!planeRect.Overlaps(area))
            {
                continue;
            }

            foreach (IntVec3 planeCell in planeRect.ClipInsideRect(area))
            {
                if (!map.fogGrid.IsFogged(planeCell) && TakesDepthPlane(map, groundRows, planeCell, pit) &&
                    fixturePlaneScratch.Add(planeCell))
                {
                    ULS_IsoRimShaft.PrintDepthPlane(layer, planeCell);
                }
            }
        }

        pitScratch.Clear();
        return printedReach;
    }

    private bool TakesDepthPlane(Map map, int groundRows, IntVec3 cell, IntVec3 owner)
    {
        return ULS_IsoRimFloorBand.OnGround(groundRows, owner.z) && ULS_IsoRimFloorBand.OnGround(groundRows, cell.z) &&
               !presenter.Index.IsHole(map, cell) && !presenter.RuinPits.IsPit(map, cell) && Floors.HasFloor(map, cell) &&
               !map.terrainGrid.TerrainAt(cell).dontRender;
    }

    private void PrintCellWalls(SectionLayer layer, Map map, ULS_GroupLiftRun run, Building_LiftController member,
        IntVec3 cell, float depth, bool wellModel, ULS_IsoRimShaft.WallPass pass)
    {
        float deckLift = presenter.DeckLift(map, cell);
        Span<ULS_ControllerFrame.EdgeKind> edges = stackalloc ULS_ControllerFrame.EdgeKind[4];
        Span<ULS_ControllerFrame.CornerKind> corners = stackalloc ULS_ControllerFrame.CornerKind[4];
        if (deckLift > 0f)
        {
            ULS_ControllerFrame.Classify(map, cell, member.ControllerGroupId, edges, corners);
        }

        for (int k = 0; k < 4; k++)
        {
            IntVec3 neighbor = ULS_IsoRimShaft.Neighbor(cell, k);
            if (fixtureMemberScratch.Contains(neighbor))
            {
                continue;
            }

            if (wellModel && !OtherOpenShaftAt(map, neighbor, run))
            {
                IntVec3 toward = neighbor - cell;
                ULS_IsoRimShaft.PrintWellSegments(layer, member, cell, k, depth, deckLift,
                    openBack: deckLift > 0f && edges[ULS_IsoRimShaft.ModelSideOf(k)] != ULS_ControllerFrame.EdgeKind.Exposed,
                    toward == IntVec3.North ? ULS_IsoRimControllerModel.WellSlot.Cover
                    : toward == IntVec3.East ? ULS_IsoRimControllerModel.WellSlot.Rib
                    : ULS_IsoRimControllerModel.WellSlot.None, pass);
            }
            else
            {
                ULS_IsoRimShaft.PrintWallSide(layer, cell, k, depth, deckLift, pass);
            }
        }
    }

    internal void CollectWellSides(Map map, List<(IntVec3 cell, int k)> into)
    {
        if (!ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            return;
        }

        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
        {
            if (run.settled || !presenter.Accepts(run) || !run.TryGetStructureVisible01(out _))
            {
                continue;
            }

            run.CollectMemberCells(wellSideScratch);
            if (WellModelFor(map, wellSideScratch))
            {
                foreach (IntVec3 cell in wellSideScratch)
                {
                    if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController member) ||
                        !member.def.seeThroughFog && map.fogGrid.IsFogged(cell))
                    {
                        continue;
                    }

                    for (int k = 0; k < 4; k++)
                    {
                        IntVec3 neighbor = ULS_IsoRimShaft.Neighbor(cell, k);
                        if (!wellSideScratch.Contains(neighbor) && !OtherOpenShaftAt(map, neighbor, run))
                        {
                            into.Add((cell, k));
                        }
                    }
                }
            }

            wellSideScratch.Clear();
        }
    }

    private static bool WellModelFor(Map map, HashSet<IntVec3> cells)
    {
        foreach (IntVec3 cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) &&
                controller.ControllerGroupId >= 1)
            {
                return ULS_IsoRimControllerModel.Applies(controller, shaftOpen: true);
            }
        }

        return false;
    }

    private bool OtherOpenShaftAt(Map map, IntVec3 cell, ULS_GroupLiftRun run)
    {
        return cell.InBounds(map) && ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController other) &&
               other.AttachedLiftRun is { settled: false } otherRun && !ReferenceEquals(otherRun, run) &&
               presenter.Accepts(otherRun) && otherRun.TryGetStructureVisible01(out _);
    }

    internal void DirtyRun(ULS_GroupLiftRun run)
    {
        Map map = null;
        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
        run.CollectDrawMembers(memberScratch);
        foreach (Building_LiftController member in memberScratch)
        {
            map = member.Map;
            minX = Math.Min(minX, member.Position.x);
            minZ = Math.Min(minZ, member.Position.z);
            maxX = Math.Max(maxX, member.Position.x);
            maxZ = Math.Max(maxZ, member.Position.z);
        }

        memberScratch.Clear();
        if (map == null)
        {
            return;
        }

        CellRect members = CellRect.FromLimits(minX, minZ, maxX, maxZ);
        DirtyFixtureSections(map, members.ExpandedBy(1).ClipInsideMap(map), ULS_IsoRimMapMeshFlagDefOf.ULS_LiftShaftWalls);
        DirtyFixtureSections(map, members.ExpandedBy(FixtureReach(ShaftDepth(run))).ClipInsideMap(map),
            ULS_IsoRimMapMeshFlagDefOf.ULS_LiftShaftFixtures);
    }

    private static void DirtyFixtureSections(Map map, CellRect area, MapMeshFlagDef flag)
    {
        const int sectionSize = 17;
        for (int x = area.minX;; x = Math.Min(x + sectionSize, area.maxX))
        {
            for (int z = area.minZ;; z = Math.Min(z + sectionSize, area.maxZ))
            {
                map.mapDrawer.MapMeshDirty(new IntVec3(x, 0, z), flag, regenAdjacentCells: false, regenAdjacentSections: false);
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

    internal void RuinCellsChanged(Map map, CellRect rect)
    {
        presenter.RuinPits.Invalidate(map);
        if (!View3D.Active)
        {
            return;
        }

        CellRect around = rect.ExpandedBy(1).ClipInsideMap(map);
        foreach (IntVec3 cell in around)
        {
            map.mapDrawer.MapMeshDirty(cell, ULS_LiftRenderView.GroundFlags, regenAdjacentCells: false,
                regenAdjacentSections: false);
        }

        IsoCellMap.Dirty(map, around);

        foreach (IntVec3 cell in rect.ClipInsideMap(map))
        {
            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if ((thing.def.size.x > 1 || thing.def.size.z > 1) && thing is not Building_ULS_ControllerRuin)
                {
                    map.mapDrawer.MapMeshDirty(thing.Position, MapMeshFlagDefOf.Things);
                    IsoCellMap.Dirty(map, thing.OccupiedRect().ClipInsideMap(map));
                }
            }
        }

        DirtyFixtureSections(map, rect.ExpandedBy(FixtureReach(ULS_IsoRimRuinPits.Depth)).ClipInsideMap(map),
            ULS_IsoRimMapMeshFlagDefOf.ULS_LiftShaftFixtures);
    }
}
