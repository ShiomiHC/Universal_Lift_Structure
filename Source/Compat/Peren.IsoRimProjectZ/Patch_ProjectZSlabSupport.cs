using System;
using System.Collections.Generic;
using HarmonyLib;
using ProjectZ;
using Universal_Lift_Structure;
using Verse;
using Verse.AI;

namespace Universal_Lift_Structure.Compat.WithIsoRimProjectZ;

internal static class ULS_PZ_LiftStructureScope
{
    [ThreadStatic] private static int depth;
    [ThreadStatic] private static bool liftStructureOnly;

    internal static bool Active => depth > 0;

    internal static void Enter()
    {
        depth++;
        liftStructureOnly = false;
    }

    internal static void Exit()
    {
        depth--;
    }

    internal static void NoteLiftStructureOnly()
    {
        liftStructureOnly = true;
    }

    internal static bool TakeLiftStructureOnly()
    {
        bool value = liftStructureOnly;
        liftStructureOnly = false;
        return value;
    }
}

[HarmonyPatch(typeof(SlabSupport), nameof(SlabSupport.Supported))]
public static class Patch_SlabSupport_Supported
{
    [ULS_ScratchBuffer]
    private static readonly Queue<IntVec3> open = new Queue<IntVec3>();
    [ULS_ScratchBuffer]
    private static readonly HashSet<IntVec3> seen = new HashSet<IntVec3>();

    [HarmonyPrefix]
    public static bool Prefix(IntVec3 root, Map map, Thing ignore, bool countPlanned, ref bool __result)
    {
        if (!ULS_PZ_LiftStructureScope.Active)
        {
            return true;
        }

        if (countPlanned && SlabDrag.Sorting)
        {
            __result = true;
            return false;
        }

        HashSet<IntVec3> drag = countPlanned ? SlabDrag.Cells(map) : null;
        if (drag != null && SlabDrag.NoHolderNear(root))
        {
            __result = false;
            return false;
        }

        bool ours = Flood(root, map, countPlanned, drag,
            cell => cell.GetEdifice(map) != ignore && ULS_RoofSupport.HoldsRoofForBuilding(cell, map));
        if (!ours)
        {
            bool vanilla = Flood(root, map, countPlanned, drag,
                cell => cell.GetEdifice(map) != ignore && ULS_RoofSupport.IsVanillaRoofHolder(cell, map));
            if (vanilla)
            {
                ULS_PZ_LiftStructureScope.NoteLiftStructureOnly();
            }
        }

        __result = ours;
        return false;
    }

    private static bool Flood(IntVec3 root, Map map, bool countPlanned, HashSet<IntVec3> drag,
        Func<IntVec3, bool> holdsRoofAt)
    {
        if (!root.IsValid || !root.InBounds(map))
        {
            return false;
        }

        open.Clear();
        seen.Clear();
        open.Enqueue(root);
        seen.Add(root);
        bool found = false;
        while (open.Count > 0 && !found)
        {
            IntVec3 x = open.Dequeue();
            for (int i = 0; i < 5; i++)
            {
                IntVec3 h = x + GenAdj.CardinalDirectionsAndInside[i];
                if (h.InBounds(map) && h.InHorDistOf(root, RoofCollapseUtility.RoofMaxSupportDistance) &&
                    holdsRoofAt(h))
                {
                    found = true;
                    break;
                }
            }

            for (int i = 0; i < 4; i++)
            {
                IntVec3 n = x + GenAdj.CardinalDirections[i];
                if (n.InBounds(map) && !seen.Contains(n) &&
                    n.InHorDistOf(root, RoofCollapseUtility.RoofMaxSupportDistance) &&
                    (map.roofGrid.Roofed(n) || countPlanned && PlannedAbove(n, map, drag)))
                {
                    seen.Add(n);
                    open.Enqueue(n);
                }
            }
        }

        open.Clear();
        seen.Clear();
        return found;
    }

    private static bool PlannedAbove(IntVec3 n, Map map, HashSet<IntVec3> drag)
    {
        IntVec3 up = StairShape.Above(n, map);
        return drag != null && drag.Contains(up) || PlaceWorker_Stairs.FloorPlanned(up, map) ||
            ShipDeck.Planned(up, map);
    }
}

[HarmonyPatch(typeof(PlaceWorker_UpperFloor), nameof(PlaceWorker_UpperFloor.Check))]
public static class Patch_PlaceWorker_UpperFloor_Check
{
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    public static void Prefix()
    {
        ULS_PZ_LiftStructureScope.Enter();
    }

    [HarmonyPostfix]
    [HarmonyPriority(Priority.Last)]
    public static void Postfix(ref AcceptanceReport __result)
    {
        bool liftStructureOnly = ULS_PZ_LiftStructureScope.TakeLiftStructureOnly();
        if (!__result.Accepted && liftStructureOnly)
        {
            __result = new AcceptanceReport("ULS_Message_Roof_LiftStructureNoSupport".Translate());
        }
    }

    [HarmonyFinalizer]
    public static void Finalizer()
    {
        ULS_PZ_LiftStructureScope.Exit();
    }
}

[HarmonyPatch(typeof(ShipDeck), nameof(ShipDeck.Check))]
public static class Patch_ShipDeck_Check
{
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    public static void Prefix()
    {
        ULS_PZ_LiftStructureScope.Enter();
    }

    [HarmonyPostfix]
    [HarmonyPriority(Priority.Last)]
    public static void Postfix(ref AcceptanceReport __result)
    {
        bool liftStructureOnly = ULS_PZ_LiftStructureScope.TakeLiftStructureOnly();
        if (!__result.Accepted && liftStructureOnly)
        {
            __result = new AcceptanceReport("ULS_Message_Roof_LiftStructureNoSupport".Translate());
        }
    }

    [HarmonyFinalizer]
    public static void Finalizer()
    {
        ULS_PZ_LiftStructureScope.Exit();
    }
}

[HarmonyPatch(typeof(CanConstruct_SlabSupport_Patch), nameof(CanConstruct_SlabSupport_Patch.Prefix))]
public static class Patch_CanConstruct_SlabSupport
{
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    public static void Prefix()
    {
        ULS_PZ_LiftStructureScope.Enter();
    }

    [HarmonyPostfix]
    [HarmonyPriority(Priority.Last)]
    public static void Postfix(ref bool __result)
    {
        bool liftStructureOnly = ULS_PZ_LiftStructureScope.TakeLiftStructureOnly();
        if (!__result && liftStructureOnly)
        {
            JobFailReason.Is("ULS_Message_Roof_LiftStructureNoSupport".Translate());
        }
    }

    [HarmonyFinalizer]
    public static void Finalizer()
    {
        ULS_PZ_LiftStructureScope.Exit();
    }
}

[HarmonyPatch(typeof(CanConstruct_ShipDeck_Patch), nameof(CanConstruct_ShipDeck_Patch.Prefix))]
public static class Patch_CanConstruct_ShipDeck
{
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    public static void Prefix()
    {
        ULS_PZ_LiftStructureScope.Enter();
    }

    [HarmonyPostfix]
    [HarmonyPriority(Priority.Last)]
    public static void Postfix(ref bool __result)
    {
        bool liftStructureOnly = ULS_PZ_LiftStructureScope.TakeLiftStructureOnly();
        if (!__result && liftStructureOnly)
        {
            JobFailReason.Is("ULS_Message_Roof_LiftStructureNoSupport".Translate());
        }
    }

    [HarmonyFinalizer]
    public static void Finalizer()
    {
        ULS_PZ_LiftStructureScope.Exit();
    }
}
