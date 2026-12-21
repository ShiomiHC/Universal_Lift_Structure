using System;
using System.Collections.Generic;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimLoweredPrint
{
    private const float TopMargin = 0.01f;

    [ULS_ScratchBuffer]
    private static readonly List<(ULS_IsoRimLiftBake.Baked baked, Vector3 offset)> pieces = new();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_PlatformContentItem> contentScratch = new();

    [ULS_ScratchBuffer]
    private static readonly HashSet<IntVec3> trayCellScratch = new();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_IsoRimLiftBake.Placement> placementScratch = new();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_IsoRimLiftBake.StagedThing> stagedScratch = new();

    [ULS_ScratchBuffer]
    private static readonly HashSet<Thing> neighborScratch = new();

    internal static bool Shows(Building_LiftController upper)
    {
        return upper.RestPosition == ULS_RestPosition.Lowered &&
               (upper.AttachedLiftRun == null || !ULS_LiftPresentation.AnimationActive(upper.Map));
    }

    private static float PlatformBase(Map map, IntVec3 above, Building_LiftController upper, float storey)
    {
        return storey + ULS_IsoRimLiftPresenter.Instance.DeckLift(map, above) -
               ULS_IsoRimSinkDepth.RestPlatformDepth(upper);
    }

    private static float LiftOf(Map map, IntVec3 above, Thing thing)
    {
        float deck = ULS_IsoRimLiftPresenter.Instance.DeckLift(map, above);
        return Forms.For(thing.def).form switch
        {
            Form3D.Block => -deck,
            Form3D.Ground => 0f,
            _ => ULS_IsoRimPlateSurface.Thickness(covered: false)
        };
    }

    internal static int Collect(Map map, IntVec3 below, IntVec3 above, Building_LiftController upper, float storey)
    {
        if (!Shows(upper))
        {
            return 0;
        }

        Building edifice = upper.LoweredEdifice;
        if (edifice != null)
        {
            placementScratch.Add(new ULS_IsoRimLiftBake.Placement(edifice, upper.LoweredAnchor, upper.LoweredRotation));
        }

        ULS_PlatformContentDraw.CollectLoweredContent(upper, map, contentScratch);
        foreach (ULS_PlatformContentItem item in contentScratch)
        {
            placementScratch.Add(new ULS_IsoRimLiftBake.Placement(item.thing, item.rootCell, item.rot));
        }

        if (placementScratch.Count == 0 || !ULS_IsoRimLiftBake.CanStage())
        {
            contentScratch.Clear();
            placementScratch.Clear();
            return 0;
        }

        if (edifice != null)
        {
            AddGroupNeighbors(map, upper);
        }

        float platformBase = PlatformBase(map, above, upper, storey);
        Vector3 rowShift = new Vector3(0f, 0f, below.z - above.z);
        CollectTrayCells(map, upper);
        Section section = map.mapDrawer.SectionAt(above);
        int reach = 0;
        bool cutTags = CutTags.Enabled;
        CutTags.Enabled = false;
        try
        {
            ULS_IsoRimLiftBake.Stage(map, placementScratch, stagedScratch);
            placementScratch.Clear();
            foreach (ULS_IsoRimLiftBake.StagedThing staged in stagedScratch)
            {
                Thing thing = staged.thing;
                if (neighborScratch.Contains(thing))
                {
                    continue;
                }

                ULS_IsoRimLiftBake.Baked baked = ULS_IsoRimLiftBake.TryBake(null, thing, RecordOf(thing), cutTags: false,
                    trayCells: trayCellScratch);
                if (baked == null && thing.def.drawerType != DrawerType.RealtimeOnly)
                {
                    baked = ULS_IsoRimLiftBake.BakeParts(section,
                        host => ULS_PlatformContentDraw.PrintCaptured(host, thing, Vector3.zero));
                }

                if (baked == null)
                {
                    continue;
                }

                float bottom = platformBase + LiftOf(map, above, thing);
                if (bottom + TopOf(baked) * View3D.Squash > storey - TopMargin)
                {
                    baked.Dispose();
                    continue;
                }

                Vector3 offset = rowShift + new Vector3(0f, bottom / View3D.Squash, 0f);
                pieces.Add((baked, offset));

                CellRect footprint = thing.OccupiedRect();
                reach = Math.Max(reach, Math.Max(
                    Math.Max(thing.Position.x - footprint.minX, footprint.maxX - thing.Position.x),
                    Math.Max(thing.Position.z - footprint.minZ, footprint.maxZ - thing.Position.z)));
            }
        }
        finally
        {
            ULS_IsoRimLiftBake.Unstage(map, stagedScratch);
            contentScratch.Clear();
            neighborScratch.Clear();
            trayCellScratch.Clear();
            CutTags.Enabled = cutTags;
        }

        return reach;
    }

    private static void CollectTrayCells(Map map, Building_LiftController upper)
    {
        trayCellScratch.Clear();
        trayCellScratch.Add(upper.Position);
        int groupId = upper.ControllerGroupId;
        if (groupId < 1 || !ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _) ||
            !groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return;
        }

        foreach (IntVec3 cell in cells)
        {
            trayCellScratch.Add(cell);
        }
    }

    private static void AddGroupNeighbors(Map map, Building_LiftController upper)
    {
        int groupId = upper.ControllerGroupId;
        if (groupId < 1 || !ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _) ||
            !groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return;
        }

        foreach (IntVec3 cell in cells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController member) || member == upper ||
                !Shows(member) || member.LoweredEdifice is not { } neighbor || neighbor.Spawned)
            {
                continue;
            }

            placementScratch.Add(new ULS_IsoRimLiftBake.Placement(neighbor, member.LoweredAnchor, member.LoweredRotation));
            neighborScratch.Add(neighbor);
        }
    }

    private static float TopOf(ULS_IsoRimLiftBake.Baked baked)
    {
        float top = 0f;
        foreach (LayerSubMesh subMesh in baked.SubMeshes)
        {
            foreach (Vector3 vert in subMesh.verts)
            {
                top = Math.Max(top, vert.y);
            }
        }

        return top;
    }

    private static ULS_LoweredRecord RecordOf(Thing thing)
    {
        foreach (ULS_PlatformContentItem item in contentScratch)
        {
            if (item.thing == thing)
            {
                return item.record;
            }
        }

        return null;
    }

    internal static void Write(SectionLayer layer, Map map, IntVec3 below, IntVec3 above, Building_LiftController upper,
        ReadOnlySpan<ULS_ControllerFrame.EdgeKind> edges, int seamCorners, bool auto, float storey)
    {
        if (!Shows(upper))
        {
            return;
        }

        float trayRise = ULS_IsoRimSinkDepth.TrayRise(map, above, ULS_IsoRimSinkDepth.RestPlatformDepth(upper));
        ULS_IsoRimControllerModel.WriteCellParts(layer, upper, ULS_IsoRimControllerModel.Center(below), edges,
            seamCorners, covered: false, PlatformBase(map, above, upper, storey) + trayRise, auto);
        Vector3 shadeRise = new Vector3(0f, trayRise / View3D.Squash, 0f);

        foreach ((ULS_IsoRimLiftBake.Baked baked, Vector3 offset) in pieces)
        {
            foreach (LayerSubMesh source in baked.SubMeshes)
            {
                if (source.verts.Count > 0)
                {
                    ULS_IsoRimLiftBake.AppendTranslated(MeshWriter.Sub(layer, source.material), source,
                        source.material == R3DMaterials.GroundShadow ? offset + shadeRise : offset);
                }
            }
        }
    }

    internal static void Discard()
    {
        foreach ((ULS_IsoRimLiftBake.Baked baked, Vector3 _) in pieces)
        {
            baked.Dispose();
        }

        pieces.Clear();
    }
}
