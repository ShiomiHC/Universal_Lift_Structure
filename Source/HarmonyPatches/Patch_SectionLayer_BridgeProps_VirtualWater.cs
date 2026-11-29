namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(SectionLayer_BridgeProps), "ShouldDrawPropsBelow")]
public static class Patch_SectionLayer_BridgeProps_VirtualWater
{
    [HarmonyPostfix]
    public static void Postfix(IntVec3 c, Section ___section, ref bool __result)
    {
        if (__result || ___section.map.terrainGrid.FoundationAt(c) is not { bridge: true })
        {
            return;
        }

        __result = ULS_ControllerFrame.IsSinkingPillarAt(___section.map, c + IntVec3.South, askerGroupId: 0) ||
                   ULS_DeckTerrainRender.PresentedOpenWaterAt(___section.map, c + IntVec3.South);
    }
}
