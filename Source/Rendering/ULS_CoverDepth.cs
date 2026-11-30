namespace Universal_Lift_Structure;

internal static class ULS_CoverDepth
{
    private static float Anchor => ULS_ControllerFrame.WellBandAltitude + ULS_LiftClipRenderer.LiftingShadowLift;

    private static float SourceTop => AltitudeLayer.MetaOverlays.AltitudeFor() + Altitudes.AltInc * 10f;

    private const float CeilingGap = 0.002f;

    private static bool active;
    private static float scale;
    private static float bottom;

    internal static bool Active => active;

    internal static float Bottom => bottom;

    internal static void Begin(float coverBottom)
    {
        if (active)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_CoverDepth_WindowReentry"));
        }

        float anchor = Anchor;
        scale = (coverBottom - CeilingGap - anchor) / (SourceTop - anchor);
        bottom = coverBottom;
        active = true;
    }

    internal static void End()
    {
        active = false;
    }

    internal static float Remap(float y)
    {
        float anchor = Anchor;
        return anchor + (y - anchor) * scale;
    }

    internal static void Apply(ref Matrix4x4 matrix)
    {
        if (!active)
        {
            return;
        }

        matrix.m10 *= scale;
        matrix.m11 *= scale;
        matrix.m12 *= scale;
        matrix.m13 = Remap(matrix.m13);
    }
}
