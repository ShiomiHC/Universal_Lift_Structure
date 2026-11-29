using Verse.AI;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(GenConstruct), nameof(GenConstruct.CanConstruct),
    new[] { typeof(Thing), typeof(Pawn), typeof(bool), typeof(bool), typeof(JobDef) })]
public static class Patch_ControllerReplaceCanConstruct
{
    public static void Postfix(Thing t, ref bool __result)
    {
        if (!__result || !ULS_ControllerReplace.TryGetTargetFor(t, out Building_LiftController old))
        {
            return;
        }

        if (ULS_ControllerReplace.StateBlocks(old, out string reasonKey))
        {
            JobFailReason.Is(reasonKey.Translate());
            __result = false;
        }
    }
}
