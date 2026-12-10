using RimWorld.Planet;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(GravshipUtility), nameof(GravshipUtility.GenerateGravship))]
public static class Patch_GravshipStraddlingControllerContainers
{
    public sealed class State
    {
        public Map map;

        public List<Building> detachedStructures = new List<Building>();
    }

    public static void Prefix(Building_GravEngine engine, out State __state)
    {
        __state = new State { map = engine?.Map };

        if (ModsConfig.OdysseyActive && engine?.Map != null)
        {
            DetachStraddlingLiftStructures(engine.Map, engine.ValidSubstructure, __state.detachedStructures);
            ULS_AutoGroupPathing.FlushDirtyRegions(engine.Map);
        }
    }

    public static void Postfix(Building_GravEngine engine, State __state, Gravship __result)
    {
        Map map = __state.map;

        if (!ModsConfig.OdysseyActive || map == null || engine == null || __result == null)
        {
            return;
        }

        foreach (Building structure in __state.detachedStructures)
        {
            Building_LiftController.DestroyOnMapStructure(map, structure);
        }

        HashSet<IntVec3> valid = engine.ValidSubstructure;

        List<ULS_LoweredRecord> straddling = new List<ULS_LoweredRecord>();
        if (ULS_ControllerContainerMapComponent.For(map) is { } component)
        {
            IReadOnlyList<Thing_ULS_ControllerContainer> containers = component.AllContainers;
            for (int i = 0; i < containers.Count; i++)
            {
                IReadOnlyList<ULS_LoweredRecord> records = containers[i].Records;
                for (int j = 0; j < records.Count; j++)
                {
                    if (StraddlesShipEdge(ULS_LoweredPlacement.Footprint(records[j]), valid))
                    {
                        straddling.Add(records[j]);
                    }
                }
            }
        }

        for (int i = 0; i < straddling.Count; i++)
        {
            if (ULS_ControllerContainers.ContainerOf(straddling[i]) is { } container && container.Holds(straddling[i]))
            {
                container.DisposeRecord(straddling[i], map, ULS_LoweredDisposition.RefundInPlace);
            }
        }
    }

    private static void DetachStraddlingLiftStructures(Map map, HashSet<IntVec3> valid, List<Building> detached)
    {
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null)
        {
            return;
        }

        List<Building_LiftController> holders = new List<Building_LiftController>();
        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
        {
            if (run.contentInContainer)
            {
                continue;
            }

            foreach (KeyValuePair<Building_LiftController, Building> pair in run.structureByHolder)
            {
                Building structure = pair.Value;
                if (structure == null || structure.Destroyed || !structure.Spawned || structure.Map != map ||
                    !StraddlesFootprint(structure, valid))
                {
                    continue;
                }

                holders.Add(pair.Key);
            }
        }

        using var _ = new PooledHashSet<Building>(out HashSet<Building> seen);
        foreach (Building_LiftController holder in holders)
        {
            if (!groupComp.LiftDriver.DetachStructureForDestroy(holder, out Building structure) || structure == null ||
                !seen.Add(structure))
            {
                continue;
            }

            detached.Add(structure);
        }
    }

    private static bool StraddlesFootprint(Building structure, HashSet<IntVec3> valid)
    {
        return StraddlesShipEdge(
            GenAdj.OccupiedRect(structure.Position, structure.Rotation, structure.def.size), valid);
    }

    private static bool StraddlesShipEdge(CellRect footprint, HashSet<IntVec3> valid)
    {
        bool anyOnShip = false;
        bool allOnShip = true;
        foreach (IntVec3 cell in footprint)
        {
            if (valid.Contains(cell))
            {
                anyOnShip = true;
            }
            else
            {
                allOnShip = false;
            }
        }

        return anyOnShip && !allOnShip;
    }
}
