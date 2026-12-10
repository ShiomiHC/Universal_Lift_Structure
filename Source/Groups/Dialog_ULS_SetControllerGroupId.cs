namespace Universal_Lift_Structure;

public class Dialog_ULS_SetControllerGroupId : Window
{
    private int groupId;
    private string groupIdBuffer;
    private bool focused;
    private readonly Action<int> onAccept;

    public override Vector2 InitialSize => new(420f, 200f);

    public Dialog_ULS_SetControllerGroupId(int initialGroupId, Action<int> onAccept)
    {
        forcePause = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = true;
        closeOnAccept = false;
        doCloseButton = false;
        doCloseX = true;

        groupId = initialGroupId < 1 ? 1 : initialGroupId;
        groupIdBuffer = groupId.ToString();
        this.onAccept = onAccept;
    }

    public override void DoWindowContents(Rect inRect)
    {
        Text.Font = GameFont.Small;

        bool acceptKey = false;
        if (Event.current.type == EventType.KeyDown &&
            (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter))
        {
            acceptKey = true;
            Event.current.Use();
        }

        float y = 0f;
        Rect descRect = new(0f, y, inRect.width, Text.LineHeight * 2f);
        Widgets.Label(descRect, "ULS_Dialog_SetGroupNumber_Intro".Translate());
        y = descRect.yMax + 10f;

        Rect rowRect = new(0f, y, inRect.width, Text.LineHeight);
        Rect labelRect = new(rowRect.x, rowRect.y, rowRect.width - 120f, rowRect.height);
        Rect fieldRect = new(rowRect.xMax - 120f, rowRect.y, 120f, rowRect.height);

        Widgets.Label(labelRect, "ULS_Dialog_SetGroupNumber_Field".Translate());

        GUI.SetNextControlName("ULS_GroupIdField");
        Widgets.TextFieldNumeric(fieldRect, ref groupId, ref groupIdBuffer, 1, ULS_ControllerGroupMapComponent.MaxGroupId);

        if (!focused)
        {
            focused = true;
            GUI.FocusControl("ULS_GroupIdField");
        }

        Rect buttonRect = new(15f, inRect.height - 35f - 10f, inRect.width - 30f, 35f);
        if (Widgets.ButtonText(buttonRect, "ULS_Dialog_SetGroupNumber_Accept".Translate()) || acceptKey)
        {
            onAccept?.Invoke(groupId);
            Find.WindowStack.TryRemove(this);
        }
    }
}
