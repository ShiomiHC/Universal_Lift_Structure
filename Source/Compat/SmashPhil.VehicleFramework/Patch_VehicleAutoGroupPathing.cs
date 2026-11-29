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
    public static void Postfix(Map ___map, IntVec3 cell, ref int __result)
    {
        Map map = ___map;
        if (map == null || !cell.InBounds(map))
        {
            return;
        }

        ULS_CellPassage passage = ULS_PassageRules.Evaluate(map, cell);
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
            new CodeInstruction(OpCodes.Call,
                AccessTools.Method(typeof(ULS_PassageRules), nameof(ULS_PassageRules.SkipInGridCost))),
            new CodeInstruction(OpCodes.Brtrue, codes[vehicleAt + 1].operand),
        });
        return codes;
    }
}

[HarmonyPatch]
public static class Patch_RegionSourceNormal_ExpectedRegionType
{
    private static MethodBase TargetMethod()
    {
        return AccessTools.Method("Vehicles.RegionSourceNormal:Vehicles.IRegionSource.ExpectedRegionType");
    }

    public static void Postfix(IntVec3 cell, IPathingManager manager, ref RegionType __result)
    {
        if (__result == RegionType.Normal && ULS_VehiclePortalSnapshot.IsPortal(manager.Map, cell))
        {
            __result = RegionType.Portal;
        }
    }
}

[HarmonyPatch(typeof(VehicleRegionAndRoomUpdater), "CreateOrAttachToExistingRooms")]
public static class Patch_VehicleRegionAndRoomUpdater_CreateOrAttachToExistingRooms
{
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo setRoom = AccessTools.PropertySetter(typeof(VehicleRegion), nameof(VehicleRegion.Room));
        var codes = new List<CodeInstruction>(instructions);
        int earlyRet = -1;
        for (int i = 0; i + 2 < codes.Count; i++)
        {
            if (codes[i].Calls(setRoom) && codes[i + 1].opcode == OpCodes.Ret)
            {
                earlyRet = i + 1;
                break;
            }
        }

        if (earlyRet < 0)
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_Vehicle_RoomsEarlyRetMissing", ULS_VehicleLocate.Site("VehicleRegionAndRoomUpdater.CreateOrAttachToExistingRooms", ULS_LogText.Fragment("ULS_Log_Frag_Vehicle_RoomsEarlyRetSite"))));
        }

        object nextGroup = null;
        for (int i = earlyRet + 1; i < codes.Count; i++)
        {
            if (codes[i].opcode == OpCodes.Br || codes[i].opcode == OpCodes.Br_S)
            {
                nextGroup = codes[i].operand;
                break;
            }
        }

        if (nextGroup == null)
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_Vehicle_RoomsLoopIncrementMissing", ULS_VehicleLocate.Site("VehicleRegionAndRoomUpdater.CreateOrAttachToExistingRooms", ULS_LogText.Fragment("ULS_Log_Frag_Vehicle_RoomsLoopIncrementSite"))));
        }

        codes[earlyRet].opcode = OpCodes.Br;
        codes[earlyRet].operand = nextGroup;
        return codes;
    }
}

[HarmonyPatch]
public static class Patch_VehicleRegionMaker_FloodFill
{
    private static MethodBase TargetMethod()
    {
        return AccessTools.Method(AccessTools.Inner(typeof(VehicleRegionMaker), "FloodFiller"), "FloodFill");
    }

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
        ULS_CellPassage passage = ULS_PassageRules.Evaluate(__instance.Map, new IntVec3(extents.minX, 0, extents.minZ));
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
