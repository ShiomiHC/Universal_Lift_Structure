namespace Universal_Lift_Structure;

public class ITab_ULS_LoweredContents : ITab_ContentsBase
{
    private readonly List<Thing> listed = new();

    public ITab_ULS_LoweredContents()
    {
        labelKey = "TabCasketContents";
        containedItemsKey = "ContainedItems";
        canRemoveThings = false;
    }

    public override IList<Thing> container
    {
        get
        {
            listed.Clear();
            (SelThing as IULS_ListedContentsHost)?.CollectListedContents(listed);
            return listed;
        }
    }

    public override bool IsVisible => SelThing is IULS_ListedContentsHost;

    protected override void DoItemsLists(Rect inRect, ref float curY)
    {
        Widgets.BeginGroup(inRect);
        Widgets.ListSeparator(ref curY, inRect.width, containedItemsKey.Translate());
        IList<Thing> things = container;
        for (int i = 0; i < things.Count; i++)
        {
            DoReadOnlyRow(things[i], inRect.width, ref curY);
        }

        if (things.Count == 0)
        {
            Widgets.NoneLabel(ref curY, inRect.width);
        }

        Widgets.EndGroup();
        listed.Clear();
    }

    private static void DoReadOnlyRow(Thing thing, float width, ref float curY)
    {
        Rect rect = new Rect(0f, curY, width, ThingRowHeight);
        Widgets.InfoCardButton(rect.width - 24f, curY, thing);
        rect.width -= 24f;
        if (Mouse.IsOver(rect))
        {
            GUI.color = ThingHighlightColor;
            GUI.DrawTexture(rect, TexUI.HighlightTex);
            TargetHighlighter.Highlight(thing);
        }

        if (thing.def.DrawMatSingle != null && thing.def.DrawMatSingle.mainTexture != null)
        {
            Widgets.ThingIcon(new Rect(4f, curY, ThingIconSize, ThingIconSize), thing);
        }

        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = ThingLabelColor;
        Rect labelRect = new Rect(ThingLeftX, curY, rect.width - ThingLeftX, rect.height);
        string label = thing.LabelCap;
        Text.WordWrap = false;
        Widgets.Label(labelRect, label.StripTags().Truncate(labelRect.width));
        Text.WordWrap = true;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
        TooltipHandler.TipRegion(rect, label);
        curY += ThingRowHeight;
    }
}
