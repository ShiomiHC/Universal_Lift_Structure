namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Pawn_DraftController), nameof(Pawn_DraftController.Drafted), MethodType.Setter)]
public static class Patch_DraftedReachability
{
    public static void Postfix(Pawn_DraftController __instance)
    {
        ULS_AutoGroupPathing.NotifyDraftedChanged(__instance.pawn);
    }
}
