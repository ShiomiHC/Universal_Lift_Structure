namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(CompHoldingPlatformTarget), nameof(CompHoldingPlatformTarget.Escape))]
internal static class Patch_LoweredEntityEscape
{
    [HarmonyPrefix]
    private static bool Prefix(CompHoldingPlatformTarget __instance)
    {
        return __instance.HeldPlatform is not { } platform || !ULS_LoweredThreats.TransferFromPlatform(platform);
    }
}
