namespace Universal_Lift_Structure;

[StaticConstructorOnStartup]
internal static class ULS_TargetColors
{
    private const float SaturationScale = 0.6f;
    private const float ValueScale = 0.9f;

    internal static readonly Color Friendly = Tone(ColoredText.FactionColor_Ally);
    internal static readonly Color Neutral = Tone(ColoredText.FactionColor_Neutral);
    internal static readonly Color Hostile = Tone(ColoredText.FactionColor_Hostile);

    internal static readonly Color PlayerFaction = Tone(Color.HSVToRGB(0.47f, 1f, 1f));

    internal static readonly Color Any = new(0.85f, 0.85f, 0.83f);

    private static Color[] slotColors = Array.Empty<Color>();

    internal static int SlotOf(Color color)
    {
        for (int i = 0; i < slotColors.Length; i++)
        {
            if (slotColors[i] == color)
            {
                return i;
            }
        }

        Array.Resize(ref slotColors, slotColors.Length + 1);
        slotColors[^1] = color;
        return slotColors.Length - 1;
    }

    internal static Color ColorOfSlot(int slot) => slotColors[slot];

    internal static Color Tone(Color color)
    {
        Color.RGBToHSV(color, out float h, out float s, out float v);
        return Color.HSVToRGB(h, s * SaturationScale, v * ValueScale);
    }
}
