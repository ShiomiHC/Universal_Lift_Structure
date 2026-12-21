namespace Universal_Lift_Structure;

public partial class UniversalLiftStructureMod
{
    private void DrawPresentationGroup(Listing_Standard listing)
    {
        listing.CheckboxLabeled("ULS_Settings_Presentation_HideControllerWhenLowered".Translate(),
            ref Settings.hideControllerWhenLowered, "ULS_Settings_Presentation_HideControllerWhenLowered_Desc".Translate());

        DrawSectionTitle(listing, "ULS_Settings_Presentation_Section_LiftEffects".Translate());
        DrawAnimationRadios(listing);
        DrawIndentedCheckbox(listing, "ULS_Settings_Presentation_LiftDust", ref Settings.liftDust);
        DrawIndentedCheckbox(listing, "ULS_Settings_Presentation_LiftSound", ref Settings.liftSound);
    }

    private static void DrawAnimationRadios(Listing_Standard listing)
    {
        bool patched = ULS_LiftPresentation.groupDrawPatched;
        bool full = patched && Settings.liftAnimation;
        bool off = !full && Settings.hideLiftIndicator;
        Rect row = IndentedRow(listing);
        using (new TextBlock(TextAnchor.MiddleLeft))
        {
            Widgets.Label(row, "ULS_Settings_Presentation_LiftAnimation".Translate());
        }

        DrawAnimationRadio(ref row, "ULS_Settings_Presentation_LiftAnimation_Off",
            "ULS_Settings_Presentation_LiftAnimation_Off_Desc", off, animate: false, hideIndicator: true);
        DrawAnimationRadio(ref row, "ULS_Settings_Presentation_LiftAnimation_Simplified",
            "ULS_Settings_Presentation_LiftAnimation_Simplified_Desc", !full && !off, animate: false, hideIndicator: false);
        DrawAnimationRadio(ref row, "ULS_Settings_Presentation_LiftAnimation_Full",
            patched ? "ULS_Settings_Presentation_LiftAnimation_Full_Desc" : "ULS_Settings_Presentation_LiftAnimation_Desc",
            full, animate: true, hideIndicator: false, disabled: !patched);
    }

    private static void DrawAnimationRadio(ref Rect row, string key, string tipKey, bool active, bool animate,
        bool hideIndicator, bool disabled = false)
    {
        string label = key.Translate();
        Rect rect = row.RightPartPixels(Text.CalcSize(label).x + RadioLabelGap + Widgets.RadioButtonSize);
        row.xMax = rect.xMin - RadioSpacing;
        TooltipHandler.TipRegion(rect, tipKey.Translate());
        if (Widgets.RadioButtonLabeled(rect, label, active, disabled) && !disabled)
        {
            Settings.liftAnimation = animate;
            Settings.hideLiftIndicator = hideIndicator;
        }
    }

    private const float RadioLabelGap = 8f;
    private const float RadioSpacing = 28f;

    private static void DrawIndentedCheckbox(Listing_Standard listing, string key, ref bool value)
    {
        Widgets.CheckboxLabeled(IndentedRow(listing), key.Translate(), ref value);
    }

    private static void DrawIndentedCheckbox(Listing_Standard listing, string key, ref bool value, string tipKey)
    {
        Rect rect = IndentedRow(listing);
        Widgets.CheckboxLabeled(rect, key.Translate(), ref value);
        TooltipHandler.TipRegion(rect, tipKey.Translate());
    }

    internal const float SectionIndent = 24f;

    internal static void DrawSectionTitle(Listing_Standard listing, string label)
    {
        if (listing.CurHeight > 0f)
        {
            listing.GapLine();
        }

        listing.Label("<b>" + label + "</b>");
    }

    internal static Rect IndentedRow(Listing_Standard listing)
    {
        Rect rect = listing.GetRect(Widgets.CheckboxSize);
        rect.xMin += SectionIndent;
        listing.Gap(listing.verticalSpacing);
        return rect;
    }
}
