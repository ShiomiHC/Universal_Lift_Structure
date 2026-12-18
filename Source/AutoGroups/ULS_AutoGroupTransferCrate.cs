namespace Universal_Lift_Structure;

public sealed class ULS_AutoGroupTransferCrate : GameComponent
{
    private List<int> rowKeys;

    private List<ULS_TransferCrateRow> rowValues;

    private Dictionary<int, ULS_TransferCrateRow> rowsByMemberThingId = new();

    private List<int> runRowKeys;

    private List<ULS_TransferCrateRunRow> runRowValues;

    private Dictionary<int, ULS_TransferCrateRunRow> runRowsByMemberThingId = new();

    public ULS_AutoGroupTransferCrate(Game game)
    {
    }

    public static ULS_AutoGroupTransferCrate Crate =>
        Current.Game?.components.OfType<ULS_AutoGroupTransferCrate>().FirstOrDefault();

    internal void Put(int memberThingId, ULS_TransferCrateRow row)
    {
        rowsByMemberThingId ??= new Dictionary<int, ULS_TransferCrateRow>();
        rowsByMemberThingId[memberThingId] = row;
    }

    internal void CollectPawnFilterUids(HashSet<string> into)
    {
        if (rowsByMemberThingId == null)
        {
            return;
        }

        foreach (ULS_TransferCrateRow row in rowsByMemberThingId.Values)
        {
            if (row.pawnFilterUid != null)
            {
                into.Add(row.pawnFilterUid);
            }
        }
    }

    internal void ForgetPawnFilter(string uid)
    {
        if (rowsByMemberThingId == null)
        {
            return;
        }

        foreach (ULS_TransferCrateRow row in rowsByMemberThingId.Values)
        {
            if (row.pawnFilterUid == uid)
            {
                row.pawnFilterUid = null;
            }
        }
    }

    internal bool Consume(int memberThingId, out ULS_TransferCrateRow row)
    {
        row = null;
        if (rowsByMemberThingId == null ||
            !rowsByMemberThingId.TryGetValue(memberThingId, out row))
        {
            return false;
        }

        rowsByMemberThingId.Remove(memberThingId);
        return true;
    }

    internal void PutRun(int memberThingId, ULS_LiftRunProgress progress, Building structure,
        ULS_LiftStructureRecord structureRecord)
    {
        runRowsByMemberThingId ??= new Dictionary<int, ULS_TransferCrateRunRow>();
        runRowsByMemberThingId[memberThingId] = new ULS_TransferCrateRunRow
        {
            progress = progress,
            structure = structure,
            structureRecord = structureRecord,
        };
    }

    internal bool ConsumeRun(int memberThingId, out ULS_TransferCrateRunRow row)
    {
        row = null;
        if (runRowsByMemberThingId == null || !runRowsByMemberThingId.Remove(memberThingId, out row))
        {
            return false;
        }

        return true;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref rowsByMemberThingId, "rowsByMemberThingId",
            LookMode.Value, LookMode.Deep, ref rowKeys, ref rowValues);
        Scribe_Collections.Look(ref runRowsByMemberThingId, "runRowsByMemberThingId",
            LookMode.Value, LookMode.Deep, ref runRowKeys, ref runRowValues);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            rowsByMemberThingId ??= new Dictionary<int, ULS_TransferCrateRow>();
            runRowsByMemberThingId ??= new Dictionary<int, ULS_TransferCrateRunRow>();
        }
    }
}

internal sealed class ULS_TransferCrateRunRow : IExposable
{
    public ULS_LiftRunProgress progress = new ULS_LiftRunProgress();

    public Building structure;

    public ULS_LiftStructureRecord structureRecord;

    public void ExposeData()
    {
        progress.ExposeFields();
        Scribe_References.Look(ref structure, "structure");
        Scribe_Deep.Look(ref structureRecord, "structureRecord");
    }
}

public sealed class ULS_TransferCrateRow : IExposable
{
    public ULS_PassageGroupKind mode = ULS_PassageGroupKind.Door;

    public string pawnFilterUid;

    public bool disabled;
    internal ULS_TrayOrder trayOrder;
    internal ULS_TrayNames trayNames;

    public ULS_TransferCrateRow()
    {
    }

    public ULS_TransferCrateRow(ULS_PassageGroupKind mode, string pawnFilterUid, bool disabled)
    {
        this.mode = mode;
        this.pawnFilterUid = pawnFilterUid;
        this.disabled = disabled;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref mode, "mode", ULS_PassageGroupKind.Door);
        if (Scribe.mode == LoadSaveMode.PostLoadInit && !mode.IsConfigurableMode())
        {
            ULS_LogText.Report("ULS_Log_Warning_Save_Crate_TransferModeNotConfigurable", mode);
            mode = ULS_PassageGroupKind.Door;
        }
        Scribe_Values.Look(ref pawnFilterUid, "pawnFilterUid");
        Scribe_Deep.Look(ref trayOrder, "trayOrder");
        Scribe_Deep.Look(ref trayNames, "trayNames");
        Scribe_Values.Look(ref disabled, "disabled", defaultValue: false);
    }
}
