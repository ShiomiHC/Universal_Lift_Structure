namespace Universal_Lift_Structure;

public sealed class Dialog_ULS_ManagePawnFilters : Window
{
    private readonly ULS_PawnFilterManagerPanel panel;

    public override Vector2 InitialSize => new(700f, 700f);

    public Dialog_ULS_ManagePawnFilters(ULS_PawnFilter selected)
    {
        panel = new ULS_PawnFilterManagerPanel(selected);
        forcePause = true;
        doCloseX = true;
        doCloseButton = true;
        closeOnClickedOutside = true;
        absorbInputAroundWindow = true;
    }

    public override void PreClose()
    {
        base.PreClose();
        LoadedModManager.GetMod<UniversalLiftStructureMod>().WriteSettings();
    }

    public override void DoWindowContents(Rect inRect)
    {
        Rect titleRect = new(inRect.x, inRect.y, inRect.width, 32f);
        using (new TextBlock(GameFont.Medium))
        {
            Widgets.Label(titleRect, "ULS_Settings_Tab_PawnFilters".Translate());
        }

        panel.Draw(new Rect(inRect.x, titleRect.yMax + 8f, inRect.width,
            inRect.height - titleRect.height - 8f - CloseButSize.y - 10f));
    }
}
