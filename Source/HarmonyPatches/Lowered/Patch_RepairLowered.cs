using System.Reflection;
using System.Reflection.Emit;
using Verse.AI;

namespace Universal_Lift_Structure;

[HarmonyPatch]
internal static class Patch_JobDriverRepair_LoweredTarget
{
    private static MethodBase TargetMethod() =>
        AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(JobDriver_Repair), "MakeNewToils"));

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo failOn = AccessTools.Method(typeof(Patch_JobDriverRepair_LoweredTarget), nameof(FailOnAbsentNullOrForbidden));
        MethodInfo gotoThing = AccessTools.Method(typeof(Patch_JobDriverRepair_LoweredTarget), nameof(GotoThing));
        int failOnHits = 0;
        int gotoHits = 0;
        foreach (CodeInstruction ci in instructions)
        {
            if (ci.operand is MethodInfo m && m.DeclaringType == typeof(ToilFailConditions)
                && m.Name == nameof(ToilFailConditions.FailOnDespawnedNullOrForbidden))
            {
                ci.opcode = OpCodes.Call;
                ci.operand = failOn;
                failOnHits++;
            }
            else if (ci.operand is MethodInfo g && g.DeclaringType == typeof(Toils_Goto)
                     && g.Name == nameof(Toils_Goto.GotoThing) && g.GetParameters().Length == 3)
            {
                ci.opcode = OpCodes.Call;
                ci.operand = gotoThing;
                gotoHits++;
            }

            yield return ci;
        }

        if (failOnHits != 1 || gotoHits != 1)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_RepairLowered_MissingSite",
                ULS_LogLocate.VanillaSite("JobDriver_Repair.MakeNewToils",
                    ULS_LogText.Fragment("ULS_Log_Frag_RepairLowered_DriverSite"))));
        }
    }

    internal static bool Absent(Pawn actor, LocalTargetInfo target)
    {
        Thing thing = target.Thing;
        if (thing == null || thing.Destroyed)
        {
            return true;
        }

        if (thing.Spawned)
        {
            return thing.Map != actor.Map;
        }

        return !ULS_LoweredPresence.InComponentContainer(thing) || thing.MapHeld != actor.Map;
    }

    private static JobDriver_Repair FailOnAbsentNullOrForbidden(JobDriver_Repair f, TargetIndex ind)
    {
        f.AddEndCondition(() => Absent(f.pawn, f.job.GetTarget(ind)) ? JobCondition.Incompletable : JobCondition.Ongoing);
        f.FailOnForbidden(ind);
        return f;
    }

    private static Toil GotoThing(TargetIndex ind, PathEndMode peMode, bool canGotoSpawnedParent)
    {
        Toil toil = ToilMaker.MakeToil("GotoThing");
        toil.initAction = () =>
        {
            Pawn actor = toil.actor;
            LocalTargetInfo target = actor.jobs.curJob.GetTarget(ind);
            if (peMode == PathEndMode.OnCell && target.Thing is { Spawned: false } thing
                && (thing.ParentHolder as Thing_ULS_ControllerContainer)?.RecordOf(thing) is { } record)
            {
                target = ULS_LoweredPlacement.Anchor(record);
            }

            actor.pather.StartPath(target, peMode);
        };
        toil.defaultCompleteMode = ToilCompleteMode.PatherArrival;
        toil.AddEndCondition(() =>
            Absent(toil.actor, toil.actor.jobs.curJob.GetTarget(ind)) ? JobCondition.Incompletable : JobCondition.Ongoing);
        return toil;
    }
}

[HarmonyPatch(typeof(JobGiver_Work), "WorkGiversRelated")]
internal static class Patch_WorkGiversRelated_RepairLowered
{
    private static void Postfix(WorkGiverDef current, WorkGiverDef next, ref bool __result)
    {
        if (next.giverClass == typeof(WorkGiver_ULS_RepairLowered))
        {
            __result = current == WorkGiverDefOf.Repair || current.giverClass == typeof(WorkGiver_ULS_RepairLowered);
        }
        else if (next == WorkGiverDefOf.Repair && current.giverClass == typeof(WorkGiver_ULS_RepairLowered))
        {
            __result = true;
        }
    }
}

[HarmonyPatch(typeof(ListerBuildingsRepairable), nameof(ListerBuildingsRepairable.Notify_BuildingRepaired))]
internal static class Patch_ListerBuildingsRepairable_SkipLowered
{
    private static bool Prefix(Building b)
    {
        if (b.Spawned)
        {
            return true;
        }

        if (b.ParentHolder is Thing_ULS_ControllerContainer { Component: { } component } container
            && container.RecordOf(b) is { } record)
        {
            component.CheckRepair(record, true);
        }

        return false;
    }
}

[HarmonyPatch(typeof(Pawn_PathFollower), "NeedNewPath")]
internal static class Patch_PathFollower_LoweredDestination
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo getMap = AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.Map));
        MethodInfo getThing = AccessTools.PropertyGetter(typeof(LocalTargetInfo), nameof(LocalTargetInfo.Thing));
        MethodInfo replacement = AccessTools.Method(typeof(Patch_PathFollower_LoweredDestination), nameof(MapOrLoweredMap));
        int hits = 0;
        CodeInstruction previous = null;
        foreach (CodeInstruction ci in instructions)
        {
            if (ci.Calls(getMap) && previous != null && previous.Calls(getThing))
            {
                ci.opcode = OpCodes.Call;
                ci.operand = replacement;
                hits++;
            }

            previous = ci;
            yield return ci;
        }

        if (hits != 1)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_RepairLowered_MissingSite",
                ULS_LogLocate.VanillaSite("Pawn_PathFollower.NeedNewPath",
                    ULS_LogText.Fragment("ULS_Log_Frag_RepairLowered_MapSite"))));
        }
    }

    private static Map MapOrLoweredMap(Thing thing) =>
        thing.Spawned ? thing.Map : ULS_LoweredPresence.InComponentContainer(thing) ? thing.MapHeld : null;
}

[HarmonyPatch(typeof(GenConstruct), nameof(GenConstruct.GetWallAttachedTo), typeof(Thing))]
internal static class Patch_GetWallAttachedTo_Lowered
{
    private static bool Prefix(Thing thing, ref Thing __result)
    {
        if (thing == null || thing.Spawned || thing.ParentHolder is not Thing_ULS_ControllerContainer container
            || container.Component is not ULS_ControllerContainerMapComponent comp)
        {
            return true;
        }

        ULS_LoweredRecord record = container.RecordOf(thing);
        if (record == null || GenConstruct.BuiltDefOf(thing.def) is not ThingDef { building.isAttachment: true })
        {
            return true;
        }

        IntVec3 wallCell = ULS_LoweredPlacement.Anchor(record) + ULS_LoweredPlacement.Rotation(record).FacingCell;
        List<ULS_LoweredRecord> candidates = record.stowedTray < 0 ? comp.CoveringAt(wallCell) : comp.StowedAt(wallCell);
        __result = null;
        if (candidates != null)
        {
            for (int i = 0; i < candidates.Count; i++)
            {
                Thing wall = candidates[i].thing;
                if ((record.stowedTray < 0 || candidates[i].stowedTray == record.stowedTray)
                    && GenConstruct.BuiltDefOf(wall.def) is ThingDef { building.supportsWallAttachments: true })
                {
                    __result = wall;
                    return false;
                }
            }
        }

        Map map = thing.MapHeld;
        if (wallCell.InBounds(map) && wallCell.GetEdifice(map) is { } edifice
            && GenConstruct.BuiltDefOf(edifice.def) is ThingDef { building.supportsWallAttachments: true })
        {
            __result = edifice;
        }

        return false;
    }
}
