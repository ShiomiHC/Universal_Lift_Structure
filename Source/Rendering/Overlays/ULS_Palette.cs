namespace Universal_Lift_Structure;

internal static class ULS_Palette
{
    internal static readonly Color GroupOutline = Color.white;
    internal static readonly Color CellMarkShadow = new Color(0f, 0f, 0f, 0.5f);
    internal static readonly Color DisabledLabel = new Color(0.55f, 0.55f, 0.55f);

    internal static readonly Color LandingConflict = new Color(0.95f, 0.25f, 0.2f);
    internal static readonly Color PowerOff = new Color(1f, 0.9f, 0.1f);
    internal static readonly Color WaterUnsupported = new Color(0.2f, 0.55f, 0.95f);
    internal static readonly Color ExternalCellCheck = new Color(0.95f, 0.6f, 0.15f);
    internal static readonly Color OverhangUncovered = new Color(0.95f, 0.35f, 0.75f);

    internal static readonly Color LoweredState = new Color(1f, 0.62f, 0.25f);

    internal static readonly Color LinkedRangeControllers = new Color(0.62f, 0.45f, 1f);
    internal static readonly Color LinkedRangeObjects = LoweredState;

    internal static readonly Color PowerRange = PowerOff;
}
