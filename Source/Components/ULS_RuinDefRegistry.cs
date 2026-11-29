namespace Universal_Lift_Structure;

public sealed class ULS_RuinDefRegistry : GameComponent
{
    private List<ULS_RuinDefRecord> ruinDefs = new List<ULS_RuinDefRecord>();

    public ULS_RuinDefRegistry(Game game)
    {
    }

    internal int RecordCount => ruinDefs == null ? 0 : ruinDefs.Count;

    internal static void NoteGenerated(ThingDef def)
    {
        Game game = Current.Game;
        ULS_RuinDefRegistry registry =
            game == null ? null : game.GetComponent<ULS_RuinDefRegistry>();
        registry?.Record(def);
    }

    private void SyncFromDatabase()
    {
        ruinDefs ??= new List<ULS_RuinDefRecord>();
        foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            if (ULS_RuinDefs.IsGeneratedRuinDef(def))
            {
                Record(def);
            }
        }
    }

    private void Record(ThingDef def)
    {
        ruinDefs ??= new List<ULS_RuinDefRecord>();
        for (int i = 0; i < ruinDefs.Count; i++)
        {
            if (ruinDefs[i].Matches(def.size, def.rotatable))
            {
                return;
            }
        }

        ruinDefs.Add(new ULS_RuinDefRecord(def.size, def.rotatable));
    }

    public override void ExposeData()
    {
        base.ExposeData();
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            SyncFromDatabase();
        }

        Scribe_Collections.Look(ref ruinDefs, "ruinDefs", LookMode.Deep);

        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            ruinDefs ??= new List<ULS_RuinDefRecord>();
            for (int i = 0; i < ruinDefs.Count; i++)
            {
                if (ruinDefs[i] != null)
                {
                    ULS_RuinDefs.TryRestore(ruinDefs[i].size, ruinDefs[i].rotatable);
                }
            }
        }
    }
}

public sealed class ULS_RuinDefRecord : IExposable
{
    public IntVec2 size;

    public bool rotatable;

    public ULS_RuinDefRecord()
    {
    }

    internal ULS_RuinDefRecord(IntVec2 size, bool rotatable)
    {
        this.size = size;
        this.rotatable = rotatable;
    }

    internal bool Matches(IntVec2 otherSize, bool otherRotatable)
    {
        return size == otherSize && rotatable == otherRotatable;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref size, "size", IntVec2.One);
        Scribe_Values.Look(ref rotatable, "rotatable");
    }
}
