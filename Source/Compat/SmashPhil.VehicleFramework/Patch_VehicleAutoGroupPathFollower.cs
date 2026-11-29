using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using CoreLib;
using HarmonyLib;
using Unity.Mathematics;
using Universal_Lift_Structure;
using UnityEngine;
using SmashTools;
using Vehicles;
using Verse;
using Verse.AI;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

internal static class ULS_VehicleStepGate
{
    private sealed class Step
    {
        internal IntVec3 from = IntVec3.Invalid;
        internal IntVec3 next = IntVec3.Invalid;
        internal readonly List<IntVec3> cells = new();
        internal bool held;

        internal IntVec3 rerouteFrom = IntVec3.Invalid;
    }

    private static readonly ConditionalWeakTable<VehiclePathFollower, Step> Steps = new();

    internal static ULS_EntryKind BeginStep(VehiclePathFollower follower, VehiclePawn vehicle)
    {
        Step step = Capture(follower, vehicle);
        ULS_EntryKind kind = Judge(follower, vehicle, step, pushApproach: false);
        step.held = kind == ULS_EntryKind.Wait;
        return kind;
    }

    internal static bool HoldThisTick(VehiclePathFollower follower, VehiclePawn vehicle)
    {
        Step step = Current(follower, vehicle);
        ULS_EntryKind kind = Judge(follower, vehicle, step, pushApproach: true);
        if (kind == ULS_EntryKind.Blocked)
        {
            step.held = false;
            Reroute(follower, vehicle);
            return true;
        }

        step.held = kind == ULS_EntryKind.Wait;
        return step.held;
    }

    internal static ULS_EntryKind VerdictAtEntry(VehiclePathFollower follower, VehiclePawn vehicle)
    {
        return Judge(follower, vehicle, Current(follower, vehicle), pushApproach: true);
    }

    internal static int EntryPhysical(VehiclePathFollower follower, VehiclePawn vehicle)
    {
        int max = 0;
        foreach (IntVec3 cell in Current(follower, vehicle).cells)
        {
            max = Math.Max(max, ULS_PassageRules.Evaluate(vehicle.Map, cell).VehicleEntryPhysical);
        }

        return max;
    }

    internal static void Reroute(VehiclePathFollower follower, VehiclePawn vehicle)
    {
        Step step = Steps.GetValue(follower, static _ => new Step());
        LocalTargetInfo destination = follower.Destination;
        if (step.rerouteFrom == vehicle.Position || !destination.IsValid ||
            !vehicle.CanReachVehicle(destination, PathEndMode.OnCell, Danger.Deadly))
        {
            follower.PatherFailed();
            return;
        }

        step.rerouteFrom = vehicle.Position;
        follower.StopDead();
        follower.StartPath(destination, PathEndMode.OnCell);
    }

    internal static int HeadLead(VehiclePawn vehicle) => vehicle.VehicleDef.Size.z / 2;

    internal static bool IsHeld(VehiclePathFollower follower, VehiclePawn vehicle)
    {
        return Steps.TryGetValue(follower, out Step step) && step.held &&
               step.next == follower.nextCell && step.from == vehicle.Position;
    }

    private static Step Current(VehiclePathFollower follower, VehiclePawn vehicle)
    {
        return Steps.TryGetValue(follower, out Step step) && step.next == follower.nextCell &&
               step.from == vehicle.Position
            ? step
            : Capture(follower, vehicle);
    }

    private static Step Capture(VehiclePathFollower follower, VehiclePawn vehicle)
    {
        Step step = Steps.GetValue(follower, static _ => new Step());
        step.from = vehicle.Position;
        step.next = follower.nextCell;
        step.held = false;
        step.cells.Clear();
        if (vehicle is not { Spawned: true } || !step.next.IsValid || step.next == step.from)
        {
            return step;
        }

        Map map = vehicle.Map;
        CellRect occupied = vehicle.OccupiedRect();
        IntVec2 size = vehicle.VehicleDef.Size;
        foreach (int2 c in new EntityRect(step.next.x, step.next.z, size.x, size.z,
                     new Orientation(StepRotation(vehicle, step.from, step.next).AsInt)))
        {
            IntVec3 cell = new IntVec3(c.x, 0, c.y);
            if (!cell.InBounds(map) || occupied.Contains(cell))
            {
                continue;
            }

            ULS_CellPassage passage = ULS_PassageRules.Evaluate(map, cell);
            if (passage.phase != ULS_PassagePhase.Ignored && passage.controller != null)
            {
                step.cells.Add(cell);
            }
        }

        return step;
    }

    private static Rot8 StepRotation(VehiclePawn vehicle, IntVec3 from, IntVec3 next)
    {
        VehicleDef def = vehicle.VehicleDef;
        if (!def.graphicData.drawRotated)
        {
            return Rot8.North;
        }

        Rot4 rotation;
        if (!def.rotatable)
        {
            rotation = def.defaultPlacingRot;
        }
        else
        {
            IntVec3 delta = next - from;
            rotation = delta.x > 0 ? Rot4.East : delta.x < 0 ? Rot4.West : delta.z > 0 ? Rot4.North : Rot4.South;
        }

        return new Rot8(rotation, vehicle.Angle);
    }

    private static readonly AccessTools.FieldRef<VehiclePathFollower, PathSettings.GridSetting> PathSearch = BindPathSearch();

    private static AccessTools.FieldRef<VehiclePathFollower, PathSettings.GridSetting> BindPathSearch()
    {
        FieldInfo field = AccessTools.Field(typeof(VehiclePathFollower), "pathSearch");
        if (field == null || field.FieldType != typeof(PathSettings.GridSetting))
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_Vehicle_PathSearchMissing", ULS_VehicleLocate.Member("VehiclePathFollower.pathSearch"));
            return null;
        }

        return AccessTools.FieldRefAccess<VehiclePathFollower, PathSettings.GridSetting>(field);
    }

    internal static bool IsBreachPather(VehiclePathFollower follower)
    {
        return PathSearch != null && (PathSearch(follower) & PathSettings.GridSetting.BreachWalls) != 0;
    }

    internal static bool BreachRams(VehiclePathFollower follower, Map map, IntVec3 cell, in ULS_CellPassage passage)
    {
        return passage.StandingDiggable(map, cell, in ULS_VehicleBlockedPathOffsets.BreachDig) && IsBreachPather(follower);
    }

    private static ULS_EntryKind Judge(VehiclePathFollower follower, VehiclePawn vehicle, Step step, bool pushApproach)
    {
        ULS_EntryKind result = ULS_EntryKind.Pass;
        bool breach = IsBreachPather(follower);
        foreach (IntVec3 cell in step.cells)
        {
            if (breach && ULS_PassageRules.Evaluate(vehicle.Map, cell) is var passage &&
                passage.ForPawn(vehicle).kind == ULS_PawnPassageKind.Blocked &&
                passage.StandingDiggable(vehicle.Map, cell, in ULS_VehicleBlockedPathOffsets.BreachDig))
            {
                continue;
            }

            ULS_EntryVerdict verdict = ULS_AutoGroupPathing.EvaluateEntry(vehicle, cell, pushApproach);
            if (verdict.kind == ULS_EntryKind.Blocked)
            {
                return ULS_EntryKind.Blocked;
            }

            if (verdict.kind == ULS_EntryKind.Wait && verdict.ticks > 0)
            {
                result = ULS_EntryKind.Wait;
            }
        }

        return result;
    }
}

[HarmonyPatch(typeof(VehiclePathFollower), nameof(VehiclePathFollower.StartPath))]
public static class Patch_VehiclePathFollower_StartPath
{
    public static bool Prefix(VehiclePathFollower __instance, VehiclePawn ___vehicle, LocalTargetInfo dest,
        PathEndMode peMode, bool ignoreReachability)
    {
        if (ignoreReachability || ___vehicle is not { Spawned: true, Drafted: true } || !dest.IsValid ||
            (dest.HasThing && dest.ThingDestroyed) || ___vehicle.CanReachVehicle(dest, peMode, Danger.Deadly))
        {
            return true;
        }

        __instance.PatherFailed();
        return false;
    }
}

[HarmonyPatch(typeof(VehiclePathFollower), "SetupMoveIntoNextCell")]
public static class Patch_VehiclePathFollower_SetupMoveIntoNextCell
{
    private const float MaxStepCost = 450f;

    public static void Postfix(VehiclePathFollower __instance, VehiclePawn ___vehicle)
    {
        if (___vehicle == null)
        {
            return;
        }

        if (ULS_VehicleStepGate.BeginStep(__instance, ___vehicle) == ULS_EntryKind.Blocked)
        {
            ULS_VehicleStepGate.Reroute(__instance, ___vehicle);
            return;
        }

        ChargeEntryPhysical(__instance, ___vehicle);
        ULS_AutoGroupPathing.NotifySetupMove(___vehicle, __instance.nextCell,
            ULS_RemainingPath.FromVehiclePath(__instance.curPath), ULS_VehicleStepGate.HeadLead(___vehicle));
    }

    private static void ChargeEntryPhysical(VehiclePathFollower follower, VehiclePawn vehicle)
    {
        if (!vehicle.Spawned || follower.nextCell == vehicle.Position)
        {
            return;
        }

        float add = Math.Min(ULS_VehicleStepGate.EntryPhysical(follower, vehicle),
            MaxStepCost - follower.nextCellCostTotal);
        if (add <= 0f)
        {
            return;
        }

        follower.nextCellCostTotal += add;
        follower.nextCellCostLeft += add;
    }
}

[HarmonyPatch(typeof(VehiclePathFollower), "TryEnterNextPathCell")]
public static class Patch_VehiclePathFollower_TryEnterNextPathCell
{
    public static bool Prefix(VehiclePathFollower __instance, VehiclePawn ___vehicle)
    {
        if (___vehicle is not { Spawned: true } || __instance.nextCell == ___vehicle.Position)
        {
            return true;
        }

        switch (ULS_VehicleStepGate.VerdictAtEntry(__instance, ___vehicle))
        {
            case ULS_EntryKind.Blocked:
                ULS_VehicleStepGate.Reroute(__instance, ___vehicle);
                return false;
            case ULS_EntryKind.Wait:
                return false;
            default:
                return true;
        }
    }
}

[HarmonyPatch(typeof(VehiclePathFollower), nameof(VehiclePathFollower.PatherTick))]
public static class Patch_VehiclePathFollower_PatherTick
{
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        FieldInfo controllerField = AccessTools.Field(typeof(VehiclePathFollower), "controller");
        FieldInfo vehicleField = AccessTools.Field(typeof(VehiclePathFollower), "vehicle");
        MethodInfo controllerTick = controllerField == null ? null : AccessTools.Method(controllerField.FieldType, "Tick");
        MethodInfo costToPay = AccessTools.Method(typeof(VehiclePathFollower), "CostToPayThisTick");
        if (vehicleField == null || controllerTick == null || costToPay == null)
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_Vehicle_PatherTickSitesMissing", ULS_VehicleLocate.Site("VehiclePathFollower.PatherTick", ULS_LogText.Fragment("ULS_Log_Frag_Vehicle_PatherTickSite"))));
        }

        List<CodeInstruction> codes = new(instructions);
        int tickAt = codes.FindIndex(c => c.Calls(controllerTick));
        int costAt = codes.FindIndex(c => c.Calls(costToPay));
        if (tickAt < 0 || costAt < 0 || tickAt != codes.FindLastIndex(c => c.Calls(controllerTick)) ||
            costAt != codes.FindLastIndex(c => c.Calls(costToPay)) || costAt < tickAt)
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_Vehicle_PatherTickSitesMissing", ULS_VehicleLocate.Site("VehiclePathFollower.PatherTick", ULS_LogText.Fragment("ULS_Log_Frag_Vehicle_PatherTickSite"))));
        }

        codes.InsertRange(costAt + 1, new[]
        {
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldfld, vehicleField),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Patch_VehiclePathFollower_PatherTick), nameof(AfterCostToPay))),
        });

        Label skip = generator.DefineLabel();
        Label after = generator.DefineLabel();
        codes[tickAt + 1].labels.Add(after);
        CodeInstruction tickCall = codes[tickAt];
        CodeInstruction first = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(tickCall);
        codes.RemoveAt(tickAt);
        codes.InsertRange(tickAt, new[]
        {
            first,
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldfld, vehicleField),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Patch_VehiclePathFollower_PatherTick), nameof(SkipControllerTick))),
            new CodeInstruction(OpCodes.Brtrue, skip),
            tickCall,
            new CodeInstruction(OpCodes.Br, after),
            new CodeInstruction(OpCodes.Pop).WithLabels(skip),
        });
        return codes;
    }

    public static bool SkipControllerTick(VehiclePathFollower follower, VehiclePawn vehicle)
    {
        return ULS_VehicleStepGate.IsHeld(follower, vehicle);
    }

    public static float AfterCostToPay(float cost, VehiclePathFollower follower, VehiclePawn vehicle)
    {
        return vehicle is { Spawned: true } && ULS_VehicleStepGate.HoldThisTick(follower, vehicle) ? 0f : cost;
    }
}

[HarmonyPatch(typeof(VehiclePathFollower), "NeedNewPath")]
public static class Patch_VehiclePathFollower_NeedNewPath
{
    private static int NeedNewValue;
    private static int NoneValue;
    private static int FailValue;

    private static Func<VehiclePathFollower, int> LookAheadStartingIndex;

    public static bool Prepare()
    {
        Type requestType = AccessTools.Inner(typeof(VehiclePathFollower), "PathRequest");
        FieldInfo needNew = requestType == null ? null : AccessTools.Field(requestType, "NeedNew");
        FieldInfo none = requestType == null ? null : AccessTools.Field(requestType, "None");
        FieldInfo fail = requestType == null ? null : AccessTools.Field(requestType, "Fail");
        if (requestType == null || !requestType.IsEnum || needNew == null || none == null || fail == null)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_Vehicle_PathRequestMissing", ULS_VehicleLocate.Member("VehiclePathFollower.PathRequest.NeedNew / None / Fail"));
            return false;
        }

        MethodInfo lookAhead = AccessTools.PropertyGetter(typeof(VehiclePathFollower), "LookAheadStartingIndex");
        if (lookAhead == null || lookAhead.ReturnType != typeof(int))
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_Vehicle_LookAheadMissing", ULS_VehicleLocate.Member("VehiclePathFollower.LookAheadStartingIndex"));
            return false;
        }

        LookAheadStartingIndex = AccessTools.MethodDelegate<Func<VehiclePathFollower, int>>(lookAhead);
        NeedNewValue = Convert.ToInt32(needNew.GetRawConstantValue());
        NoneValue = Convert.ToInt32(none.GetRawConstantValue());
        FailValue = Convert.ToInt32(fail.GetRawConstantValue());
        return true;
    }

    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo hook = AccessTools.Method(typeof(Patch_VehiclePathFollower_NeedNewPath),
            nameof(AfterNeedNewPath));
        FieldInfo vehicleField = AccessTools.Field(typeof(VehiclePathFollower), "vehicle");
        FieldInfo curPathField = AccessTools.Field(typeof(VehiclePathFollower), nameof(VehiclePathFollower.curPath));
        foreach (CodeInstruction ins in instructions)
        {
            if (ins.opcode == OpCodes.Ret)
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldfld, vehicleField);
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldfld, curPathField);
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, hook);
            }

            yield return ins;
        }
    }

    private const int LookAheadNodes = 5;

    public static int AfterNeedNewPath(int original, VehiclePawn vehicle, VehiclePath curPath,
        VehiclePathFollower follower)
    {
        if (original != NoneValue || vehicle == null)
        {
            return original;
        }

        ULS_RemainingPath path = ULS_RemainingPath.FromVehiclePath(curPath);
        if (path.NodesLeft <= 0)
        {
            return original;
        }

        int start = LookAheadStartingIndex(follower);
        int end = Math.Min(start + LookAheadNodes, path.NodesLeft);
        Map map = vehicle.Map;
        for (int i = start; i < end; i++)
        {
            IntVec3 cell = path.Peek(i);
            ULS_CellPassage passage = ULS_PassageRules.Evaluate(map, cell);
            if (passage.ForPawn(vehicle).kind == ULS_PawnPassageKind.Blocked &&
                !ULS_VehicleStepGate.BreachRams(follower, map, cell, in passage))
            {
                return vehicle.CanReachVehicle(follower.Destination, PathEndMode.OnCell, Danger.Deadly)
                    ? NeedNewValue
                    : FailValue;
            }
        }

        return original;
    }
}
