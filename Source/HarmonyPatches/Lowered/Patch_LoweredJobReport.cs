using Verse.AI;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(JobDriver_IdleWhileDespawned), nameof(JobDriver_IdleWhileDespawned.GetReport))]
internal static class Patch_LoweredJobReport
{
    private static bool Prefix(JobDriver_IdleWhileDespawned __instance, ref string __result)
    {
        Pawn pawn = __instance.pawn;
        if (!ULS_LoweredPresence.InComponentContainer(pawn))
        {
            return true;
        }

        if (pawn.Deathresting)
        {
            __result = SanguophageUtility.DeathrestJobReport(pawn);
            return false;
        }

        bool asleep = (pawn.ParentHolder as Thing_ULS_ControllerContainer)?.RecordOf(pawn) is { asleep: true };
        __result = asleep
            ? "ReportSleeping".Translate().Resolve()
            : JobDriver_Carried.GetReport(pawn, ULS_LoweredPresence.SpawnedParentOrController(pawn));
        return false;
    }
}
