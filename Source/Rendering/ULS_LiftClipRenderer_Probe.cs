namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    [ULS_ScratchBuffer]
    private static List<(Mesh mesh, Matrix4x4 toWorld)> probeSink;

    private static void DrawLiftPart(Mesh mesh, Matrix4x4 matrix, Material material)
    {
        if (probeSink != null)
        {
            probeSink.Add((mesh, matrix));
            return;
        }

        ULS_MeshDraw.Draw(mesh, matrix, material);
    }

    private static void DrawLiftPartCompanion(Mesh mesh, Matrix4x4 matrix, Material material)
    {
        if (probeSink == null)
        {
            ULS_MeshDraw.Draw(mesh, matrix, material);
        }
    }

    internal static void DrawLiftPartsMerged(ULS_LiftPartBatch.Slot slot, Mesh mesh, Material material,
        Material companion, List<Matrix4x4> matrices, float sink, ULS_LiftPartBatch immediate)
    {
        if (probeSink != null)
        {
            foreach (Matrix4x4 matrix in matrices)
            {
                probeSink.Add((mesh, ULS_MeshDraw.Sunk(matrix, sink)));
            }

            return;
        }

        if (immediate != null)
        {
            immediate.Add(slot, mesh, material, companion, matrices, sink);
            return;
        }

        ULS_LiftPartBatch.Defer(slot, mesh, material, companion, matrices, sink);
    }

    internal static void BeginProbe(List<(Mesh mesh, Matrix4x4 toWorld)> outMeshes)
    {
        probeSink = outMeshes;
    }

    internal static void EndProbe()
    {
        probeSink = null;
    }

    internal static void BuildPartMeshesForProbe(Building lowered, Rot4 rot, IntVec3 rootCell, Map map,
        float visible01, List<(Mesh mesh, Matrix4x4 toWorld)> outMeshes)
    {
        outMeshes.Clear();
        if (lowered?.def == null)
        {
            return;
        }

        GetSinkGeometry(lowered, rot, out _, out float sinkPerHiddenUnit);
        ULS_ShaftBounds bounds = ULS_ShaftBounds.Standalone(map);
        float doorOpen01 = StandingDoorOpen01(lowered);
        IntVec2 platformSize = lowered.def.Size;
        float visible = Visible01ForStep(StepFor(visible01));

        probeSink = outMeshes;
        try
        {
            CollectPlatformParts(rootCell, rot, platformSize, bounds, platformPartsScratch);
            if (platformPartsScratch.Count > 0)
            {
                Vector3 center = GenThing.TrueCenter(rootCell, rot, platformSize, 0f);
                DrawKernelParts(platformPartsScratch, center,
                    ULS_ControllerFrame.WellBandAltitude + LiftPlatformLift, 0f, visible,
                    (1f - visible) * sinkPerHiddenUnit, rootCell, rot, platformSize, bounds, 0f, ULS_PlatformMotion.Flat);
            }

            DrawStructureBody(lowered, rot, rootCell, visible01, sinkPerHiddenUnit, doorOpen01, bounds, null,
                ULS_PlatformMotion.Flat, null);
            if (lowered is not Frame)
            {
                DrawLiftingContactShadow(lowered, rot, rootCell, visible01, sinkPerHiddenUnit, 1f, bounds,
                    ULS_PlatformMotion.Flat);
            }
        }
        finally
        {
            probeSink = null;
        }
    }
}
