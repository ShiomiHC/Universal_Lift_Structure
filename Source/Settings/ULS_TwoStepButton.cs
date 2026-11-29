namespace Universal_Lift_Structure;

internal sealed class ULS_TwoStepButton
{
    private const float ArmSeconds = 3f;

    private static readonly Color DestructiveColor = new(1f, 0.3f, 0.35f);

    private float armedAt = -1f;

    internal bool Draw(Rect rect, string label, string confirmLabel, string tip)
    {
        bool armed = armedAt >= 0f && Time.realtimeSinceStartup - armedAt < ArmSeconds;
        if (!tip.NullOrEmpty())
        {
            TooltipHandler.TipRegion(rect, tip);
        }

        bool clicked;
        using (new TextBlock(armed ? DestructiveColor : GUI.color))
        {
            clicked = Widgets.ButtonText(rect, armed ? confirmLabel : label);
        }

        if (!clicked)
        {
            return false;
        }

        if (!armed)
        {
            armedAt = Time.realtimeSinceStartup;
            return false;
        }

        armedAt = -1f;
        return true;
    }
}
