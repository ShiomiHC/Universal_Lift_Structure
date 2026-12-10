namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Building_HoldingPlatform), nameof(Building_HoldingPlatform.EjectContents))]
internal static class Patch_LoweredPlatformEject
{
    private static readonly AccessTools.FieldRef<Building_HoldingPlatform, List<Building_HoldingPlatform.Chain>> ChainsField =
        AccessTools.FieldRefAccess<Building_HoldingPlatform, List<Building_HoldingPlatform.Chain>>("chains");

    private static readonly AccessTools.FieldRef<Building_HoldingPlatform, List<Building_HoldingPlatform.Chain>> DefaultPointMappingField =
        AccessTools.FieldRefAccess<Building_HoldingPlatform, List<Building_HoldingPlatform.Chain>>("defaultPointMapping");

    private static bool Prefix(Building_HoldingPlatform __instance)
    {
        if (!ULS_LoweredThreats.TransferFromPlatform(__instance))
        {
            return true;
        }

        DefaultPointMappingField(__instance) = null;
        ChainsField(__instance) = null;
        return false;
    }
}

[HarmonyPatch(typeof(CompNociosphere), nameof(CompNociosphere.OnActivityActivated))]
internal static class Patch_LoweredNociosphereActivated
{
    private static void Prefix(CompNociosphere __instance)
    {
        if (__instance.parent is Pawn { ParentHolder: Building_HoldingPlatform platform })
        {
            ULS_LoweredThreats.TransferFromPlatform(platform);
        }
    }
}

[HarmonyPatch(typeof(NociosphereUtility), nameof(NociosphereUtility.SkipTo))]
internal static class Patch_LoweredNociosphereSkip
{
    private static bool Prefix(Pawn pawn) =>
        pawn.ParentHolder is not Building_HoldingPlatform platform || !ULS_LoweredThreats.TransferFromPlatform(platform);
}
