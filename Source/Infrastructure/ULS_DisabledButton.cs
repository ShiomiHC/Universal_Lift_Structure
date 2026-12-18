using Verse.Sound;

namespace Universal_Lift_Structure;

internal static class ULS_DisabledButton
{
    internal static void Text(Rect rect, string label)
    {
        using (new TextBlock(Color.gray))
        {
            Widgets.ButtonText(rect, label, doMouseoverSound: false, active: false);
        }

        RejectClick(rect);
    }

    internal static void RejectClick(Rect rect)
    {
        if (Widgets.ButtonInvisible(rect, doMouseoverSound: false))
        {
            SoundDefOf.ClickReject.PlayOneShotOnCamera();
        }
    }
}
