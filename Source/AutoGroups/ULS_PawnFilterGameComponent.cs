namespace Universal_Lift_Structure;

public sealed partial class ULS_PawnFilterGameComponent : GameComponent
{
    private List<ULS_PawnFilter> pawnFilterCopies = new();

    public ULS_PawnFilterGameComponent(Game game)
    {
    }

    public static ULS_PawnFilterGameComponent Current =>
        Verse.Current.Game?.GetComponent<ULS_PawnFilterGameComponent>();

    internal ULS_PawnFilter TryGetCopy(string uid)
    {
        foreach (ULS_PawnFilter copy in pawnFilterCopies)
        {
            if (copy.uid == uid)
            {
                return copy;
            }
        }

        return null;
    }

    internal IEnumerable<ULS_PawnFilter> Orphans => pawnFilterCopies.Where(c => !ULS_PawnFilters.IsInLibrary(c.uid));

    internal void RemoveCopy(string uid)
    {
        pawnFilterCopies.RemoveAll(c => c.uid == uid);
    }

    internal void PutCopy(ULS_PawnFilter copy)
    {
        RemoveCopy(copy.uid);
        pawnFilterCopies.Add(copy);
    }

    public override void ExposeData()
    {
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            RefreshCopies();
        }

        Scribe_Collections.Look(ref pawnFilterCopies, "pawnFilterCopies", LookMode.Deep);
        ExposeLegacyPowerNotice();
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            pawnFilterCopies ??= new();
            int removed = pawnFilterCopies.RemoveAll(c => c == null || c.uid.NullOrEmpty());
            if (removed > 0)
            {
                ULS_LogText.Report("ULS_Log_Error_Save_PawnFilter_CopyMissingUid", removed);
            }
        }
    }

    private void RefreshCopies()
    {
        HashSet<string> uids = new();
        foreach (Map map in Find.Maps)
        {
            map.GetComponent<ULS_AutoGroupMapComponent>()?.Config.CollectExplicitPawnFilterUids(uids);
        }

        ULS_AutoGroupTransferCrate.Crate?.CollectPawnFilterUids(uids);

        List<ULS_PawnFilter> next = new();
        foreach (string uid in uids)
        {
            ULS_PawnFilter source = ULS_PawnFilters.Resolve(uid);
            if (source == null)
            {
                ULS_LogText.Report("ULS_Log_Error_Save_PawnFilter_MissingWhenSaving", uid);
                continue;
            }

            if (!source.IsPreset)
            {
                next.Add(source.CloneWithUid());
            }
        }

        pawnFilterCopies = next;
    }
}
