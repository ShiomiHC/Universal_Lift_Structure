namespace Universal_Lift_Structure;

[HarmonyPatch]
public static class Patch_Legacy_BackCompatibility
{
    [HarmonyPatch(typeof(BackCompatibility), nameof(BackCompatibility.BackCompatibleDefName))]
    [HarmonyPostfix]
    public static void BackCompatibleDefName_Postfix(Type defType, ref string __result)
    {
        string current = ULS_LegacyNames.DefNameFor(defType, __result);
        if (current != null)
        {
            __result = current;
        }
    }

    [HarmonyPatch(typeof(BackCompatibility), nameof(BackCompatibility.GetBackCompatibleType))]
    [HarmonyPostfix]
    public static void GetBackCompatibleType_Postfix(string providedClassName, ref Type __result)
    {
        __result ??= ULS_LegacyNames.TypeFor(providedClassName);
    }

    [HarmonyPatch(typeof(BackCompatibility), nameof(BackCompatibility.GetBackCompatibleTypeDirect))]
    [HarmonyPostfix]
    public static void GetBackCompatibleTypeDirect_Postfix(string providedClassName, ref Type __result)
    {
        __result ??= ULS_LegacyNames.TypeFor(providedClassName);
    }

    [HarmonyPatch(typeof(BackCompatibility), nameof(BackCompatibility.BackCompatibleTerrainWithShortHash))]
    [HarmonyPostfix]
    public static void BackCompatibleTerrainWithShortHash_Postfix(ushort hash, ref TerrainDef __result)
    {
        __result ??= ULS_LegacyNames.TerrainFor(hash);
    }
}
