using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Universal_Lift_Structure;
using UnityEngine;
using Vehicles;
using Verse;
using Verse.AI;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

[HarmonyPatch(typeof(VehiclePathGrid), nameof(VehiclePathGrid.CalculatedCostAt))]
public static class Patch_VehiclePathGrid_CalculatedCostAt
{
    public static void Postfix(Map ___map, VehicleDef ___createdFor, IntVec3 cell, ref int __result)
    {
        Map map = ___map;
        if (map == null || !cell.InBounds(map))
        {
            return;
        }

        ULS_CellPassage passage = Patch_PathGridCalculator_ThingCostAt.GridPassage(map, cell, ___createdFor);
        if (passage.Grid == ULS_GridVerdict.Vanilla)
        {
            return;
        }

        if (passage.Grid == ULS_GridVerdict.Wall)
        {
            __result = VehiclePathGrid.ImpassableCost;
            return;
        }

        if (__result < VehiclePathGrid.ImpassableCost)
        {
            __result = Math.Min(__result + passage.VehicleGridPhysical, VehiclePathGrid.ImpassableCost - 1);
        }
    }
}

[HarmonyPatch]
public static class Patch_PathGridCalculator_ThingCostAt
{
    private static MethodBase TargetMethod()
    {
        return AccessTools.Method("Vehicles.PathGridCalculator:ThingCostAt");
    }

    internal static ULS_CellPassage GridPassage(Map map, IntVec3 cell, VehicleDef vehicle)
    {
        ULS_CellPassage passage = ULS_PassageRules.EvaluateAsWall(map, cell);
        if (passage.controller == null || map.edificeGrid[cell] is not { } building)
        {
            return passage;
        }

        bool blocked = ULS_VehicleCompat.Impassable(vehicle, building.def);
        if (building != passage.controller.PassageStructureOnMap)
        {
            return blocked ? default : passage;
        }

        if (blocked && passage.structureClass == ULS_StructureClass.Passable)
        {
            return default;
        }

        return passage.ForVehicleStructure(blocked);
    }

    private static bool SkipInVehicleGridCost(Map map, IntVec3 cell, Thing thing, VehicleDef vehicle) =>
        thing is Building building && building is not Building_LiftController && map.edificeGrid[cell] == building &&
        GridPassage(map, cell, vehicle).Grid == ULS_GridVerdict.Walkable;

    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new(instructions);
        int vehicleAt = codes.FindIndex(code => code.opcode == OpCodes.Isinst && Equals(code.operand, typeof(VehiclePawn)));
        if (vehicleAt < 1 || vehicleAt + 1 >= codes.Count || !codes[vehicleAt - 1].IsLdloc() ||
            (codes[vehicleAt + 1].opcode != OpCodes.Brtrue && codes[vehicleAt + 1].opcode != OpCodes.Brtrue_S) ||
            vehicleAt != codes.FindLastIndex(code => code.opcode == OpCodes.Isinst && Equals(code.operand, typeof(VehiclePawn))))
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_Vehicle_ThingCostLoopMissing", ULS_VehicleLocate.Site("PathGridCalculator.ThingCostAt", ULS_LogText.Fragment("ULS_Log_Frag_Vehicle_ThingCostLoopSite"))));
        }

        codes.InsertRange(vehicleAt + 2, new[]
        {
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldarg_1),
            CodeInstruction.LoadLocal(codes[vehicleAt - 1].LocalIndex()),
            new CodeInstruction(OpCodes.Ldarg_2),
            new CodeInstruction(OpCodes.Call,
                AccessTools.Method(typeof(Patch_PathGridCalculator_ThingCostAt), nameof(SkipInVehicleGridCost))),
            new CodeInstruction(OpCodes.Brtrue, codes[vehicleAt + 1].operand),
        });
        return codes;
    }
}

[HarmonyPatch]
[HarmonyPatchCategory(ULS_VehiclePortalRegions.Category)]
public static class Patch_RegionSourceNormal_ExpectedRegionType
{
    private static MethodBase TargetMethod() => ULS_VehiclePortalRegions.ExpectedRegionType;

    public static void Postfix(IntVec3 cell, IPathingManager manager, ref RegionType __result)
    {
        if (__result == RegionType.Normal && ULS_VehiclePortalRegions.Enabled && ULS_VehiclePortalSnapshot.IsPortal(manager.Map, cell))
        {
            __result = RegionType.Portal;
        }
    }
}

[HarmonyPatch]
[HarmonyPatchCategory(ULS_VehiclePortalRegions.Category)]
public static class Patch_VehicleRegionAndRoomUpdater_CreateOrAttachToExistingRooms
{
    private static MethodBase TargetMethod() => ULS_VehiclePortalRegions.AttachRooms;

    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new(instructions);
        ULS_VehiclePortalRegions.RewriteRooms(codes);
        return codes;
    }
}

[HarmonyPatch]
[HarmonyPatchCategory(ULS_VehiclePortalRegions.Category)]
public static class Patch_VehicleRegionMaker_FloodFill
{
    private static MethodBase TargetMethod() => ULS_VehiclePortalRegions.FloodFill;

    public static void Prefix(IntVec3 start, VehicleRegion region)
    {
        if (region.type.IsOneCellRegion())
        {
            region.extentsLimit = CellRect.SingleCell(start);
        }
    }
}

[HarmonyPatch(typeof(VehiclePathingSystem), nameof(VehiclePathingSystem.FinalizeInit))]
public static class Patch_VehiclePathingSystem_FinalizeInit
{
    public static void Prefix(VehiclePathingSystem __instance)
    {
        ULS_VehicleCompat.RebuildPortalSnapshot(__instance);
    }
}

[HarmonyPatch(typeof(VehicleRegion), nameof(VehicleRegion.Allows))]
public static class Patch_VehicleRegion_Allows
{
    public static void Postfix(VehicleRegion __instance, TraverseParms traverseParms, ref bool __result)
    {
        if (!__result || __instance.type != RegionType.Portal)
        {
            return;
        }

        CellRect extents = __instance.extentsClose;
        IntVec3 cell = new(extents.minX, 0, extents.minZ);
        ULS_CellPassage passage = traverseParms.pawn == null
            ? ULS_PassageRules.EvaluateAsWall(__instance.Map, cell)
            : ULS_PassageRules.EvaluateFor(__instance.Map, cell, traverseParms.pawn);
        if (!passage.Portal)
        {
            return;
        }

        switch (traverseParms.mode)
        {
            case TraverseMode.ByPawn:
                if (traverseParms.pawn != null)
                {
                    __result = passage.ForPawn(traverseParms.pawn).kind != ULS_PawnPassageKind.Blocked;
                }

                return;
            case TraverseMode.NoPassClosedDoors:
            case TraverseMode.NoPassClosedDoorsOrWater:
                __result = passage.FreePassage;
                return;
        }
    }
}

[HarmonyPatch(typeof(VehicleIgnitionController), nameof(VehicleIgnitionController.Drafted), MethodType.Setter)]
public static class Patch_VehicleIgnitionController_Drafted
{
    public static void Postfix(VehiclePawn ___vehicle)
    {
        ULS_AutoGroupPathing.NotifyDraftedChanged(___vehicle);
    }
}
