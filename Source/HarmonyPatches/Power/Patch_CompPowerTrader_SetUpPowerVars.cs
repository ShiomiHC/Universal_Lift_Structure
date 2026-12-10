namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(CompPowerTrader), nameof(CompPowerTrader.SetUpPowerVars))]
internal static class Patch_CompPowerTrader_SetUpPowerVars
{
    private static void Postfix(CompPowerTrader __instance)
    {
        __instance.parent.GetComp<Comp_ULS_LiftDrive>()?.ApplyOutput();
    }
}
