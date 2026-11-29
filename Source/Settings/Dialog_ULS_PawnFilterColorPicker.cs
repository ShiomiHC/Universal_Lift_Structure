namespace Universal_Lift_Structure;

public sealed class Dialog_ULS_PawnFilterColorPicker : Dialog_ColorPickerBase
{
    private const float ColorValue = 0.9f;

    private static readonly List<Color> Palette = BuildPalette();

    private readonly ULS_PawnFilter filter;

    protected override Color DefaultColor => oldColor;

    protected override bool ShowDarklight => false;

    protected override List<Color> PickableColors => Palette;

    protected override float ForcedColorValue => ColorValue;

    protected override bool ShowColorTemperatureBar => false;

    public Dialog_ULS_PawnFilterColorPicker(ULS_PawnFilter filter)
        : base(Widgets.ColorComponents.None, Widgets.ColorComponents.None)
    {
        this.filter = filter;
        color = filter.color;
        oldColor = color;
    }

    protected override void SaveColor(Color picked)
    {
        ULS_PawnFilters.EnsureEditable(filter).color = picked;
        ULS_PawnFilters.NotifyChanged();
    }

    private static List<Color> BuildPalette()
    {
        List<Color> colors = new();
        float[] saturations = { 1f, 0.66f, 0.4f };
        for (int hue = 0; hue < 18; hue++)
        {
            foreach (float s in saturations)
            {
                colors.Add(Color.HSVToRGB(hue / 18f, s, ColorValue));
            }
        }

        return colors;
    }
}
