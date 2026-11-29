namespace Universal_Lift_Structure;

internal readonly record struct ULS_GroupSinkCurve(float S, float AnchorVisible01, float AnchorDrop)
{
    private const float Lowered = ULS_LiftClipRenderer.LoweredLevel;

    internal static readonly ULS_GroupSinkCurve Undetermined = new(-1f, 1f, 0f);

    internal bool IsDetermined => S >= 0f;

    internal static ULS_GroupSinkCurve FromLowered(float s, float anchorVisible01, float anchorDrop)
    {
        return s >= 0f
            ? new ULS_GroupSinkCurve(s, Math.Clamp(anchorVisible01, Lowered, 1f), Math.Max(0f, anchorDrop))
            : Undetermined;
    }

    private bool Anchored => AnchorVisible01 > Lowered && AnchorVisible01 < 1f;

    internal float Drop(float visible01)
    {
        if (!Anchored)
        {
            return S * (1f - visible01);
        }

        if (visible01 >= AnchorVisible01)
        {
            return AnchorDrop * (1f - visible01) / (1f - AnchorVisible01);
        }

        return AnchorDrop + (S * (1f - Lowered) - AnchorDrop) * (AnchorVisible01 - visible01) /
            (AnchorVisible01 - Lowered);
    }

    internal float SteppedDrop(float visible01)
    {
        return Drop(ULS_LiftClipRenderer.Visible01ForStep(ULS_LiftClipRenderer.StepFor(visible01)));
    }

    internal float EquivalentPerHiddenUnit(float visible01)
    {
        if (!Anchored || visible01 >= 1f)
        {
            return S;
        }

        return Drop(visible01) / (1f - visible01);
    }

    internal float MaxSlope
    {
        get
        {
            if (!Anchored)
            {
                return S;
            }

            float upper = AnchorDrop / (1f - AnchorVisible01);
            float lower = (S * (1f - Lowered) - AnchorDrop) / (AnchorVisible01 - Lowered);
            return Math.Max(upper, lower);
        }
    }

    internal ULS_GroupSinkCurve Raised(float newS, float visible01)
    {
        if (!(newS > S))
        {
            return this;
        }

        if (!IsDetermined || visible01 >= 1f || visible01 <= Lowered)
        {
            return this with { S = newS };
        }

        return new ULS_GroupSinkCurve(newS, visible01, Drop(visible01));
    }
}
