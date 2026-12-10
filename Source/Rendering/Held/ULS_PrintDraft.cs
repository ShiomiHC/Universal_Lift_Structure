namespace Universal_Lift_Structure;

internal static class ULS_PrintDraft
{
    [ULS_ScratchBuffer]
    private static SectionLayer_ThingsGeneral printing;

    private static readonly Action<SectionLayer_ThingsGeneral, Thing> TakePrintFrom =
        ULS_VisualBinding.Delegate<Action<SectionLayer_ThingsGeneral, Thing>>(
            AccessTools.Method(typeof(SectionLayer_ThingsGeneral), "TakePrintFrom"),
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_PrintDraft_TakePrintFromMissing",
                ULS_LogLocate.VanillaMember("SectionLayer_ThingsGeneral.TakePrintFrom")));

    internal static void PrintInto(SectionLayer_ThingsGeneral layer, Thing thing)
    {
        for (int i = 0; i < layer.subMeshes.Count; i++)
        {
            LayerSubMesh sub = layer.subMeshes[i];
            if (sub.verts.Count > 0 || sub.tris.Count > 0)
            {
                sub.Clear(MeshParts.All);
            }
        }

        SectionLayer_ThingsGeneral was = printing;
        printing = layer;
        try
        {
            TakePrintFrom?.Invoke(layer, thing);
        }
        finally
        {
            printing = was;
        }
    }

    internal static bool IsPrinting(SectionLayer_ThingsGeneral layer) => printing != null && printing == layer;
}
