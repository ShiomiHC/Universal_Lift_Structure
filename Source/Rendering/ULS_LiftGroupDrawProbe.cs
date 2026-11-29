namespace Universal_Lift_Structure;

internal static class ULS_LiftGroupDrawProbe
{
    internal static void BuildGroupMeshesForProbe(Map map, int groupId,
        List<(Mesh mesh, Matrix4x4 toWorld)> outMeshes)
    {
        BuildGroupMeshesForProbe(map, groupId, map == null ? default : CellRect.WholeMap(map), null, outMeshes);
    }

    internal static void BuildGroupMeshesForProbe(Map map, int groupId, CellRect viewRect,
        List<(Mesh mesh, Matrix4x4 toWorld)> outMeshes)
    {
        BuildGroupMeshesForProbe(map, groupId, viewRect, null, outMeshes);
    }

    internal static void BuildGroupMeshesForProbeAtVisible(Map map, int groupId, float visible01,
        List<(Mesh mesh, Matrix4x4 toWorld)> outMeshes)
    {
        BuildGroupMeshesForProbe(map, groupId, map == null ? default : CellRect.WholeMap(map), visible01,
            outMeshes);
    }

    private static void BuildGroupMeshesForProbe(Map map, int groupId, CellRect viewRect, float? visibleOverride,
        List<(Mesh mesh, Matrix4x4 toWorld)> outMeshes)
    {
        outMeshes.Clear();
        if (map == null || groupId <= 0 ||
            !ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            return;
        }

        ULS_GroupLiftRun run = groupComp.TryGetLiftRun(groupId);
        if (run == null)
        {
            return;
        }

        ULS_GroupDrawContext context = ULS_GroupDrawContext.For(map, run, visibleOverride);
        ULS_LiftClipRenderer.BeginProbe(outMeshes);
        try
        {
            ULS_GroupLiftDraw.Draw(context, viewRect);
        }
        finally
        {
            ULS_LiftClipRenderer.EndProbe();
        }
    }
}
