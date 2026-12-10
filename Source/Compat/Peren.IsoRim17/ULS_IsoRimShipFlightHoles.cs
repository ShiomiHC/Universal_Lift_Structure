using System;
using System.Collections.Generic;
using HarmonyLib;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimShipFlightHoles
{
    private static bool membersMissing;

    private static readonly AccessTools.FieldRef<float> Height =
        ULS_VisualBinding.StaticFieldRef<float>(typeof(ShipFlight), "height", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<bool> Mode3D =
        ULS_VisualBinding.StaticFieldRef<bool>(typeof(ShipFlight), "mode3D", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<bool> Takeoff =
        ULS_VisualBinding.StaticFieldRef<bool>(typeof(ShipFlight), "takeoff", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<Dictionary<MapDrawLayer, List<LayerSubMesh>>> Frozen =
        ULS_VisualBinding.StaticFieldRef<Dictionary<MapDrawLayer, List<LayerSubMesh>>>(typeof(ShipFreeze), "frozen",
            () => membersMissing = true);

    private static readonly AccessTools.FieldRef<SectionLayer, Section> LayerSection =
        ULS_VisualBinding.FieldRef<SectionLayer, Section>("section", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<Vector3> Ground =
        ULS_VisualBinding.StaticFieldRef<Vector3>(typeof(ShipFlight), "ground", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<Quaternion> Turn =
        ULS_VisualBinding.StaticFieldRef<Quaternion>(typeof(ShipFlight), "turn", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<ShipSnapshot> Snap =
        ULS_VisualBinding.StaticFieldRef<ShipSnapshot>(typeof(ShipFlight), "snap", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<ShipSnapshot, Vector3> Pivot =
        ULS_VisualBinding.FieldRef<ShipSnapshot, Vector3>("pivot", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<ShipCells> Cells =
        ULS_VisualBinding.StaticFieldRef<ShipCells>(typeof(ShipFlight), "cells", () => membersMissing = true);

    private static readonly bool Bound = ReportMissing();

    private static bool ReportMissing()
    {
        if (membersMissing)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_ShipFlightHolesMissing",
                ULS_IsoRimLocate.Member("ShipFlight.height / mode3D / takeoff / ground / turn / snap / cells, ShipFreeze.frozen, ShipSnapshot.pivot, SectionLayer.section"));
        }

        return !membersMissing;
    }

    private static readonly Dictionary<IntVec3, float> takeoffHoles = new();

    private static readonly HashSet<IntVec3> takeoffCut = new();

    [ULS_ScratchBuffer]
    private static readonly HashSet<IntVec3> movedScratch = new();

    private static readonly HashSet<IntVec3> landingCut = new();

    private static readonly Dictionary<LayerSubMesh, FrozenCopy> landingBackup = new();

    [ULS_ScratchBuffer]
    private static readonly Dictionary<IntVec3, float> holeScratch = new();

    [ULS_ScratchBuffer]
    private static readonly List<IntVec3> scratch = new();

    private static readonly ULS_IsoRimLiftGround.CutRegion landingRegion = new();
    private static Map takeoffMap;

    internal static bool HasTakeoffHoles(Map map)
    {
        return takeoffMap == map && takeoffCut.Count > 0;
    }

    internal static void CollectTakeoffHoles(Map map, List<IntVec3> into)
    {
        if (takeoffMap == map)
        {
            into.AddRange(takeoffCut);
        }
    }

    internal static void RecordTakeoff(Building_GravEngine engine)
    {
        Release();
        if (!Bound || !Mode3D() || !Takeoff() || !WorldComponent_GravshipController.CutsceneInProgress || engine is not
            { Spawned: true } || !View3D.Active)
        {
            return;
        }

        Map map = engine.Map;
        CollectHoles(map, holeScratch);
        HashSet<IntVec3> ship = engine.ValidSubstructure;
        foreach (KeyValuePair<IntVec3, float> hole in holeScratch)
        {
            if (ship.Contains(hole.Key))
            {
                takeoffHoles[hole.Key] = hole.Value;
                takeoffCut.Add(hole.Key);
            }
        }

        holeScratch.Clear();
        if (takeoffHoles.Count > 0)
        {
            takeoffMap = map;
        }
    }

    internal static void TakeoffFrame()
    {
        if (takeoffMap == null)
        {
            return;
        }

        float height = Height();
        scratch.Clear();
        foreach (KeyValuePair<IntVec3, float> hole in takeoffHoles)
        {
            if (height >= hole.Value)
            {
                scratch.Add(hole.Key);
            }
        }

        foreach (IntVec3 cell in scratch)
        {
            takeoffHoles.Remove(cell);
        }

        scratch.Clear();
        movedScratch.Clear();
        ShipSnapshot snap = Snap();
        if (snap == null)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_IsoRim_TakeoffSnapMissing"));
        }

        foreach (IntVec3 hole in takeoffHoles.Keys)
        {
            AddPlacedCells(hole, snap, movedScratch);
        }

        if (!movedScratch.SetEquals(takeoffCut))
        {
            foreach (IntVec3 cell in takeoffCut)
            {
                if (!movedScratch.Contains(cell))
                {
                    scratch.Add(cell);
                }
            }

            foreach (IntVec3 cell in movedScratch)
            {
                if (!takeoffCut.Contains(cell))
                {
                    scratch.Add(cell);
                }
            }

            takeoffCut.Clear();
            takeoffCut.UnionWith(movedScratch);
            DirtyGround(takeoffMap, scratch);
            scratch.Clear();
        }

        movedScratch.Clear();
        if (takeoffHoles.Count == 0)
        {
            takeoffMap = null;
        }
    }

    internal static void Release()
    {
        Map map = takeoffMap;
        takeoffMap = null;
        scratch.Clear();
        scratch.AddRange(takeoffCut);
        takeoffHoles.Clear();
        takeoffCut.Clear();
        DirtyGround(map, scratch);
        scratch.Clear();
    }

    internal static void ForgetMap(Map map)
    {
        if (!ReferenceEquals(takeoffMap, map))
        {
            return;
        }

        takeoffMap = null;
        takeoffHoles.Clear();
        takeoffCut.Clear();
    }

    internal static void LandingFrame()
    {
        if (!Bound || !ShipFreeze.Active)
        {
            return;
        }

        Map map = null;
        foreach (MapDrawLayer key in Frozen().Keys)
        {
            if (key is not SectionLayer layer || !ULS_IsoRimLiftGround.TryGetGroundCut(layer, out _))
            {
                continue;
            }

            Map layerMap = LayerSection(layer)?.map;
            if (layerMap == null)
            {
                continue;
            }

            if (map != null && layerMap != map)
            {
                throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_IsoRim_LandingFrozenMultiMap", map,
                    layerMap));
            }

            map = layerMap;
        }

        if (map == null)
        {
            return;
        }

        ShipSnapshot snap = Snap();
        if (snap == null)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_IsoRim_LandingSnapMissing"));
        }

        float height = Height();
        CollectHoles(map, holeScratch);
        movedScratch.Clear();
        foreach (KeyValuePair<IntVec3, float> hole in holeScratch)
        {
            if (height < hole.Value)
            {
                AddPlacedCells(hole.Key, snap, movedScratch);
            }
        }

        holeScratch.Clear();
        if (movedScratch.SetEquals(landingCut))
        {
            movedScratch.Clear();
            return;
        }

        if (landingBackup.Count == 0)
        {
            BackupFrozenGround();
        }
        else
        {
            RestoreFrozenGround();
        }

        landingCut.Clear();
        landingCut.UnionWith(movedScratch);
        movedScratch.Clear();
        if (landingCut.Count == 0)
        {
            return;
        }

        scratch.Clear();
        scratch.AddRange(landingCut);
        landingRegion.BuildCells(scratch);
        scratch.Clear();
        foreach (KeyValuePair<MapDrawLayer, List<LayerSubMesh>> pair in Frozen())
        {
            if (pair.Key is not SectionLayer layer || !ULS_IsoRimLiftGround.TryGetGroundCut(layer, out ULS_IsoRimLiftGround.GroundCut cut))
            {
                continue;
            }

            if (cut == ULS_IsoRimLiftGround.GroundCut.CellColours)
            {
                ULS_IsoRimLiftGround.ClearCellColours(pair.Value, landingRegion);
            }
            else
            {
                ULS_IsoRimLiftGround.CutSubMeshes(pair.Value, landingRegion);
            }
        }
    }

    private static void BackupFrozenGround()
    {
        foreach (KeyValuePair<MapDrawLayer, List<LayerSubMesh>> pair in Frozen())
        {
            if (pair.Key is not SectionLayer layer || !ULS_IsoRimLiftGround.TryGetGroundCut(layer, out _))
            {
                continue;
            }

            foreach (LayerSubMesh subMesh in pair.Value)
            {
                if (subMesh is { finalized: true })
                {
                    landingBackup[subMesh] = new FrozenCopy(subMesh);
                }
            }
        }
    }

    private static void RestoreFrozenGround()
    {
        foreach (KeyValuePair<LayerSubMesh, FrozenCopy> pair in landingBackup)
        {
            pair.Value.WriteTo(pair.Key);
            pair.Key.finalized = false;
            if (pair.Key.tris.Count > 0)
            {
                pair.Key.FinalizeMesh(MeshParts.All);
            }
        }
    }

    private sealed class FrozenCopy
    {
        private readonly List<Vector3> verts;
        private readonly List<int> tris;
        private readonly List<Color32> colors;
        private readonly List<Vector3> pollution;
        private readonly List<Vector3> uvs;
        private readonly List<Vector3> uvsChannelTwo;
        private readonly List<Vector3> normals;

        internal FrozenCopy(LayerSubMesh subMesh)
        {
            verts = new List<Vector3>(subMesh.verts);
            tris = new List<int>(subMesh.tris);
            colors = new List<Color32>(subMesh.colors);
            pollution = new List<Vector3>(subMesh.pollution);
            uvs = new List<Vector3>(subMesh.uvs);
            uvsChannelTwo = new List<Vector3>(subMesh.uvsChannelTwo);
            normals = new List<Vector3>(subMesh.normals);
        }

        internal void WriteTo(LayerSubMesh subMesh)
        {
            Copy(verts, subMesh.verts);
            Copy(tris, subMesh.tris);
            Copy(colors, subMesh.colors);
            Copy(pollution, subMesh.pollution);
            Copy(uvs, subMesh.uvs);
            Copy(uvsChannelTwo, subMesh.uvsChannelTwo);
            Copy(normals, subMesh.normals);
        }

        private static void Copy<T>(List<T> from, List<T> to)
        {
            to.Clear();
            to.AddRange(from);
        }
    }

    internal static void End()
    {
        Release();
        landingCut.Clear();
        landingBackup.Clear();
    }

    private static void CollectHoles(Map map, Dictionary<IntVec3, float> into)
    {
        into.Clear();
        scratch.Clear();
        ULS_IsoRimLiftPresenter.Instance.RuinPits.CollectPits(map, scratch);
        foreach (IntVec3 pit in scratch)
        {
            into[pit] = ULS_IsoRimRuinPits.Depth;
        }

        scratch.Clear();
        foreach (KeyValuePair<IntVec3, float> hole in ULS_IsoRimLiftPresenter.Instance.Index.HoleDepthsOf(map))
        {
            if (!into.TryGetValue(hole.Key, out float depth) || hole.Value > depth)
            {
                into[hole.Key] = hole.Value;
            }
        }
    }

    private const float DeckCornerInset = 0.01f;

    private static void AddPlacedCells(IntVec3 hole, ShipSnapshot snap, HashSet<IntVec3> into)
    {
        Vector3 ground = Ground();
        Quaternion turn = Turn();
        Quaternion back = Quaternion.Inverse(turn);
        Vector3 pivot = Pivot(snap);
        ShipCells cells = Cells();
        if (cells == null)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_IsoRim_ShipCellsMissing"));
        }

        float minX = float.PositiveInfinity, minZ = float.PositiveInfinity;
        float maxX = float.NegativeInfinity, maxZ = float.NegativeInfinity;
        for (int corner = 0; corner < 4; corner++)
        {
            Vector3 local = new Vector3(hole.x + (corner & 1) - pivot.x, 0f, hole.z + (corner >> 1) - pivot.z);
            Vector3 placed = ground + turn * local;
            minX = Math.Min(minX, placed.x);
            minZ = Math.Min(minZ, placed.z);
            maxX = Math.Max(maxX, placed.x);
            maxZ = Math.Max(maxZ, placed.z);
        }

        const float Edge = 0.001f;
        for (int x = (int)MathF.Floor(minX + Edge); x <= (int)MathF.Floor(maxX - Edge); x++)
        {
            for (int z = (int)MathF.Floor(minZ + Edge); z <= (int)MathF.Floor(maxZ - Edge); z++)
            {
                if (UnderDeck(x, z, ground, back, pivot, cells))
                {
                    into.Add(new IntVec3(x, 0, z));
                }
            }
        }
    }

    private static bool UnderDeck(int x, int z, Vector3 ground, Quaternion back, Vector3 pivot, ShipCells cells)
    {
        for (int corner = 0; corner < 4; corner++)
        {
            float cx = (corner & 1) == 0 ? x + DeckCornerInset : x + 1 - DeckCornerInset;
            float cz = (corner >> 1) == 0 ? z + DeckCornerInset : z + 1 - DeckCornerInset;
            Vector3 local = back * new Vector3(cx - ground.x, 0f, cz - ground.z) + pivot;
            if (cells.At(0, local.x, local.z) != ShipCells.Deck)
            {
                return false;
            }
        }

        return true;
    }

    private static void DirtyGround(Map map, List<IntVec3> cells)
    {
        if (map == null || !Find.Maps.Contains(map))
        {
            return;
        }

        foreach (IntVec3 cell in cells)
        {
            if (!cell.InBounds(map))
            {
                continue;
            }

            map.mapDrawer.MapMeshDirty(cell, ULS_LiftRenderView.GroundFlags,
                regenAdjacentCells: false, regenAdjacentSections: false);
        }
    }
}

[HarmonyPatch(typeof(GravshipUtility), nameof(GravshipUtility.GenerateGravship))]
internal static class Patch_IsoRimShipFlightHoles_Record
{
    private static void Prefix(Building_GravEngine engine)
    {
        ULS_IsoRimShipFlightHoles.RecordTakeoff(engine);
    }
}

[HarmonyPatch(typeof(ShipFlight), "Takeoff")]
internal static class Patch_IsoRimShipFlightHoles_Takeoff
{
    private static void Postfix()
    {
        ULS_IsoRimShipFlightHoles.TakeoffFrame();
    }
}

[HarmonyPatch(typeof(ShipFlight), "Landing")]
internal static class Patch_IsoRimShipFlightHoles_Landing
{
    private static void Postfix()
    {
        ULS_IsoRimShipFlightHoles.LandingFrame();
    }
}

[HarmonyPatch(typeof(ShipFlight), nameof(ShipFlight.End))]
internal static class Patch_IsoRimShipFlightHoles_End
{
    private static void Postfix()
    {
        ULS_IsoRimShipFlightHoles.End();
        ULS_IsoRimShipFlightCapture.Release();
    }
}
