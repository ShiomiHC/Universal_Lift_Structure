namespace Universal_Lift_Structure;

internal interface IULS_ListedContentsHost
{
    void CollectListedContents(List<Thing> outThings);
}

internal static class ULS_ListedContents
{
    [ULS_ScratchBuffer]
    private static readonly List<Thing> TmpThings = new();

    internal static void AppendEdificeFirst(List<ULS_LoweredRecord> records, List<Thing> outThings)
    {
        for (int i = 0; i < records.Count; i++)
        {
            if (records[i].thing is { } content && ULS_LoweredContents.IsEdificeThing(content))
            {
                outThings.Add(content);
            }
        }

        for (int i = 0; i < records.Count; i++)
        {
            if (records[i].thing is { } content && !ULS_LoweredContents.IsEdificeThing(content))
            {
                outThings.Add(content);
            }
        }
    }

    internal static string InspectSummary(IULS_ListedContentsHost host)
    {
        TmpThings.Clear();
        host.CollectListedContents(TmpThings);
        if (TmpThings.Count == 0)
        {
            return null;
        }

        string text = TmpThings[0].LabelCap;
        if (TmpThings.Count > 1)
        {
            text += " " + "Etc".Translate();
        }

        TmpThings.Clear();
        return text;
    }
}
