namespace Universal_Lift_Structure;

[ULS_PresentationPatch]
[HarmonyPatch(typeof(SectionLayer_Terrain), nameof(SectionLayer_Terrain.Regenerate))]
internal static class Patch_DeckTerrainRender
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        System.Reflection.MethodInfo terrainAt =
            AccessTools.Method(typeof(TerrainGrid), nameof(TerrainGrid.TerrainAt), new[] { typeof(IntVec3) });
        System.Reflection.MethodInfo colorAt =
            AccessTools.Method(typeof(TerrainGrid), nameof(TerrainGrid.ColorAt), new[] { typeof(IntVec3) });
        System.Reflection.MethodInfo foundationAt =
            AccessTools.Method(typeof(TerrainGrid), nameof(TerrainGrid.FoundationAt), new[] { typeof(IntVec3) });
        System.Reflection.MethodInfo renderTerrainAt =
            AccessTools.Method(typeof(ULS_DeckTerrainRender), nameof(ULS_DeckTerrainRender.RenderTerrainAt));
        System.Reflection.MethodInfo renderColorAt =
            AccessTools.Method(typeof(ULS_DeckTerrainRender), nameof(ULS_DeckTerrainRender.RenderColorAt));
        System.Reflection.MethodInfo neighborTerrainAt =
            AccessTools.Method(typeof(ULS_DeckTerrainRender), nameof(ULS_DeckTerrainRender.RenderNeighborTerrainAt));
        System.Reflection.MethodInfo neighborColorAt =
            AccessTools.Method(typeof(ULS_DeckTerrainRender), nameof(ULS_DeckTerrainRender.RenderNeighborColorAt));
        System.Reflection.MethodInfo renderFoundationAt =
            AccessTools.Method(typeof(ULS_DeckTerrainRender), nameof(ULS_DeckTerrainRender.RenderFoundationAt));
        System.Reflection.MethodInfo layerMap = AccessTools.PropertyGetter(typeof(MapDrawLayer), "Map");

        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);

        if (layerMap == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_DeckTerrainRender_LayerMapMissing", ULS_LogLocate.VanillaMember("MapDrawLayer.Map"));
            return codes;
        }

        int itemLocal = -1;
        for (int i = 1; i < codes.Count && itemLocal < 0; i++)
        {
            if (codes[i].Calls(terrainAt) && codes[i - 1].IsLdloc())
            {
                itemLocal = codes[i - 1].LocalIndex();
            }
        }

        if (itemLocal < 0)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_DeckTerrainRender_NoCellTerrainAt", ULS_LogLocate.VanillaSite("SectionLayer_Terrain.Regenerate", ULS_LogText.Fragment("ULS_Log_Frag_DeckTerrainRender_NoCellTerrainAtSite")));
            return codes;
        }

        int neighborReplaced = 0;
        int foundationReplaced = 0;
        List<CodeInstruction> output = new List<CodeInstruction>(codes.Count + 32);
        output.Add(codes[0]);
        for (int i = 1; i < codes.Count; i++)
        {
            CodeInstruction code = codes[i];
            System.Reflection.MethodInfo reader = null;
            if (code.Calls(foundationAt))
            {
                reader = renderFoundationAt;
                foundationReplaced++;
            }
            else if ((code.Calls(terrainAt) || code.Calls(colorAt)) && codes[i - 1].IsLdloc())
            {
                bool isItem = codes[i - 1].LocalIndex() == itemLocal;
                bool isTerrain = code.Calls(terrainAt);
                reader = isItem
                    ? isTerrain ? renderTerrainAt : renderColorAt
                    : isTerrain ? neighborTerrainAt : neighborColorAt;
                if (!isItem)
                {
                    neighborReplaced++;
                }
            }

            if (reader != null)
            {
                output.Add(new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_0));
                output.Add(new CodeInstruction(System.Reflection.Emit.OpCodes.Call, layerMap));
                code.opcode = System.Reflection.Emit.OpCodes.Call;
                code.operand = reader;
            }

            output.Add(code);
        }

        if (neighborReplaced == 0 || foundationReplaced == 0)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_DeckTerrainRender_NoNeighborReads", ULS_LogLocate.VanillaSite("SectionLayer_Terrain.Regenerate", ULS_LogText.Fragment("ULS_Log_Frag_DeckTerrainRender_NoNeighborReadsSite")));
        }

        return output;
    }
}
