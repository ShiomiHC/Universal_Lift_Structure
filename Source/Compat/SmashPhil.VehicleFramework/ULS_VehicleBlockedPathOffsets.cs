using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SmashTools.PathFinder;
using Unity.Mathematics;
using Universal_Lift_Structure;
using Vehicles;
using Verse;
using PathFinderRequest = SmashTools.PathFinder.PathRequest;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

internal static class ULS_VehicleBlockedPathOffsets
{
    private const short BreachBlockedCost = 9999;

    internal static readonly ULS_DigPricing BreachDig =
        new(TraverseMode.PassAllDestroyablePlayerOwnedThings, default(PathFinderCostTuning));

    private const int CacheCapacity = 32;

    private const int RetireDelayTicks = 2500;

    private static readonly ConditionalWeakTable<PathFinderManager, State> States = new();

    [ULS_ScratchBuffer]
    private static readonly List<int> CellBuffer = new();

    [ULS_ScratchBuffer]
    private static readonly HashSet<int> MaskBuffer = new();

    [ULS_ScratchBuffer]
    private static readonly List<int> StaleBuffer = new();

    [ThreadStatic]
    internal static bool SyncRequest;

    private sealed class BlockedMask : PathGridMask
    {
        internal BlockedMask(int2 mapSize, IPathGridSync sync) : base(mapSize, sync)
        {
        }
    }

    private sealed class BlockedGrid : PathBoolGrid
    {
        internal BlockedGrid(int2 mapSize, int[] cells) : base(mapSize)
        {
            foreach (int cell in cells)
            {
                this[cell] = true;
            }
        }
    }

    private sealed class ZeroOffsets : PathOffsetGrid
    {
        internal ZeroOffsets(int2 mapSize) : base(mapSize)
        {
        }
    }

    private readonly struct CellSet : IEquatable<CellSet>
    {
        internal readonly int[] cells;
        private readonly int hash;

        internal CellSet(int[] cells)
        {
            this.cells = cells;
            var hashCode = new HashCode();
            foreach (int cell in cells)
            {
                hashCode.Add(cell);
            }

            hash = hashCode.ToHashCode();
        }

        public bool Equals(CellSet other) => cells.AsSpan().SequenceEqual(other.cells);

        public override bool Equals(object obj) => obj is CellSet other && Equals(other);

        public override int GetHashCode() => hash;
    }

    private sealed class State
    {
        internal readonly int2 mapSize;
        internal readonly ZeroOffsets zero;
        internal readonly BlockedMask mask;
        internal readonly HashSet<int> masked = new();
        internal readonly Dictionary<CellSet, (BlockedGrid grid, int lastUsedTick)> grids = new();
        internal readonly List<(BlockedGrid grid, int retiredTick)> retired = new();

        internal readonly HashSet<int> taintedDefs = new();

        internal State(int2 mapSize, IPathGridSync sync)
        {
            this.mapSize = mapSize;
            zero = new ZeroOffsets(mapSize);
            mask = new BlockedMask(mapSize, sync);
        }

        internal BlockedMask MaskFor(int[] cells)
        {
            MaskBuffer.Clear();
            MaskBuffer.UnionWith(cells);
            StaleBuffer.Clear();
            foreach (int cell in masked)
            {
                if (!MaskBuffer.Contains(cell))
                {
                    StaleBuffer.Add(cell);
                }
            }

            foreach (int cell in StaleBuffer)
            {
                mask[cell] = 0;
                masked.Remove(cell);
            }

            foreach (int cell in cells)
            {
                if (masked.Add(cell))
                {
                    mask[cell] = SmashTools.PathFinder.PathFinder.ImpassableCost;
                }
            }

            return mask;
        }

        internal BlockedGrid GridFor(int[] cells, int tick)
        {
            var key = new CellSet(cells);
            if (grids.TryGetValue(key, out (BlockedGrid grid, int lastUsedTick) entry))
            {
                grids[key] = (entry.grid, tick);
                return entry.grid;
            }

            if (grids.Count >= CacheCapacity)
            {
                RetireLeastRecent(tick);
            }

            var created = new BlockedGrid(mapSize, cells);
            grids.Add(key, (created, tick));
            return created;
        }

        private void RetireLeastRecent(int tick)
        {
            CellSet oldest = default;
            int oldestTick = int.MaxValue;
            foreach (KeyValuePair<CellSet, (BlockedGrid grid, int lastUsedTick)> pair in grids)
            {
                if (pair.Value.lastUsedTick < oldestTick)
                {
                    oldest = pair.Key;
                    oldestTick = pair.Value.lastUsedTick;
                }
            }

            retired.Add((grids[oldest].grid, tick));
            grids.Remove(oldest);
        }

        internal void ReleaseExpired(int tick)
        {
            for (int i = retired.Count - 1; i >= 0; i--)
            {
                if (tick - retired[i].retiredTick >= RetireDelayTicks)
                {
                    retired[i].grid.Dispose();
                    retired.RemoveAt(i);
                }
            }
        }

        internal void DisposeAll()
        {
            foreach ((BlockedGrid grid, int _) in grids.Values)
            {
                grid.Dispose();
            }

            foreach ((BlockedGrid grid, int _) in retired)
            {
                grid.Dispose();
            }

            grids.Clear();
            retired.Clear();
            zero.Dispose();
            mask.Dispose();
        }
    }

    internal static void Append(PathFinderManager manager, in PathSettings settings, ref PathFinderRequest request)
    {
        VehiclePawn vehicle = settings.vehicle is { Spawned: true } spawned ? spawned : null;
        if (!States.TryGetValue(manager, out State state))
        {
            if (vehicle == null)
            {
                return;
            }

            state = new State(new int2(vehicle.Map.Size.x, vehicle.Map.Size.z), manager);
            States.Add(manager, state);
        }

        int tick = Find.TickManager.TicksGame;
        state.ReleaseExpired(tick);

        bool breach = (settings.search & PathSettings.GridSetting.BreachWalls) != 0;
        int[] blocked = vehicle == null ? Array.Empty<int>() : CollectBlocked(vehicle, breach);
        int defIndex = settings.vehicleDef.DefIndex;
        if (blocked.Length == 0 && !state.taintedDefs.Contains(defIndex))
        {
            return;
        }

        if (blocked.Length > 0)
        {
            if (request.mask == null)
            {
                request.mask = state.MaskFor(blocked);
            }
            else
            {
                (request.bitOffsets ??= new List<BitOffset>()).Add(new BitOffset
                {
                    boolGrid = state.GridFor(blocked, tick),
                    cost = new PathBoolGrid.Cost { set = BreachBlockedCost, unset = 0 },
                });
            }

            state.taintedDefs.Add(defIndex);
        }
        else
        {
            state.taintedDefs.Remove(defIndex);
        }

        if (SyncRequest)
        {
            (request.costOffsets ??= new List<PathOffsetGrid>()).Add(state.zero);
        }
    }

    internal static void Release(PathFinderManager manager)
    {
        if (States.TryGetValue(manager, out State state))
        {
            state.DisposeAll();
            States.Remove(manager);
        }
    }

    private static bool BlockedFor(VehiclePawn vehicle, IntVec3 cell, CellRect occupied, bool breach)
    {
        if (occupied.Contains(cell))
        {
            return false;
        }

        ULS_CellPassage passage = ULS_PassageRules.EvaluateFor(vehicle.Map, cell, vehicle);
        return passage.ForPawn(vehicle).kind == ULS_PawnPassageKind.Blocked &&
               !(breach && passage.StandingDiggable(vehicle.Map, cell, in BreachDig));
    }

    private static int[] CollectBlocked(VehiclePawn vehicle, bool breach)
    {
        Map map = vehicle.Map;
        if (!ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            return Array.Empty<int>();
        }

        CellBuffer.Clear();
        if (ULS_VehicleTwoPassPromise.Reentering)
        {
            CellBuffer.AddRange(ULS_VehicleTwoPassPromise.PassBlockedCells);
        }

        CellRect occupied = vehicle.OccupiedRect();
        foreach (Building_LiftController controller in groupComp.GetAllControllers())
        {
            foreach (IntVec3 cell in controller.OccupiedRect())
            {
                if (cell.InBounds(map) && BlockedFor(vehicle, cell, occupied, breach))
                {
                    CellBuffer.Add(map.cellIndices.CellToIndex(cell));
                }
            }
        }

        if (CellBuffer.Count == 0)
        {
            return Array.Empty<int>();
        }

        CellBuffer.Sort();
        int unique = 1;
        for (int i = 1; i < CellBuffer.Count; i++)
        {
            if (CellBuffer[i] != CellBuffer[unique - 1])
            {
                CellBuffer[unique++] = CellBuffer[i];
            }
        }

        return CellBuffer.GetRange(0, unique).ToArray();
    }
}

[HarmonyPatch(typeof(PathFinderManager), "MakeRequest")]
public static class Patch_PathFinderManager_MakeRequest
{
    public static void Postfix(PathFinderManager __instance, in PathSettings settings, ref PathFinderRequest __result)
    {
        ULS_VehicleBlockedPathOffsets.Append(__instance, in settings, ref __result);
    }
}

[HarmonyPatch(typeof(PathFinderManager), nameof(PathFinderManager.FindPath))]
public static class Patch_PathFinderManager_FindPath
{
    public static void Prefix(out bool __state)
    {
        __state = ULS_VehicleBlockedPathOffsets.SyncRequest;
        ULS_VehicleBlockedPathOffsets.SyncRequest = true;
    }

    public static void Finalizer(bool __state)
    {
        ULS_VehicleBlockedPathOffsets.SyncRequest = __state;
    }
}

[HarmonyPatch(typeof(PathFinderManager), nameof(PathFinderManager.Dispose))]
public static class Patch_PathFinderManager_Dispose
{
    public static void Postfix(PathFinderManager __instance)
    {
        ULS_VehicleBlockedPathOffsets.Release(__instance);
    }
}
