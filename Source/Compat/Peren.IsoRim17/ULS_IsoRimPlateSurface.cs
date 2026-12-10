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

internal sealed class ULS_IsoRimPlateSurface
{
    private sealed class MapSurface
    {
        internal Dictionary<int, float> lift = new();
        internal Dictionary<int, float> scratch = new();
        internal readonly Dictionary<int, float> published = new();
        internal readonly Dictionary<int, float> stationary = new();
        internal readonly List<Building_LiftController> moving = new();
        internal ULS_ControllerGroupMapComponent groups;
        internal int frame = -1;
        internal int tick = -1;
        internal bool active;
        internal bool inFlight;
        internal StaticInputs staticInputs;
        internal int version;
        internal int refreshedVersion;
    }

    private readonly record struct StaticInputs(int revision, float squash, bool texturedModels, bool hideLowered);

    private readonly ConditionalWeakTable<Map, MapSurface> surfaces = new();
    private readonly List<int> dirtyScratch = new();

    internal bool CachesEmpty => !surfaces.Any();

    internal void ClearCaches()
    {
        surfaces.Clear();
    }

    internal static float Thickness(bool covered)
    {
        return ULS_IsoRimControllerModel.Tops(covered).plate * View3D.Squash;
    }

    private static bool printingCapture;

    internal static bool printingGhost;

    internal float LiftOf(Thing t)
    {
        if (printingCapture || printingGhost || t is not { Spawned: true } || Excluded(t))
        {
            return 0f;
        }

        Thing subject = t is Mote { link1.Target.Thing: Pawn { Spawned: true } host } ? host : t;
        Map map = subject.Map;
        MapSurface state = surfaces.GetOrCreateValue(map);
        if (!UnityData.IsInMainThread)
        {
            return ReadPublished(map, subject.Position, state);
        }

        Dictionary<int, float> lift = Current(map, state);
        if (Carried(t))
        {
            return !state.active ? 0f : Thickness(covered: false);
        }

        return Lookup(map, subject.Position, lift);
    }

    internal static bool Excluded(Thing t)
    {
        return t is Building_LiftController ||
               Forms.For(t.def).form is Form3D.Block or Form3D.Ground ||
               t is Building_Door && ULS_IsoRimRuinPits.DoorShows3D(t.def);
    }

    private static bool Carried(Thing t)
    {
        return ULS_DrawSuppression.InFlight(t) || ULS_DrawSuppression.PlatformContentInFlight(t);
    }

    internal static void BeginCapturePrint(SectionLayer layer, out bool state)
    {
        state = layer is SectionLayer_ThingsGeneral things && ULS_PlatformContentDraw.IsCaptureLayer(things);
        if (state)
        {
            printingCapture = true;
        }
    }

    internal static void EndCapturePrint(bool state)
    {
        if (state)
        {
            printingCapture = false;
        }
    }

    private static float ReadPublished(Map map, IntVec3 cell, MapSurface state)
    {
        lock (state)
        {
            return Lookup(map, cell, state.lift);
        }
    }

    private static float Lookup(Map map, IntVec3 cell, Dictionary<int, float> lift)
    {
        return lift.Count > 0 && lift.TryGetValue(map.cellIndices.CellToIndex(cell), out float value) ? value : 0f;
    }

    private Dictionary<int, float> Current(Map map, MapSurface state)
    {
        bool active = Bridges.Active && ULS_IsoRimTakeover.Enabled;
        int frame = -1;
        int tick = -1;
        bool inFlight = false;
        StaticInputs inputs = default;
        if (active)
        {
            ULS_ControllerGroupMapComponent groups = state.groups ??= map.GetComponent<ULS_ControllerGroupMapComponent>();
            inFlight = groups?.LiftRuns.HasAnyLiftRun == true;
            inputs = new StaticInputs(groups?.ControllerSurfaceRevision ?? 0, View3D.Squash,
                IsoRimMod.Settings.texturedModels,
                UniversalLiftStructureMod.Settings is { hideControllerWhenLowered: true });
            if (inFlight)
            {
                frame = Time.frameCount;
                tick = Find.TickManager?.TicksGame ?? 0;
            }
        }

        bool rebuildStationary = state.active != active || state.inFlight != inFlight || state.staticInputs != inputs;
        if (!rebuildStationary && (!inFlight || state.frame == frame && state.tick == tick))
        {
            return state.lift;
        }

        if (rebuildStationary)
        {
            RebuildStationary(map, tick, state, active);
        }

        Dictionary<int, float> next = state.scratch;
        next.Clear();
        if (active)
        {
            Collect(map, tick, next);
        }

        state.active = active;
        state.inFlight = inFlight;
        state.frame = frame;
        state.tick = tick;
        state.staticInputs = inputs;
        lock (state)
        {
            state.scratch = state.lift;
            state.lift = next;
        }

        state.version = unchecked(state.version + 1);
        return next;
    }

    private static void RebuildStationary(Map map, int now, MapSurface state, bool active)
    {
        state.stationary.Clear();
        state.moving.Clear();
        if (!active || state.groups == null)
        {
            return;
        }

        foreach (Building_LiftController controller in state.groups.GetAllControllers())
        {
            if (controller.AttachedLiftRun != null)
            {
                state.moving.Add(controller);
            }
            else
            {
                AddCellLift(map, controller, now, state.stationary);
            }
        }
    }

    private void Collect(Map map, int now, Dictionary<int, float> into)
    {
        MapSurface state = surfaces.GetOrCreateValue(map);
        foreach (KeyValuePair<int, float> pair in state.stationary)
        {
            into.Add(pair.Key, pair.Value);
        }

        foreach (Building_LiftController controller in state.moving)
        {
            AddCellLift(map, controller, now, into);
        }
    }

    private static void AddCellLift(Map map, Building_LiftController controller, int now, Dictionary<int, float> into)
    {
        float lift = CellLift(map, controller, now);
        if (lift != 0f)
        {
            into[map.cellIndices.CellToIndex(controller.Position)] = lift;
        }
    }

    internal static bool PillarFollows(Map map, Building_LiftController controller, ULS_GroupLiftRun run, int now)
    {
        return run != null && run.pillarFraction01 > 0f && run.InPillarSegment(now) &&
               ULS_IsoRimLiftPresenter.Instance.Accepts(run) && ULS_IsoRimRaisedDeck.Raisable(map, controller.Position);
    }

    internal float TableLift(Map map, IntVec3 cell)
    {
        MapSurface state = surfaces.GetOrCreateValue(map);
        return UnityData.IsInMainThread ? Lookup(map, cell, Current(map, state)) : ReadPublished(map, cell, state);
    }

    private static float CellLift(Map map, Building_LiftController controller, int now)
    {
        if (!controller.Spawned ||
            !ULS_IsoRimLiftPresenter.Instance.TryGetControllerModelTops(controller, out ControllerModelTops tops))
        {
            return 0f;
        }

        float plate = tops.plate * View3D.Squash;
        ULS_ControllerPaint paint = ULS_ControllerPaint.Of(controller);
        if (!paint.InFlight)
        {
            return paint.StaticPrinted ? plate : 0f;
        }

        ULS_GroupLiftRun run = controller.AttachedLiftRun;
        if (PillarFollows(map, controller, run, now))
        {
            float travel = Bridges.Deck + ULS_IsoRimControllerModel.PartsTop;
            return MathF.Max(0f, Bridges.Deck + plate - travel * run.PillarSink01(now));
        }

        return plate;
    }

    internal void Refresh(Map map)
    {
        MapSurface state = surfaces.GetOrCreateValue(map);
        Dictionary<int, float> lift = Current(map, state);
        int version = state.version;
        if (version == state.refreshedVersion)
        {
            return;
        }

        Dictionary<int, float> published = state.published;
        dirtyScratch.Clear();
        foreach (KeyValuePair<int, float> pair in published)
        {
            if (!lift.TryGetValue(pair.Key, out float value) || value != pair.Value)
            {
                dirtyScratch.Add(pair.Key);
            }
        }

        foreach (KeyValuePair<int, float> pair in lift)
        {
            if (!published.ContainsKey(pair.Key))
            {
                dirtyScratch.Add(pair.Key);
            }
        }

        if (dirtyScratch.Count == 0)
        {
            state.refreshedVersion = version;
            return;
        }

        foreach (int index in dirtyScratch)
        {
            IntVec3 cell = map.cellIndices.IndexToCell(index);
            if (HasPrintedThing(map, cell))
            {
                map.mapDrawer.MapMeshDirty(cell, MapMeshFlagDefOf.Things);
            }
        }

        dirtyScratch.Clear();
        published.Clear();
        foreach (KeyValuePair<int, float> pair in lift)
        {
            published[pair.Key] = pair.Value;
        }

        state.refreshedVersion = version;
    }

    private static bool HasPrintedThing(Map map, IntVec3 cell)
    {
        List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
        for (int i = 0; i < things.Count; i++)
        {
            Thing t = things[i];
            if (t.Position != cell || t is Building_LiftController ||
                ULS_DrawSuppression.PillarRider(t))
            {
                continue;
            }

            if (t.def.drawerType != DrawerType.RealtimeOnly || t is Building)
            {
                return true;
            }
        }

        return false;
    }
}

[HarmonyPatch(typeof(Bridges), nameof(Bridges.BeginPrint))]
internal static class Patch_IsoRimPlateSurfaceCapturePrint
{
    private static void Prefix(SectionLayer layer, out bool __state)
    {
        ULS_IsoRimPlateSurface.BeginCapturePrint(layer, out __state);
    }

    private static void Finalizer(bool __state)
    {
        ULS_IsoRimPlateSurface.EndCapturePrint(__state);
    }
}
