namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(GenConstruct), nameof(GenConstruct.BlocksConstruction))]
public static class Patch_ControllerReplaceBlocksConstruction
{
    public static void Postfix(Thing constructible, Thing t, ref bool __result)
    {
        if (!__result || t is Pawn)
        {
            return;
        }

        if (ULS_ControllerReplace.TryGetTargetFor(constructible, out _))
        {
            __result = false;
        }
    }
}
