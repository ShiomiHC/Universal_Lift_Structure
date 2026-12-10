namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(JobDriver_Deconstruct), "get_TotalNeededWork")]
internal static class Patch_JobDriverDeconstruct_LinkedAndRuinWork
{
    [HarmonyPostfix]
    private static void Postfix(JobDriver_Deconstruct __instance, ref float __result)
    {
        Thing target = __instance.job.targetA.Thing.GetInnerIfMinified();
        if (target is Building_ULS_ControllerRuin ruin)
        {
            __result = Math.Clamp(ruin.ClearWork, 20f, 3000f);
            return;
        }

        if (target is not Building_LiftController controller || !controller.Spawned)
        {
            return;
        }

        int multiplier = ULS_LinkedRange.DeconstructWorkMultiplier(controller);
        if (multiplier != 1)
        {
            __result = Math.Clamp(controller.GetStatValue(StatDefOf.WorkToBuild) * multiplier, 20f, 3000f);
        }
    }
}
