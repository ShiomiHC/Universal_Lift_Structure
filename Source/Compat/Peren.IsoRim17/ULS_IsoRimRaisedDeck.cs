using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimRaisedDeck
{
    private static ulong LiftReaderFlags => (ulong)MapMeshFlagDefOf.Terrain | (ulong)MapMeshFlagDefOf.Things |
                                            (ulong)MapMeshFlagDefOf.Buildings | (ulong)MapMeshFlagDefOf.Snow |
                                            (ulong)MapMeshFlagDefOf.Sand | (ulong)MapMeshFlagDefOf.Zone |
                                            (ulong)MapMeshFlagDefOf.Plan | (ulong)MapMeshFlagDefOf.PowerGrid |
                                            (ulong)MapMeshFlagDefOf.Gas |
                                            (ulong)ULS_MapMeshFlagDefOf.ULS_ControllerLook;

    private static readonly Action RedirtyOverlays = ResolveRedirtyOverlays();

    private static Action ResolveRedirtyOverlays()
    {
        if (AccessTools.Method(typeof(Floors), "RedirtyOverlays", Type.EmptyTypes) is not { } method)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_RedirtyOverlaysMissing",
                ULS_IsoRimLocate.Member("Floors.RedirtyOverlays"));
            return null;
        }

        return AccessTools.MethodDelegate<Action>(method);
    }

    private sealed class MapDecks
    {
        internal HashSet<int> raised = new();
        internal HashSet<int> scratch = new();
        internal readonly HashSet<int> published = new();
        internal readonly List<int> waterGroupIds = new();
        internal ULS_ControllerGroupMapComponent groups;
        internal int? waterGroupRevision;
        internal int frame = -1;
        internal int tick = -1;
        internal bool active;
    }

    private readonly ConditionalWeakTable<Map, MapDecks> decks = new();
    private readonly List<int> groupIds = new();
    private readonly List<IntVec3> groupCells = new();

    internal bool CachesEmpty => !decks.Any();

    internal void ClearCaches()
    {
        decks.Clear();
    }

    internal bool IsRaised(Map map, IntVec3 cell)
    {
        if (!cell.InBounds(map))
        {
            return false;
        }

        HashSet<int> raised = Current(map);
        return raised.Count > 0 && raised.Contains(map.cellIndices.CellToIndex(cell));
    }

    internal bool AnyRaised(Map map)
    {
        return Current(map).Count > 0;
    }

    private HashSet<int> Current(Map map)
    {
        MapDecks state = decks.GetOrCreateValue(map);
        if (!UnityData.IsInMainThread)
        {
            return state.raised;
        }

        int frame = Time.frameCount;
        int tick = Find.TickManager?.TicksGame ?? 0;
        bool active = Bridges.Active && ULS_IsoRimTakeover.Enabled;
        if (state.frame != frame || state.tick != tick || state.active != active)
        {
            state.frame = frame;
            state.tick = tick;
            state.active = active;
            HashSet<int> next = state.scratch;
            next.Clear();
            if (active)
            {
                Collect(map, next);
            }

            state.scratch = state.raised;
            state.raised = next;
        }

        return state.raised;
    }

    internal void Refresh(Map map)
    {
        HashSet<int> raised = Current(map);
        HashSet<int> published = decks.GetOrCreateValue(map).published;
        if (raised.SetEquals(published))
        {
            return;
        }

        foreach (int index in published)
        {
            if (!raised.Contains(index))
            {
                DirtyLiftReaders(map, map.cellIndices.IndexToCell(index));
            }
        }

        foreach (int index in raised)
        {
            if (!published.Contains(index))
            {
                DirtyLiftReaders(map, map.cellIndices.IndexToCell(index));
            }
        }

        RedirtyOverlays?.Invoke();
        published.Clear();
        published.UnionWith(raised);
    }

    private static bool RaisedWaterGroup(Map map, List<IntVec3> cells)
    {
        bool anyWater = false;
        foreach (IntVec3 cell in cells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
            {
                continue;
            }

            ULS_GroupLiftRun run = controller.AttachedLiftRun;
            if (run != null
                    ? !ULS_IsoRimLiftPresenter.Instance.Accepts(run) || !run.TryGetStructureVisible01(out _)
                    : controller.RestPosition != ULS_RestPosition.Raised)
            {
                return false;
            }

            anyWater |= Comp_ULS_ControllerDeck.IsWaterVariant(controller);
        }

        return anyWater;
    }

    internal static bool WaterRun(List<Building_LiftController> members)
    {
        foreach (Building_LiftController member in members)
        {
            if (Comp_ULS_ControllerDeck.IsWaterVariant(member))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool Raisable(Map map, IntVec3 cell)
    {
        return map.terrainGrid.FoundationAt(cell) == ULS_TerrainDefOf.ULS_LiftBase && Bridges.CanDeck(map, cell);
    }

    private List<int> WaterGroups(Map map)
    {
        MapDecks state = decks.GetOrCreateValue(map);
        List<int> candidates = state.waterGroupIds;
        ULS_ControllerGroupMapComponent groups = state.groups ??= map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groups == null)
        {
            return candidates;
        }

        int revision = groups.GroupMembershipRevision;
        if (state.waterGroupRevision == revision)
        {
            return candidates;
        }

        candidates.Clear();
        groups.GetAllGroupIds(groupIds);
        foreach (int groupId in groupIds)
        {
            if (!groups.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
            {
                continue;
            }

            foreach (IntVec3 cell in cells)
            {
                if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) &&
                    Comp_ULS_ControllerDeck.IsWaterVariant(controller))
                {
                    candidates.Add(groupId);
                    break;
                }
            }
        }

        state.waterGroupRevision = revision;
        return candidates;
    }

    private void Collect(Map map, HashSet<int> into)
    {
        List<int> candidates = WaterGroups(map);
        if (candidates.Count == 0)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groups = decks.GetOrCreateValue(map).groups;
        foreach (int groupId in candidates)
        {
            groups.CopyGroupControllerCells(groupId, groupCells);
            if (!RaisedWaterGroup(map, groupCells))
            {
                continue;
            }

            foreach (IntVec3 cell in groupCells)
            {
                if (Raisable(map, cell))
                {
                    into.Add(map.cellIndices.CellToIndex(cell));
                }
            }
        }
    }

    private static void DirtyLiftReaders(Map map, IntVec3 cell)
    {
        map.mapDrawer.MapMeshDirty(cell, LiftReaderFlags);
        IsoCellMap.Dirty(map, CellRect.CenteredOn(cell, 1).ClipInsideMap(map));
    }
}

[HarmonyPatch(typeof(MapDrawer), nameof(MapDrawer.MapMeshDrawerUpdate_First))]
internal static class Patch_IsoRimRaisedDeckRefresh
{
    private static readonly AccessTools.FieldRef<MapDrawer, Map> DrawerMap =
        ULS_VisualBinding.FieldRef<MapDrawer, Map>("map",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_RaisedDeckDrawerMapMissing",
                ULS_IsoRimLocate.Member("MapDrawer.map")));

    private static void Prefix(MapDrawer __instance)
    {
        if (DrawerMap == null)
        {
            return;
        }

        Map map = DrawerMap(__instance);
        ULS_IsoRimLiftPresenter.Instance.RaisedDeck.Refresh(map);
        ULS_IsoRimLiftPresenter.Instance.PlateSurface.Refresh(map);
        ULS_IsoRimLiftPresenter.Instance.HoleDiff.Refresh(map, ULS_IsoRimLiftPresenter.Instance.Index);
    }
}

[HarmonyPatch(typeof(Bridges), nameof(Bridges.DeckAt))]
internal static class Patch_IsoRimDeckAtRaisedDeck
{
    private static void Postfix(Map map, IntVec3 c, ref TerrainDef __result)
    {
        if (__result == null && map != null && ULS_IsoRimLiftPresenter.Instance.RaisedDeck.IsRaised(map, c))
        {
            __result = ULS_TerrainDefOf.ULS_LiftBase;
        }
    }
}

[HarmonyPatch(typeof(Bridges), "PrintDeckCell")]
internal static class Patch_IsoRimPrintDeckCellSkipControllerDeck
{
    private static bool Prefix(TerrainDef bridge)
    {
        return bridge != ULS_TerrainDefOf.ULS_LiftBase;
    }
}

[HarmonyPatch(typeof(Bridges), "PostAt")]
internal static class Patch_IsoRimPostAtSkipControllerDeck
{
    private static bool Prefix(Map map, int x, int z)
    {
        return !ULS_IsoRimLiftPresenter.Instance.RaisedDeck.AnyRaised(map) ||
               !(ULS_IsoRimLiftPresenter.Instance.RaisedDeck.IsRaised(map, new IntVec3(x - 1, 0, z - 1)) ||
                 ULS_IsoRimLiftPresenter.Instance.RaisedDeck.IsRaised(map, new IntVec3(x, 0, z - 1)) ||
                 ULS_IsoRimLiftPresenter.Instance.RaisedDeck.IsRaised(map, new IntVec3(x, 0, z)) ||
                 ULS_IsoRimLiftPresenter.Instance.RaisedDeck.IsRaised(map, new IntVec3(x - 1, 0, z)));
    }
}

[HarmonyPatch(typeof(SectionLayer_IsoRimWater), "WaterAt")]
internal static class Patch_IsoRimWaterAtControllerDeck
{
    private static void Postfix(Map map, IntVec3 c, ref TerrainDef __result)
    {
        if (__result != null || !c.InBounds(map) ||
            map.terrainGrid.FoundationAt(c) != ULS_TerrainDefOf.ULS_LiftBase)
        {
            return;
        }

        TerrainDef original = map.terrainGrid.TopTerrainAt(c);
        if (Ground.IsWater(original))
        {
            __result = original;
        }
    }
}

[HarmonyPatch(typeof(SectionLayer_IsoRimWater), nameof(SectionLayer_IsoRimWater.Regenerate))]
internal static class Patch_IsoRimWaterCutShaftHole
{
    private static bool membersMissing;

    private static readonly AccessTools.FieldRef<SectionLayer_IsoRimWater, List<Vector3>> WaveVerts =
        ULS_VisualBinding.FieldRef<SectionLayer_IsoRimWater, List<Vector3>>("waveVerts", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<SectionLayer_IsoRimWater, List<Vector2>> WaveBase =
        ULS_VisualBinding.FieldRef<SectionLayer_IsoRimWater, List<Vector2>>("waveBase", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<SectionLayer_IsoRimWater, List<int>> WaveTris =
        ULS_VisualBinding.FieldRef<SectionLayer_IsoRimWater, List<int>>("waveTris", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<SectionLayer_IsoRimWater, Mesh> WaveMesh =
        ULS_VisualBinding.FieldRef<SectionLayer_IsoRimWater, Mesh>("waveMesh", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<SectionLayer_IsoRimWater, List<Vector3>> FlowVerts =
        ULS_VisualBinding.FieldRef<SectionLayer_IsoRimWater, List<Vector3>>("flowVerts", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<SectionLayer_IsoRimWater, List<Vector2>> FlowBase =
        ULS_VisualBinding.FieldRef<SectionLayer_IsoRimWater, List<Vector2>>("flowBase", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<SectionLayer_IsoRimWater, List<int>> FlowTris =
        ULS_VisualBinding.FieldRef<SectionLayer_IsoRimWater, List<int>>("flowTris", () => membersMissing = true);

    private static readonly AccessTools.FieldRef<SectionLayer_IsoRimWater, Mesh> FlowMesh =
        ULS_VisualBinding.FieldRef<SectionLayer_IsoRimWater, Mesh>("flowMesh", () => membersMissing = true);

    private static readonly Func<Mesh, List<Vector3>, List<Vector2>, List<int>, string, Mesh> Fill =
        ULS_VisualBinding.Delegate<Func<Mesh, List<Vector3>, List<Vector2>, List<int>, string, Mesh>>(
            AccessTools.Method(typeof(SectionLayer_IsoRimWater), "Fill"), () => membersMissing = true);

    private static readonly bool Bound = ReportMissing();

    private static bool ReportMissing()
    {
        if (membersMissing)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_WaterCutMissing",
                ULS_IsoRimLocate.Member("SectionLayer_IsoRimWater.waveVerts / waveBase / waveTris / waveMesh / flowVerts / flowBase / flowTris / flowMesh / Fill"));
        }

        return !membersMissing;
    }

    private static void Postfix(SectionLayer_IsoRimWater __instance)
    {
        if (!Bound)
        {
            return;
        }

        ULS_IsoRimLiftGround.CutRegion region = ULS_IsoRimLiftGround.CutLayer(__instance);
        if (region == null)
        {
            return;
        }

        if (region.Cut(WaveVerts(__instance), WaveBase(__instance), WaveTris(__instance)))
        {
            WaveMesh(__instance) = Fill(WaveMesh(__instance), WaveVerts(__instance), WaveBase(__instance),
                WaveTris(__instance), "IsoRim_Ripples");
        }

        if (region.Cut(FlowVerts(__instance), FlowBase(__instance), FlowTris(__instance)))
        {
            FlowMesh(__instance) = Fill(FlowMesh(__instance), FlowVerts(__instance), FlowBase(__instance),
                FlowTris(__instance), "IsoRim_Flow");
        }
    }
}
