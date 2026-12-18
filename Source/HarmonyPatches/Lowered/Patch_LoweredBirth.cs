namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(PawnUtility), nameof(PawnUtility.TrySpawnHatchedOrBornPawn))]
internal static class Patch_LoweredBirth
{
    [HarmonyPrefix]
    private static bool Prefix(Pawn pawn, Thing motherOrEgg, ref bool __result)
    {
        if (!ULS_LoweredSubtree.TryGetHost(motherOrEgg, out Thing host))
        {
            return true;
        }

        __result = LowerInWithHost(pawn, motherOrEgg, host);
        return false;
    }

    internal static bool LowerInWithHost(Thing born, Thing birther, Thing host)
    {
        Building_LiftController controller = ULS_LoweredSubtree.ControllerFor(birther);
        if (controller == null)
        {
            ULS_LogText.Report("ULS_Log_Error_Loss_LoweredBirth_NoController", birther.LabelCap, born.LabelCap);
            return false;
        }

        Thing_ULS_ControllerContainer target = host as Thing_ULS_ControllerContainer ?? Thing_ULS_ControllerContainer.Create();
        return controller.LowerInThing(born, target, birther.PositionHeld, out _, stowedTray: ULS_LoweredNewThings.StowedTrayOf(birther));
    }
}

[HarmonyPatch(typeof(PregnancyUtility), nameof(PregnancyUtility.ApplyBirthOutcome))]
internal static class Patch_LoweredStillbirth
{
    [HarmonyPostfix]
    private static void Postfix(Thing __result, Thing birtherThing)
    {
        if (__result is not Corpse corpse || corpse.Spawned || corpse.ParentHolder != null)
        {
            return;
        }

        if (ULS_LoweredSubtree.TryGetHost(birtherThing, out Thing host))
        {
            Patch_LoweredBirth.LowerInWithHost(corpse, birtherThing, host);
        }
    }
}
