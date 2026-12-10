namespace Universal_Lift_Structure;

public class CompProperties_ULS_LiftDrive : CompProperties
{
    public int capacity;

    public float maxSpeedFactor = 1f;

    public float radius = 1.5f;

    public CompProperties_ULS_LiftDrive()
    {
        compClass = typeof(Comp_ULS_LiftDrive);
    }

    public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
    {
        foreach (string error in base.ConfigErrors(parentDef))
        {
            yield return error;
        }

        if (radius < 1f)
        {
            yield return "CompProperties_ULS_LiftDrive.radius must be at least 1, got " + radius;
        }
    }
}

public class Comp_ULS_LiftDrive : ThingComp
{
    private CompPowerTrader powerTrader;

    internal float assignedLoad;

    internal ULS_PowerBlock block;

    internal float boostPercent;

    public CompProperties_ULS_LiftDrive Props => (CompProperties_ULS_LiftDrive)props;

    internal CompPowerTrader PowerTrader => powerTrader ??= parent.GetComp<CompPowerTrader>();

    private CompStunnable stunnable;

    private bool lastStunnedByEMP;

    private CompStunnable Stunnable => stunnable ??= parent.GetComp<CompStunnable>();

    internal bool StunnedByEMP => Stunnable is { StunHandler: { Stunned: true, StunFromEMP: true } };

    internal bool Supplying => PowerTrader.PowerOn && !StunnedByEMP;

    internal bool ShowsOverCapacityMarker => Supplying && block?.State == ULS_PowerSupplyState.OverCapacity;

    public override void PostDraw()
    {
        base.PostDraw();
        if (ShowsOverCapacityMarker)
        {
            ULS_PowerSupplyMarker.DrawOverCapacity(parent);
        }
    }

    internal float TargetSpeedFactor => 1f + (Props.maxSpeedFactor - 1f) * boostPercent;

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref boostPercent, "boostPercent", 0f);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            boostPercent = SnapBoostPercent(boostPercent);
        }
    }

    internal void SetBoostPercent(float percent)
    {
        float snapped = SnapBoostPercent(percent);
        if (Math.Abs(snapped - boostPercent) < 0.0001f)
        {
            return;
        }

        boostPercent = snapped;
        parent.Map?.GetComponent<ULS_PowerSupplyMapComponent>().MarkTopologyDirty();
    }

    private static float SnapBoostPercent(float percent)
    {
        return Math.Clamp(MathF.Round(percent * 10f) / 10f, 0f, 1f);
    }

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        parent.Map.GetComponent<ULS_PowerSupplyMapComponent>().RegisterSupply(this);
    }

    public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
    {
        base.PostDeSpawn(map, mode);
        map.GetComponent<ULS_PowerSupplyMapComponent>().DeregisterSupply(this);
        block = null;
    }

    public override void CompTick()
    {
        base.CompTick();
        bool stunned = StunnedByEMP;
        if (stunned != lastStunnedByEMP)
        {
            lastStunnedByEMP = stunned;
            parent.Map.GetComponent<ULS_PowerSupplyMapComponent>().MarkSupplyStateDirty(this);
        }
    }

    public override void ReceiveCompSignal(string signal)
    {
        base.ReceiveCompSignal(signal);
        if (signal == CompPowerTrader.PowerTurnedOnSignal || signal == CompPowerTrader.PowerTurnedOffSignal)
        {
            parent.Map?.GetComponent<ULS_PowerSupplyMapComponent>().MarkSupplyStateDirty(this);
        }
    }

    internal void ApplyOutput()
    {
        float target = -(PowerTrader.Props.PowerConsumption + assignedLoad);
        if (Math.Abs(PowerTrader.PowerOutput - target) > 0.01f)
        {
            PowerTrader.PowerOutput = target;
        }
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        foreach (Gizmo gizmo in base.CompGetGizmosExtra())
        {
            yield return gizmo;
        }

        if (parent.Faction != Faction.OfPlayer || Props.maxSpeedFactor <= 1f)
        {
            yield break;
        }

        IReadOnlyList<Comp_ULS_LiftDrive> selected = ULS_Selection.SelectedDrives();
        if (selected.Count == 0 || selected[0] != this)
        {
            yield break;
        }

        yield return new Gizmo_ULS_LiftSpeedSlider(selected);
    }

    public override string CompInspectStringExtra()
    {
        string speedLine = "ULS_Inspect_Drive_OverdriveSpeed".Translate(TargetSpeedFactor.ToStringByStyle(ToStringStyle.FloatMaxTwo, ToStringNumberSense.Factor),
            (block?.speedFactor ?? 1f).ToStringByStyle(ToStringStyle.FloatMaxTwo, ToStringNumberSense.Factor));

        if (block == null || block.controllerCount == 0)
        {
            return "ULS_Inspect_Drive_NoController".Translate() + "\n" + speedLine;
        }

        return "ULS_Inspect_Power_Supplied".Translate(block.controllerCount, block.capacity) + "\n" + speedLine;
    }
}
