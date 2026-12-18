using System.Reflection;
using System.Reflection.Emit;
using Verse.AI;

namespace Universal_Lift_Structure;

[HarmonyPatch]
internal static class Patch_DoorPassage
{
    [HarmonyPatch(typeof(Region), nameof(Region.Allows))]
    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> RegionCalls(IEnumerable<CodeInstruction> instructions,
        MethodBase original) => Replace(Replace(instructions, original, PhysicallyPass, nameof(RegionPass), 2),
        original, ForbiddenToPass, nameof(RegionForbidden), 1);

    [HarmonyPatch(typeof(Pawn_PathFollower), "NeedNewPath")]
    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> LookAheadCalls(IEnumerable<CodeInstruction> instructions,
        MethodBase original) => Replace(ReplaceForbidden(instructions, original), original, PhysicallyPass,
        nameof(LookAheadPass), 1);

    [HarmonyPatch(typeof(Pawn_PathFollower), "TryEnterNextPathCell")]
    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> EntryCalls(IEnumerable<CodeInstruction> instructions,
        MethodBase original) => ReplaceForbidden(instructions, original);

    private static IEnumerable<CodeInstruction> ReplaceForbidden(IEnumerable<CodeInstruction> instructions,
        MethodBase original) => Replace(instructions, original, ForbiddenToPass, nameof(Forbidden), 1);

    private static MethodInfo PhysicallyPass =>
        AccessTools.Method(typeof(Building_Door), nameof(Building_Door.CanPhysicallyPass));

    private static MethodInfo ForbiddenToPass =>
        AccessTools.Method(typeof(ForbidUtility), nameof(ForbidUtility.IsForbiddenToPass));

    private static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions, MethodBase original,
        MethodInfo from, string hook, int expected)
    {
        int hits = 0;
        foreach (CodeInstruction ins in instructions)
        {
            if (ins.Calls(from))
            {
                hits++;
                if (hook is nameof(RegionPass) or nameof(RegionForbidden))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(ins);
                }

                ins.opcode = OpCodes.Call;
                ins.operand = AccessTools.Method(typeof(Patch_DoorPassage), hook);
            }

            yield return ins;
        }

        if (hits != expected)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_DoorPassage_ReplaceSites",
                ULS_LogLocate.VanillaSite(original.DeclaringType.Name + "." + original.Name,
                    ULS_LogText.Fragment("ULS_Log_Frag_PortalDoor_ReaderHits", from.Name))));
        }
    }

    private static bool HasCells(Map map) => ULS_MapComps.TryGet(map, out var groups, out _) && groups.HasPassageCells;

    internal static bool RegionPass(Building_Door door, Pawn pawn, Region region)
    {
        return door.CanPhysicallyPass(pawn) || RegionTakenOver(door, pawn, region);
    }

    internal static bool RegionForbidden(Building_Door door, Pawn pawn, Region region)
    {
        return door.IsForbiddenToPass(pawn) && !RegionTakenOver(door, pawn, region);
    }

    private static bool RegionTakenOver(Building_Door door, Pawn pawn, Region region)
    {
        return pawn != null && HasCells(region.Map) &&
               ULS_PassageRules.TryGetPortalCell(region, out IntVec3 cell) && TakenOver(door, pawn, cell, doorBlocks: true);
    }

    private static bool TakenOver(Building_Door door, Pawn pawn, IntVec3 cell, bool doorBlocks = false)
    {
        ULS_CellPassage passage = ULS_PassageRules.EvaluateAsWall(door.Map, cell);
        return passage.standingDoor == door && passage.TakesOverDoor(pawn,
            doorBlocks || ULS_VehicleCompatHooks.IsVehicle?.Invoke(pawn) == true);
    }

    internal static bool LookAheadPass(Building_Door door, Pawn pawn) =>
        door.CanPhysicallyPass(pawn) || AllowsThroughDoor(door, pawn);

    internal static bool Forbidden(Building_Door door, Pawn pawn) =>
        door.IsForbiddenToPass(pawn) && !AllowsThroughDoor(door, pawn);

    private static bool AllowsThroughDoor(Building_Door door, Pawn pawn)
    {
        ULS_CellPassage passage = ULS_PassageRules.EvaluateAsWall(door.Map, door.Position);
        return passage.inTransitDoor
            ? passage.ForPawn(pawn).kind != ULS_PawnPassageKind.Blocked
            : passage.standingDoor == door && passage.TakesOverDoor(pawn, doorBlocks: true);
    }

    [HarmonyPatch(typeof(PathUtility), nameof(PathUtility.GetDoorCost))]
    [HarmonyPostfix]
    internal static void DoorCost_Postfix(Building_Door door, TraverseParms traverseParms, Pawn pawn, ref ushort __result)
    {
        Map map = door.Map;
        if (traverseParms.mode != TraverseMode.ByPawn || pawn == null || !HasCells(map) ||
            !TakenOver(door, pawn, door.Position))
        {
            return;
        }

        int ticks = 1;
        foreach (IntVec3 cell in door.OccupiedRect())
        {
            if (ULS_PassageRules.EvaluateAsWall(map, cell).controller is { } controller)
            {
                ticks = Math.Max(ticks, controller.PassageLiftTicksEstimate);
            }
        }

        __result = (ushort)Math.Min(ticks, ushort.MaxValue - 1);
    }
}
