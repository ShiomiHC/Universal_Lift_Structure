using System;
using System.Reflection;
using HarmonyLib;
using CoreLib.Performance;
using Universal_Lift_Structure;
using Vehicles;
using Verse;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

internal static class ULS_VehicleCompat
{
    private static Action<VehiclePathingSystem, IntVec3> RecalculatePathCostAtFor;

    internal static void Bind()
    {
        MethodInfo recalc = AccessTools.Method(typeof(PathingHelper), "RecalculatePerceivedPathCostAtFor",
            new[] { typeof(VehiclePathingSystem), typeof(IntVec3) });
        if (recalc == null)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_Vehicle_PathCostMissing", ULS_VehicleLocate.Member("PathingHelper.RecalculatePerceivedPathCostAtFor"));
        }
        else
        {
            RecalculatePathCostAtFor = AccessTools.MethodDelegate<Action<VehiclePathingSystem, IntVec3>>(recalc);
            ULS_VehicleCompatHooks.DirtyPathCost = DirtyPathCost;
        }

        ULS_VehicleCompatHooks.ReconcileRegionTypeAt = ReconcileRegionTypeAt;
        ULS_VehicleCompatHooks.ClearReachability = ClearReachability;

        ULS_VehicleCompatHooks.IsVehicle = static pawn => pawn is VehiclePawn;
        ULS_VehicleCompatHooks.Impassable = static (pawn, def) =>
            pawn is VehiclePawn vehicle && Impassable(vehicle.VehicleDef, def);
        ULS_VehicleCompatHooks.PathPeek = (path, index) => ((VehiclePath)path).Peek(index);
        ULS_VehicleCompatHooks.PathNodesLeft = path => path is VehiclePath { IsValid: true } found ? found.NodesLeft : 0;
        ULS_VehicleCompatHooks.StepCells = ULS_VehicleStepGate.StepCells;
        ULS_VehicleCompatHooks.RosterCells = ULS_VehicleStepGate.RosterCells;
    }

    internal static bool Impassable(VehicleDef vehicle, ThingDef def)
    {
        if (vehicle.properties.customThingCosts.TryGetValue(def, out int cost))
        {
            if (cost >= VehiclePathGrid.ImpassableCost)
            {
                return true;
            }
        }
        else
        {
            if ((vehicle.properties.defaultImpassable & DefaultImpassable.Things) != 0 || def.ImpassableForVehicles())
            {
                return true;
            }

            cost = def.pathCost;
        }

        return (ushort)cost >= VehiclePathGrid.ImpassableCost;
    }

    private static void DirtyPathCost(Map map, IntVec3 cell)
    {
        VehiclePathingSystem mapping = map.GetComponent<VehiclePathingSystem>();
        if (mapping != null)
        {
            using (new DedicatedThreadPause(mapping))
            {
                ULS_VehiclePortalSnapshot.Refresh(map, cell);
                RecalculatePathCostAtFor(mapping, cell);
                ReconcileRegionTypeAt(mapping, cell, dirty: true);
            }
        }
    }

    private static string ReconcileRegionTypeAt(Map map, IntVec3 cell)
    {
        VehiclePathingSystem mapping = map.GetComponent<VehiclePathingSystem>();
        if (mapping == null)
        {
            return null;
        }

        string detail = ULS_VehiclePortalSnapshot.Stale(map, cell)
            ? ULS_LogText.Format("ULS_Log_Frag_Vehicle_PortalMismatch", ULS_VehiclePortalSnapshot.Describe(map, cell),
                ULS_PassageRules.EvaluateAsWall(map, cell).Portal)
            : ReconcileRegionTypeAt(mapping, cell, dirty: false);
        if (detail == null)
        {
            return null;
        }

        using (new DedicatedThreadPause(mapping))
        {
            ULS_VehiclePortalSnapshot.Refresh(map, cell);
            ReconcileRegionTypeAt(mapping, cell, dirty: true);
        }

        return detail;
    }

    internal static void RebuildPortalSnapshot(VehiclePathingSystem mapping)
    {
        Map map = mapping.map;
        using (new DedicatedThreadPause(mapping))
        {
            ULS_VehiclePortalSnapshot.Build(map);
            foreach (IntVec3 cell in map.AllCells)
            {
                if (ULS_VehiclePortalSnapshot.IsPortal(map, cell))
                {
                    ReconcileRegionTypeAt(mapping, cell, dirty: true);
                }
            }
        }
    }

    private static string ReconcileRegionTypeAt(VehiclePathingSystem mapping, IntVec3 cell, bool dirty)
    {
        string mismatched = null;
        foreach (VehicleDef vehicleDef in mapping.GridOwners.AllOwners)
        {
            PathData data = mapping[vehicleDef];
            if (data.Suspended)
            {
                continue;
            }

            foreach (RegionGridType gridType in VehicleRegionGridManager.AllGridTypes)
            {
                VehicleRegionGrid grid = data.VehicleRegionGridManager[gridType];
                VehicleRegion region = grid.GetValidRegionAt(cell, rebuild: false);
                RegionType expected = grid.Source.ExpectedRegionType(cell, mapping, vehicleDef);
                if (region == null || region.type == expected)
                {
                    continue;
                }

                mismatched ??= ULS_LogText.Format("ULS_Log_Frag_Vehicle_RegionTypeMismatch", vehicleDef.defName, gridType,
                    region.type, expected);
                if (!dirty)
                {
                    return mismatched;
                }

                data.VehicleRegionDirtyer.NotifyWalkabilityChanged(cell);
                break;
            }
        }

        return mismatched;
    }

    private readonly struct DedicatedThreadPause : IDisposable
    {
        private readonly DedicatedThread thread;

        internal DedicatedThreadPause(VehiclePathingSystem mapping)
        {
            DedicatedThread candidate = mapping.dedicatedThread;
            thread = candidate is { State: DedicatedThread.ThreadState.Running } ? candidate : null;
            thread?.Suspend();
        }

        public void Dispose()
        {
            thread?.Unsuspend();
        }
    }

    private static void ClearReachability(Map map)
    {
        VehiclePathingSystem mapping = map.GetComponent<VehiclePathingSystem>();
        if (mapping == null)
        {
            return;
        }

        foreach (VehicleDef vehicleDef in VehicleHarmony.AllMoveableVehicleDefs)
        {
            mapping[vehicleDef].VehicleReachability.ClearCache();
        }
    }
}
