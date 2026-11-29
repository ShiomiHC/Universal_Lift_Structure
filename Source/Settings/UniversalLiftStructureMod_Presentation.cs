namespace Universal_Lift_Structure;

public partial class UniversalLiftStructureMod
{
    private void DrawPresentationGroup(Listing_Standard listing)
    {
        listing.CheckboxLabeled("ULS_Settings_Presentation_HideControllerWhenLowered".Translate(),
            ref Settings.hideControllerWhenLowered, "ULS_Settings_Presentation_HideControllerWhenLowered_Desc".Translate());

        DrawSectionTitle(listing, "ULS_Settings_Presentation_Section_LiftEffects".Translate());
        DrawAnimationCheckbox(listing);
        DrawIndentedCheckbox(listing, "ULS_Settings_Presentation_LiftDust", ref Settings.liftDust);
        DrawIndentedCheckbox(listing, "ULS_Settings_Presentation_LiftSound", ref Settings.liftSound);
    }

    private static void DrawAnimationCheckbox(Listing_Standard listing)
    {
        if (ULS_LiftPresentation.groupDrawPatched)
        {
            DrawIndentedCheckbox(listing, "ULS_Settings_Presentation_LiftAnimation", ref Settings.liftAnimation);
            return;
        }

        Rect rect = IndentedRow(listing);
        bool locked = false;
        GUI.color = Color.gray;
        Widgets.CheckboxLabeled(rect, "ULS_Settings_Presentation_LiftAnimation".Translate(), ref locked, disabled: true);
        GUI.color = Color.white;
        TooltipHandler.TipRegion(rect, "ULS_Settings_Presentation_LiftAnimation_Desc".Translate());
    }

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
