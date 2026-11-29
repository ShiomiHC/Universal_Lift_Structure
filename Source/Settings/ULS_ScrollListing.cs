namespace Universal_Lift_Structure;

internal sealed class ULS_ScrollListing
{
    private Vector2 scrollPosition;
    private float contentHeight;
    private Listing_Standard listing;

    internal static float ContentWidth(float outWidth) => outWidth - GenUI.ScrollBarWidth;

    internal Listing_Standard Begin(Rect outRect)
    {
        Rect viewRect = new(0f, 0f, ContentWidth(outRect.width), Math.Max(contentHeight, outRect.height));
        Widgets.BeginScrollView(outRect, ref scrollPosition, viewRect);
        listing = new Listing_Standard { maxOneColumn = true };
        listing.Begin(viewRect);
        return listing;
    }

    internal void End()
    {
        contentHeight = listing.CurHeight;
        listing.End();
        Widgets.EndScrollView();
    }

    internal void ResetScroll()
    {
        scrollPosition = Vector2.zero;
    }
}
