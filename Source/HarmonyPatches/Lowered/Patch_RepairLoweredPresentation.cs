using System.Reflection;
namespace Universal_Lift_Structure;

[ULS_PresentationPatch]
[HarmonyPatch(typeof(Pawn_RotationTracker), nameof(Pawn_RotationTracker.FaceTarget), typeof(LocalTargetInfo))]
internal static class Patch_FaceTarget_Lowered
{
    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(Pawn_RotationTracker), nameof(Pawn_RotationTracker.FaceTarget), [typeof(LocalTargetInfo)]) == null
            || AccessTools.Field(typeof(Pawn_RotationTracker), "pawn")?.FieldType != typeof(Pawn))
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_RepairLowered_Facing",
                ULS_LogLocate.VanillaMember("Pawn_RotationTracker.FaceTarget / pawn"));
            return false;
        }

        return true;
    }

    private static bool Prefix(Pawn_RotationTracker __instance, Pawn ___pawn, ref LocalTargetInfo __0)
    {
        if (__0.Thing is not { Spawned: false } thing || !ULS_LoweredPresence.InComponentContainer(thing)
            || thing.MapHeld != ___pawn.Map
            || (thing.ParentHolder as Thing_ULS_ControllerContainer)?.RecordOf(thing) is not { } record)
        {
            return true;
        }

        CellRect rect = ULS_LoweredPlacement.Footprint(record);
        if (!rect.Contains(___pawn.Position))
        {
            IntVec3 adjacent = IntVec3.Invalid;
            foreach (IntVec3 cell in rect)
            {
                if (cell.AdjacentToCardinal(___pawn.Position))
                {
                    adjacent = cell;
                    break;
                }

                if (cell.AdjacentTo8Way(___pawn.Position))
                {
                    adjacent = cell;
                }
            }

            if (adjacent.IsValid)
            {
                __0 = adjacent;
                return true;
            }
        }

        __instance.Face(rect.CenterVector3);
        return false;
    }
}

[ULS_PresentationPatch]
[HarmonyPatch]
internal static class Patch_WorkGiverOption_RepairLowered
{
    private static MethodInfo Target() => AccessTools.Method(typeof(FloatMenuOptionProvider_WorkGivers), "GetWorkGiverOption",
        [typeof(Pawn), typeof(WorkGiverDef), typeof(LocalTargetInfo), typeof(FloatMenuContext)]);

    public static bool Prepare()
    {
        if (Target()?.ReturnType != typeof(FloatMenuOption))
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_RepairLowered_Label",
                ULS_LogLocate.VanillaMember("FloatMenuOptionProvider_WorkGivers.GetWorkGiverOption"));
            return false;
        }

        return true;
    }

    private static MethodBase TargetMethod() => Target();

    private static void Postfix(Pawn __0, WorkGiverDef __1, LocalTargetInfo __2, FloatMenuOption __result)
    {
        if (__result == null || __1.Worker is not WorkGiver_ULS_RepairLowered giver)
        {
            return;
        }

        string area = "AreaLower".Translate();
        string prefix = "PrioritizeGeneric".Translate(__1.gerund, area).CapitalizeFirst();
        bool prioritize = __result.Label.StartsWith(prefix, StringComparison.Ordinal);
        if (!prioritize)
        {
            prefix = "CannotGenericWork".Translate(__1.verb, area);
            if (!__result.Label.StartsWith(prefix, StringComparison.Ordinal))
            {
                return;
            }
        }

        Building target = giver.TargetAt(__0, __2.Cell, true);
        if (target == null)
        {
            foreach (ULS_LoweredRecord record in WorkGiver_ULS_RepairLowered.DamagedAt(__0.Map, __2.Cell))
            {
                if (target != null)
                {
                    return;
                }

                target = (Building)record.thing;
            }
        }

        if (target != null)
        {
            string label = WorkGiver_ULS_RepairLowered.LoweredLabel(target);
            string replacement = prioritize ? "PrioritizeGeneric".Translate(__1.gerund, label).CapitalizeFirst()
                : "CannotGenericWork".Translate(__1.verb, label);
            __result.Label = replacement + __result.Label[prefix.Length..];
        }
    }
}
