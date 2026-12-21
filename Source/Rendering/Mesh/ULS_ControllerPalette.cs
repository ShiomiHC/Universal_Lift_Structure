namespace Universal_Lift_Structure;

internal static class ULS_ControllerPalette
{
    internal static readonly Color32 Outline = new Color32(12, 12, 12, 255);

    internal static readonly Color ManualLamp = new Color(240f / 255f, 240f / 255f, 232f / 255f);

    internal static readonly Color ManualLampIdle = new Color(160f / 255f, 160f / 255f, 155f / 255f);

    internal static readonly Color BandOff = new Color(70f / 255f, 72f / 255f, 74f / 255f);

    internal const float BandCoreLift = 40f / 255f;
    internal const float LampHighlightLift = 90f / 255f;

    internal const float TargetSaturationScale = 0.6f;
    internal const float TargetValueScale = 0.9f;
}
