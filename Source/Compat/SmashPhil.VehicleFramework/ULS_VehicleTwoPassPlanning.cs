using System.Collections.Generic;
using CoreLib;
using CoreLib.Collections;
using CoreLib.PathFinding;
using HarmonyLib;
using SmashTools;
using Unity.Mathematics;
using Universal_Lift_Structure;
using Vehicles;
using Verse;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

internal sealed class ULS_VehicleTwoPassPromise : IPathPromise
{
    internal const int MaxPasses = 3;

    internal static bool Reentering;

    [ULS_ScratchBuffer]
    internal static readonly List<int> PassBlockedCells = new();

    [ULS_ScratchBuffer]
    private static readonly HashSet<int> SeenGroups = new();

    [ULS_ScratchBuffer]
    private static readonly Dictionary<int, int> StepGroups = new();

    [ULS_ScratchBuffer]
    private static readonly List<int> NewGroups = new();

    private readonly PathFinderManager manager;
    private readonly Path.Node start;
    private readonly Path.Node end;
    private readonly PathSettings settings;
    private readonly List<IPathPromise> passes = new();
    private readonly List<float> totals = new();
    private readonly HashSet<int> blockedGroups = new();

    private readonly HashSet<int> pinnedGroups = new();

    private IPathPromise winner;
    private bool disposed;

    internal ULS_VehicleTwoPassPromise(PathFinderManager manager, Path.Node start, Path.Node end,
        in PathSettings settings, IPathPromise first, VehiclePawn vehicle)
    {
        this.manager = manager;
        this.start = start;
        this.end = end;
        this.settings = settings;
        passes.Add(first);
        Map map = vehicle.Map;
        IntVec2 size = vehicle.VehicleDef.Size;
        IntVec3 position = vehicle.Position;

        foreach (int2 c in new EntityRect(position.x, position.z, size.x, size.z,
                     new Orientation(vehicle.FullRotation.AsInt)))
        {
            PinGroupAt(map, new IntVec3(c.x, 0, c.y));
        }

        PinGroupAt(map, new IntVec3(end.x, 0, end.y));
    }

    internal int PassCount => passes.Count;

    public bool IsCompleted
    {
        get
        {
            while (winner == null && !disposed && passes[^1].IsCompleted)
            {
                Advance();
            }

            return winner != null || disposed;
        }
    }

    public Path GetPath()
    {
        while (winner == null && !disposed)
        {
            Advance();
        }

        return (winner ?? passes[0]).GetPath();
    }

    public void Cancel() => Dispose();

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        foreach (IPathPromise pass in passes)
        {
            pass.Dispose();
        }
    }

    private void PinGroupAt(Map map, IntVec3 cell)
    {
        if (cell.InBounds(map) && ULS_PassageRules.EvaluateAsWall(map, cell).controller is { } controller)
        {
            pinnedGroups.Add(controller.ControllerGroupId);
        }
    }

    private void Advance()
    {
        Path path = passes[^1].GetPath();
        VehiclePawn vehicle = settings.vehicle;
        if (!path.IsValid || vehicle is not { Spawned: true })
        {
            totals.Add(float.PositiveInfinity);
            Decide();
            return;
        }

        totals.Add(Price(vehicle, path));
        if (NewGroups.Count == 0 || passes.Count >= MaxPasses ||
            !ULS_MapComps.TryGet(vehicle.Map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            Decide();
            return;
        }

        blockedGroups.UnionWith(NewGroups);
        Map map = vehicle.Map;
        PassBlockedCells.Clear();
        foreach (Building_LiftController controller in groupComp.GetAllControllers())
        {
            if (!blockedGroups.Contains(controller.ControllerGroupId))
            {
                continue;
            }

            foreach (IntVec3 cell in controller.OccupiedRect())
            {
                if (cell.InBounds(map))
                {
                    PassBlockedCells.Add(map.cellIndices.CellToIndex(cell));
                }
            }
        }

        Reentering = true;
        try
        {
            passes.Add(manager.RequestPath(start, end, settings));
        }
        finally
        {
            Reentering = false;
            PassBlockedCells.Clear();
        }
    }

    private float Price(VehiclePawn vehicle, Path path)
    {
        NewGroups.Clear();
        SeenGroups.Clear();
        Map map = vehicle.Map;
        IntVec2 size = vehicle.VehicleDef.Size;
        ReadOnlyList<Path.Node> nodes = path.Nodes;

        IntVec3 previous = new IntVec3(nodes[nodes.Count - 1].x, 0, nodes[nodes.Count - 1].y);
        float driven = 0f;
        float waited = 0f;
        for (int i = nodes.Count - 2; i >= 0; i--)
        {
            IntVec3 cell = new IntVec3(nodes[i].x, 0, nodes[i].y);
            StepGroups.Clear();
            Rot8 rotation = Rot8.DirectionFromCells(previous, cell);
            foreach (int2 c in new EntityRect(cell.x, cell.z, size.x, size.z, new Orientation(rotation.AsInt)))
            {
                IntVec3 bodyCell = new IntVec3(c.x, 0, c.y);
                if (!bodyCell.InBounds(map))
                {
                    continue;
                }

                ULS_CellPassage passage = ULS_PassageRules.EvaluateFor(map, bodyCell, vehicle);
                if (passage.controller == null)
                {
                    continue;
                }

                int group = passage.controller.ControllerGroupId;
                if (SeenGroups.Contains(group))
                {
                    continue;
                }

                int ticks = passage.VehiclePlanTicks(vehicle);
                if (ticks == 0)
                {
                    continue;
                }

                StepGroups[group] = StepGroups.TryGetValue(group, out int known) && known > ticks ? known : ticks;
            }

            float arrival = driven + waited;
            foreach (KeyValuePair<int, int> pair in StepGroups)
            {
                SeenGroups.Add(pair.Key);
                float delay = pair.Value - arrival;
                if (delay <= 0f)
                {
                    continue;
                }

                waited += delay;
                if (!blockedGroups.Contains(pair.Key) && !pinnedGroups.Contains(pair.Key))
                {
                    NewGroups.Add(pair.Key);
                }
            }

            driven += VehiclePathFollower.CostToMoveIntoCell(vehicle, previous, cell);
            previous = cell;
        }

        return driven + waited;
    }

    private void Decide()
    {
        int best = 0;
        for (int i = 1; i < totals.Count; i++)
        {
            if (totals[i] < totals[best])
            {
                best = i;
            }
        }

        winner = passes[best];
        for (int i = 0; i < passes.Count; i++)
        {
            if (i != best)
            {
                passes[i].Dispose();
            }
        }
    }
}

[HarmonyPatch(typeof(PathFinderManager), nameof(PathFinderManager.RequestPath))]
public static class Patch_PathFinderManager_RequestPath
{
    public static void Postfix(PathFinderManager __instance, Path.Node start, Path.Node end, PathSettings settings,
        ref IPathPromise __result)
    {
        if (ULS_VehicleTwoPassPromise.Reentering || __result == null ||
            settings.vehicle is not { Spawned: true } vehicle ||
            start.x != vehicle.Position.x || start.y != vehicle.Position.z ||
            !ULS_MapComps.TryGet(vehicle.Map, out ULS_ControllerGroupMapComponent groupComp, out _) ||
            groupComp.GetAllControllers().Count == 0)
        {
            return;
        }

        __result = new ULS_VehicleTwoPassPromise(__instance, start, end, in settings, __result, vehicle);
    }
}
