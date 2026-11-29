using System;
using System.Collections.Generic;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimWallColumn
{
    private const float InnerPanelOutset = 0.044f;

    [ULS_ScratchBuffer]
    private static readonly List<int> vertsBefore = new();

    internal static int Print(SectionLayer layer, Map map, CellRect area)
    {
        Func<Map, IntVec3, bool> isColumn = ULS_FloorCompatHooks.IsLiftColumn;
        if (isColumn == null || !Floors.On || !ULS_IsoRimTakeover.StaticModelView)
        {
            return 0;
        }

        int reach = 0;
        Span<ULS_ControllerFrame.EdgeKind> edges = stackalloc ULS_ControllerFrame.EdgeKind[4];
        Span<ULS_ControllerFrame.CornerKind> corners = stackalloc ULS_ControllerFrame.CornerKind[4];
        CutTags.Enabled = ShaderCut.On;
        try
        {
            foreach (IntVec3 below in area)
            {
                if (Floors.FloorOfRow(below.z) < 0 || map.fogGrid.IsFogged(below) || !isColumn(map, below))
                {
                    continue;
                }

                IntVec3 above = Floors.Stacked(map, below, 1);
                Building_LiftController upper = above.IsValid ? above.GetFirstThing<Building_LiftController>(map) : null;
                if (upper == null)
                {
                    throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_IsoRim_WallColumnNoController", below,
                        above));
                }

                Floors.ColumnFloor(map, above, out float upperHeight, out _);
                Floors.ColumnFloor(map, below, out float lowerHeight, out _);
                float top = ColumnTop(map, below, upperHeight - lowerHeight);
                ULS_ControllerFrame.Classify(map, above, upper.ControllerGroupId, edges, corners);
                bool auto = ULS_ControllerFrame.IsAutoLook(map, upper);
                Color32 panelTint = ULS_IsoRimControllerModel.WellPanelTint(upper);
                reach = Math.Max(reach, ULS_IsoRimLoweredPrint.Collect(map, below, above, upper, upperHeight - lowerHeight));
                int mark = CutTags.Mark(layer);
                for (int side = 0; side < 4; side++)
                {
                    if (edges[side] != ULS_ControllerFrame.EdgeKind.Exposed)
                    {
                        continue;
                    }

                    ULS_ControllerFrame.StripEnds(edges, corners, side, out int start, out int end);
                    PrintShellColumn(layer, upper, below, side, start * ULS_IsoRimControllerModel.EndCount + end, auto,
                        top);

                    int k = ULS_IsoRimShaft.ModelSideOf(side);
                    ULS_IsoRimShaft.PrintFlatFace(layer, below, k, InnerPanelOutset, 0f, top,
                        PanelEndExtend(edges, corners, k, (k + 3) % 4), PanelEndExtend(edges, corners, k, (k + 1) % 4),
                        panelTint);
                }

                CutTags.Apply(layer, mark, below, ShaderCut.Lower);
                ULS_IsoRimLoweredPrint.Write(layer, map, below, above, upper, edges, auto, upperHeight - lowerHeight);
                ULS_IsoRimLoweredPrint.Discard();
                PrintBottom(layer, below, edges, ULS_IsoRimControllerModel.WellPanelColor(upper));
            }
        }
        finally
        {
            ULS_IsoRimLoweredPrint.Discard();
            CutTags.Enabled = false;
        }

        return reach;
    }

    private static float ColumnTop(Map map, IntVec3 below, float storey)
    {
        Building wall = below.GetEdifice(map);
        return !ShaderCut.On && WallBoxes.IsCut(map, below, wall) ? WallBoxes.BlockHeightAt(map, below) : storey;
    }

    private static int PanelEndExtend(ReadOnlySpan<ULS_ControllerFrame.EdgeKind> edges,
        ReadOnlySpan<ULS_ControllerFrame.CornerKind> corners, int k, int adjacent)
    {
        if (Exposed(edges, adjacent))
        {
            return 1;
        }

        int m1 = ULS_IsoRimShaft.ModelSideOf(k);
        int m2 = ULS_IsoRimShaft.ModelSideOf(adjacent);
        int corner = m2 == (m1 + 1) % 4 ? m1 : m2;
        return corners[corner] == ULS_ControllerFrame.CornerKind.Empty ? 0 : -1;
    }

    internal const float BottomLift = 0.01f;

    private static void PrintBottom(SectionLayer layer, IntVec3 cell, ReadOnlySpan<ULS_ControllerFrame.EdgeKind> edges,
        Color32 color)
    {
        LayerSubMesh subMesh = MeshWriter.Sub(layer, R3DMaterials.Lit(0));
        float x0 = cell.x - (Exposed(edges, 3) ? InnerPanelOutset : 0f);
        float x1 = cell.x + 1 + (Exposed(edges, 1) ? InnerPanelOutset : 0f);
        float z0 = cell.z - (Exposed(edges, 0) ? InnerPanelOutset : 0f);
        float z1 = cell.z + 1 + (Exposed(edges, 2) ? InnerPanelOutset : 0f);
        float y = BottomLift / View3D.Squash;
        var sw = new Vector3(x0, y, z0);
        var nw = new Vector3(x0, y, z1);
        var ne = new Vector3(x1, y, z1);
        var se = new Vector3(x1, y, z0);
        MeshWriter.Quad(subMesh, sw, nw, ne, se, color);
        MeshWriter.Quad(subMesh, sw, se, ne, nw, color);
    }

    private static bool Exposed(ReadOnlySpan<ULS_ControllerFrame.EdgeKind> edges, int k)
    {
        return edges[ULS_IsoRimShaft.ModelSideOf(k)] == ULS_ControllerFrame.EdgeKind.Exposed;
    }

    private static void PrintShellColumn(SectionLayer layer, Thing upper, IntVec3 below, int side, int strip,
        bool auto, float columnTop)
    {
        RecordVertexCounts(layer);
        for (float top = columnTop; top > 0f; top -= 1f)
        {
            ULS_IsoRimControllerModel.WriteShell(layer, upper, below, side, strip, auto, top - 1f);
        }

        ClampNewVerticesToFloor(layer);
    }

    private static void RecordVertexCounts(SectionLayer layer)
    {
        vertsBefore.Clear();
        foreach (LayerSubMesh subMesh in layer.subMeshes)
        {
            vertsBefore.Add(subMesh.verts.Count);
        }
    }

    private static void ClampNewVerticesToFloor(SectionLayer layer)
    {
        for (int s = 0; s < layer.subMeshes.Count; s++)
        {
            List<Vector3> verts = layer.subMeshes[s].verts;
            for (int i = s < vertsBefore.Count ? vertsBefore[s] : 0; i < verts.Count; i++)
            {
                Vector3 v = verts[i];
                if (v.y < 0f)
                {
                    v.y = 0f;
                    verts[i] = v;
                }
            }
        }

        vertsBefore.Clear();
    }

    internal static bool ReplacesThing(Thing thing)
    {
        return thing is Building building && building.def.IsEdifice() && Floors.On && ULS_IsoRimTakeover.StaticModelView &&
               ULS_FloorCompatHooks.IsLiftColumn?.Invoke(building.Map, building.Position) == true;
    }

    internal static void RegenerateForCut(Map map, IntVec3 sectionCell)
    {
        if (ShaderCut.On || map?.mapDrawer == null || !sectionCell.InBounds(map))
        {
            return;
        }

        Section section = map.mapDrawer.SectionAt(sectionCell);
        CellRect rect = section.CellRect;
        foreach (IntVec3 below in Columns(map))
        {
            if (rect.Contains(below))
            {
                section.GetLayer(typeof(SectionLayer_ULS_IsoRimShaftWalls)).Regenerate();
                return;
            }
        }
    }

    internal static void DirtyAllForCut(Map map)
    {
        if (ShaderCut.On || map?.mapDrawer == null)
        {
            return;
        }

        foreach (IntVec3 below in Columns(map))
        {
            map.mapDrawer.MapMeshDirty(below, ULS_IsoRimMapMeshFlagDefOf.ULS_LiftShaftFixtures, regenAdjacentCells: false,
                regenAdjacentSections: false);
        }
    }

    private static Map floorsOnMap;

    internal static bool FloorsWatchEmpty => floorsOnMap == null;

    internal static void ClearFloorsWatch()
    {
        floorsOnMap = null;
    }

    internal static void AfterFloorsFrame()
    {
        Map map = Floors.On ? Find.CurrentMap : null;
        if (map == floorsOnMap)
        {
            return;
        }

        floorsOnMap = map;
        if (map != null)
        {
            DirtyAll(map);
        }
    }

    private static void DirtyAll(Map map)
    {
        foreach (IntVec3 below in Columns(map))
        {
            map.mapDrawer.MapMeshDirty(below, MapMeshFlagDefOf.Things, regenAdjacentCells: false, regenAdjacentSections: false);
            map.mapDrawer.MapMeshDirty(below, ULS_IsoRimMapMeshFlagDefOf.ULS_LiftShaftFixtures, regenAdjacentCells: false,
                regenAdjacentSections: false);
        }
    }

    [ULS_ScratchBuffer]
    private static readonly List<IntVec3> columnScratch = new();

    private static List<IntVec3> Columns(Map map)
    {
        columnScratch.Clear();
        Func<Map, IntVec3, bool> isColumn = ULS_FloorCompatHooks.IsLiftColumn;
        if (isColumn == null || !Floors.On || !ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            return columnScratch;
        }

        foreach (Building_LiftController controller in groupComp.GetAllControllers())
        {
            if (Floors.FloorOfRow(controller.Position.z) <= 0)
            {
                continue;
            }

            IntVec3 below = Floors.Stacked(map, controller.Position, -1);
            if (below.IsValid && below.InBounds(map) && isColumn(map, below))
            {
                columnScratch.Add(below);
            }
        }

        return columnScratch;
    }

    internal static void DirtyFor(Building building, Map map)
    {
        Func<Map, IntVec3, bool, IntVec3> stacked = ULS_FloorCompatHooks.StackedCell;
        if (map == null || stacked == null || !Floors.On)
        {
            return;
        }

        IntVec3 below;
        if (building is Building_LiftController)
        {
            if (Floors.FloorOfRow(building.Position.z) <= 0)
            {
                return;
            }

            below = stacked(map, building.Position, false);
        }
        else if (building.def.IsEdifice() && HasControllerAbove(map, stacked, building.Position))
        {
            below = building.Position;
        }
        else
        {
            return;
        }

        if (!below.IsValid || !below.InBounds(map))
        {
            return;
        }

        SectionLayer_IsoRimWalls.Mark(map, below);
        map.mapDrawer.MapMeshDirty(below, MapMeshFlagDefOf.Things, regenAdjacentCells: false, regenAdjacentSections: false);
        map.mapDrawer.MapMeshDirty(below, ULS_IsoRimMapMeshFlagDefOf.ULS_LiftShaftFixtures, regenAdjacentCells: true,
            regenAdjacentSections: false);
    }

    internal static void DirtyLowered(Building_LiftController controller)
    {
        Map map = controller.Map;
        Func<Map, IntVec3, bool, IntVec3> stacked = ULS_FloorCompatHooks.StackedCell;
        if (map == null || stacked == null || !Floors.On || Floors.FloorOfRow(controller.Position.z) <= 0)
        {
            return;
        }

        IntVec3 below = stacked(map, controller.Position, false);
        if (below.IsValid && below.InBounds(map))
        {
            map.mapDrawer.MapMeshDirty(below, ULS_IsoRimMapMeshFlagDefOf.ULS_LiftShaftFixtures, regenAdjacentCells: false,
                regenAdjacentSections: false);
        }
    }

    private static bool HasControllerAbove(Map map, Func<Map, IntVec3, bool, IntVec3> stacked, IntVec3 cell)
    {
        IntVec3 above = stacked(map, cell, true);
        return above.IsValid && above.InBounds(map) && above.GetFirstThing<Building_LiftController>(map) != null;
    }
}
