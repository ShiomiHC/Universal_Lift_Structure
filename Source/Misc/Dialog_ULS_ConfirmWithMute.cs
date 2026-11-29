namespace Universal_Lift_Structure;

public class Dialog_ULS_ConfirmWithMute : Window
{
    public TaggedString text;

    internal bool muteChecked;

    private readonly Action onConfirm;
    private readonly Action onMute;

    public override Vector2 InitialSize => new(460f, 240f);

    public Dialog_ULS_ConfirmWithMute(TaggedString text, Action onConfirm, Action onMute)
    {
        this.text = text;
        this.onConfirm = onConfirm;
        this.onMute = onMute;
        forcePause = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = false;
        closeOnAccept = false;
        doCloseButton = false;
        doCloseX = true;
    }

    internal void Confirm()
    {
        if (muteChecked)
        {
            onMute?.Invoke();
        }

        onConfirm?.Invoke();
        Close();
    }

    internal void Cancel()
    {
        Close();
    }

    public override void DoWindowContents(Rect inRect)
    {
        Text.Font = GameFont.Small;
        float buttonHeight = 35f;
        float checkHeight = Text.LineHeight;

        Rect textRect = new(0f, 0f, inRect.width, inRect.height - buttonHeight - checkHeight - 20f);
        Widgets.Label(textRect, text);

        Rect checkRect = new(0f, textRect.yMax + 5f, inRect.width, checkHeight);
        Widgets.CheckboxLabeled(checkRect, "ULS_Dialog_Confirm_DontShowAgain".Translate(), ref muteChecked);

        float buttonWidth = inRect.width / 2f - 5f;
        Rect cancelRect = new(0f, inRect.height - buttonHeight, buttonWidth, buttonHeight);
        Rect confirmRect = new(inRect.width - buttonWidth, inRect.height - buttonHeight, buttonWidth, buttonHeight);
        if (Widgets.ButtonText(confirmRect, "Confirm".Translate()))
        {
            Confirm();
        }

        if (Widgets.ButtonText(cancelRect, "GoBack".Translate()))
        {
            Cancel();
        }
    }
}
