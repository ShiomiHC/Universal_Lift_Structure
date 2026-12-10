namespace Universal_Lift_Structure;

internal static class ULS_VanillaShadowGates
{
    internal static bool SunShadowLayerBuilt(Map map) => !map.info.disableSunShadows && !map.Biome.disableShadows;

    internal static bool SunShadowVisible(Map map) => DebugViewSettings.drawShadows && SunShadowLayerBuilt(map);

    internal static bool ShadowsVisible(Map map) => DebugViewSettings.drawShadows && !map.Biome.disableShadows;
}
