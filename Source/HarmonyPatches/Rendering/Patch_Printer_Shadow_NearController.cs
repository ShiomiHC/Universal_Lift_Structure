namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Printer_Shadow), nameof(Printer_Shadow.PrintShadow),
    new[] { typeof(SectionLayer), typeof(Vector3), typeof(Vector3), typeof(Rot4) })]
internal static class Patch_Printer_Shadow_NearController
{
    private static readonly AccessTools.FieldRef<SectionLayer, Section> SectionRef =
        ULS_VisualBinding.FieldRef<SectionLayer, Section>("section",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_SoftShadow_NearControllerSectionMissing",
                ULS_LogLocate.VanillaMember("SectionLayer.section")));

    private static void Prefix(SectionLayer layer, out int __state)
    {
        __state = layer.GetSubMesh(MatBases.SunShadowFade).verts.Count;
    }

    private static void Postfix(SectionLayer layer, int __state)
    {
        LayerSubMesh subMesh = layer.GetSubMesh(MatBases.SunShadowFade);
        if (SectionRef == null || subMesh.verts.Count == __state)
        {
            return;
        }

        Map map = SectionRef(layer)?.map;
        ULS_ControllerGroupMapComponent groupComp = map?.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null || groupComp.GetAllControllers().Count == 0 ||
            !ReachesController(map, groupComp, subMesh, __state))
        {
            return;
        }

        float y = ULS_ControllerFrame.SoftShadowAltitude + ULS_MapDrawing.RestLiftFor(map);
        for (int i = __state; i < subMesh.verts.Count; i++)
        {
            Vector3 vertex = subMesh.verts[i];
            subMesh.verts[i] = new Vector3(vertex.x, y, vertex.z);
        }
    }

    private static bool ReachesController(Map map, ULS_ControllerGroupMapComponent groupComp, LayerSubMesh subMesh,
        int from)
    {
        float minX = float.PositiveInfinity;
        float maxX = float.NegativeInfinity;
        float minZ = float.PositiveInfinity;
        float maxZ = float.NegativeInfinity;
        byte maxAlpha = 0;
        for (int i = from; i < subMesh.verts.Count; i++)
        {
            Vector3 vertex = subMesh.verts[i];
            minX = Math.Min(minX, vertex.x);
            maxX = Math.Max(maxX, vertex.x);
            minZ = Math.Min(minZ, vertex.z);
            maxZ = Math.Max(maxZ, vertex.z);
            maxAlpha = Math.Max(maxAlpha, subMesh.colors[i].a);
        }

        float stretch = maxAlpha / 255f;
        minX -= ULS_SoftShadowReach.CastMaxX * stretch;
        maxX += ULS_SoftShadowReach.CastMaxX * stretch;
        minZ -= ULS_SoftShadowReach.CastMaxSouth * stretch;

        CellRect rect = CellRect.FromLimits((int)MathF.Floor(minX), (int)MathF.Floor(minZ),
            (int)MathF.Ceiling(maxX) - 1, (int)MathF.Ceiling(maxZ) - 1).ClipInsideMap(map);
        foreach (IntVec3 cell in rect)
        {
            if (groupComp.HasControllerAt(cell))
            {
                return true;
            }
        }

        return false;
    }
}
