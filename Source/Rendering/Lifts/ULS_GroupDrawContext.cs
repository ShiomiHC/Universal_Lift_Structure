namespace Universal_Lift_Structure;

internal sealed class ULS_GroupDrawStructure
{
    internal Building structure;
    internal Building_LiftController holder;
    internal IntVec3 drawCell;
    internal Rot4 drawRot;
    internal CellRect drawBounds;
    internal float doorOpen01;
    internal float sunShadow01;
}

internal sealed class ULS_GroupDrawContext
{
    private static readonly ULS_GroupDrawContext runless = new();

    private static int fillSerialSource;

    private int filledTick = int.MinValue;
    private ULS_GroupSinkCurve filledSinkCurve;

    private int filledRunsVersion;
    private int filledThingCount = -1;
    private int filledSettingsEpoch;
    private int filledCoverBits;
    private bool filledShadowsVisible;

    internal ULS_GroupLiftRun run;
    internal Map map;
    internal ULS_ControllerGroupMapComponent groupComp;

    internal int FillSerial { get; private set; }
    internal int groupId;
    internal float visible01;
    internal bool inPillarSegment;
    internal float pillarSink01;

    internal bool inCoverSegment;
    internal float coverSlide01;
    internal float coverLift01;

    internal float sinkPerHiddenUnit;

    internal float sinkPerHiddenUnitMax;

    internal ULS_LiftPresenter presenter = ULS_LiftPresenter.Default;
    internal ULS_PlatformMotion motion = ULS_PlatformMotion.Flat;
    internal float platformWellDepth;
    internal float effectiveSink;

    internal readonly HashSet<IntVec3> memberCells = new();

    internal readonly ULS_ShaftRowRuns rowRuns = new();

    internal int shaftSpan;
    internal readonly List<Building_LiftController> members = new();
    private readonly List<Building> structureScratch = new();
    private readonly List<ULS_GroupDrawStructure> structures = new();
    private int structureCount;
    private readonly ULS_ShaftEdgeStarts edgeStarts = new();
    private readonly List<ULS_PlatformContentItem> platformContent = new();
    private bool contentCollected;

    internal int StructureCount => structureCount;

    internal IReadOnlyList<ULS_PlatformContentItem> PlatformContent()
    {
        if (!contentCollected)
        {
            ULS_PlatformContentDraw.CollectContent(run, map, memberCells, members, platformContent);
            contentCollected = true;

            if (!run.contentInContainer && run.SinkEvaluated)
            {
                for (int i = 0; i < platformContent.Count; i++)
                {
                    Thing thing = platformContent[i].thing;
                    if (thing.TickSpawned >= run.sinkEvaluatedTick && run.contentSinkMerged.Add(thing))
                    {
                        ULS_LiftClipRenderer.RaiseGroupSinkForContent(run, map, thing, memberCells);
                    }
                }
            }
        }

        return platformContent;
    }

    internal ULS_ShaftEdgeStarts EdgeStarts
    {
        get
        {
            edgeStarts.EnsureBuilt(this);
            return edgeStarts;
        }
    }

    internal static ULS_GroupDrawContext For(Map map, ULS_GroupLiftRun run)
    {
        if (run == null)
        {
            runless.Fill(map, null);
            return runless;
        }

        ULS_GroupDrawContext context = run.drawContext;
        if (!context.IsCurrent(map, run))
        {
            context.Fill(map, run);
        }

        return context;
    }

    internal static float StepVisible01(ULS_GroupLiftRun run, ULS_LiftPresenter presenter)
    {
        return run.TryGetDrawVisible01(presenter, out float raw)
            ? ULS_LiftClipRenderer.Visible01ForStep(ULS_LiftClipRenderer.StepFor(raw))
            : 0f;
    }

    internal static void PrepareOffView(Map map, ULS_GroupLiftRun run)
    {
        ULS_LiftPresenter presenter = ULS_LiftPresenter.For(run);
        if (!presenter.PreparesOffView || run.drawContext.IsCurrent(map, run))
        {
            return;
        }

        presenter.Prepare(run, StepVisible01(run, presenter));
    }

    private bool IsCurrent(Map map, ULS_GroupLiftRun run)
    {
        return filledTick == Find.TickManager.TicksGame &&
               ReferenceEquals(this.map, map) && ReferenceEquals(this.run, run) &&
               run.SinkEvaluated && run.sinkCurve == filledSinkCurve &&
               ReferenceEquals(ULS_LiftPresenter.For(run), presenter) &&
               (groupComp?.RenderView.LiftRunsVersion ?? 0) == filledRunsVersion &&
               map.listerThings.AllThings.Count == filledThingCount &&
               ULS_SettingsEffects.Epoch == filledSettingsEpoch &&
               CoverBits() == filledCoverBits &&
               ULS_VanillaShadowGates.ShadowsVisible(map) == filledShadowsVisible;
    }

    private static int CoverBits()
    {
        int bits = 0;
        for (int k = 0; k < ULS_ControllerCover.Kinds.Length; k++)
        {
            if (ULS_ControllerCover.Kinds[k].Visible)
            {
                bits |= 1 << k;
            }
        }

        return bits;
    }

    internal static int FillSerialSource => fillSerialSource;

    internal void InvalidateEdgeStarts()
    {
        edgeStarts.Invalidate();
    }

    internal ULS_GroupDrawStructure StructureAt(int index)
    {
        return structures[index];
    }

    private void Fill(Map map, ULS_GroupLiftRun run)
    {
        Clear();
        FillSerial = ++fillSerialSource;
        this.map = map;
        this.run = run;
        if (map == null || run == null)
        {
            return;
        }

        groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        filledRunsVersion = groupComp?.RenderView.LiftRunsVersion ?? 0;
        filledThingCount = map.listerThings.AllThings.Count;
        filledSettingsEpoch = ULS_SettingsEffects.Epoch;
        filledCoverBits = CoverBits();
        filledShadowsVisible = ULS_VanillaShadowGates.ShadowsVisible(map);

        groupId = run.groupId;
        int now = Find.TickManager.TicksGame;
        filledTick = now;
        inPillarSegment = run.InPillarSegment(now);
        pillarSink01 = run.PillarSink01(now);
        inCoverSegment = run.InCoverSegment(now);
        coverSlide01 = run.CoverSlide01(now);
        coverLift01 = run.CoverLift01(now);
        presenter = ULS_LiftPresenter.For(run);
        visible01 = StepVisible01(run, presenter);
        presenter.Prepare(run, visible01);

        ULS_GroupSinkCurve sinkCurve = ULS_LiftClipRenderer.GroupSinkCurve(run);
        sinkPerHiddenUnit = sinkCurve.EquivalentPerHiddenUnit(visible01);
        sinkPerHiddenUnitMax = sinkCurve.S;
        filledSinkCurve = run.sinkCurve;
        motion = presenter.Motion(run, visible01);
        platformWellDepth = presenter.PlatformWellDepth(run, visible01);
        effectiveSink = motion.SinkOf((1f - visible01) * sinkPerHiddenUnit);

        run.CollectMemberCells(memberCells);
        shaftSpan = ULS_LiftClipRenderer.ShaftSpan(memberCells);
        run.CollectDrawMembers(members);
        ULS_LiftRenderView.CacheOwnsGround(run, presenter);

        if (inPillarSegment)
        {
            return;
        }

        run.CollectDrawStructures(structureScratch);
        for (int i = 0; i < structureScratch.Count; i++)
        {
            Building structure = structureScratch[i];
            if (!run.TryGetStructureDrawPose(structure, out IntVec3 drawCell, out Rot4 drawRot))
            {
                continue;
            }

            Building_LiftController holder = run.DrawHolderFor(structure);
            if (holder == null)
            {
                continue;
            }

            ULS_GroupDrawStructure item = ItemAt(structureCount);
            structureCount++;
            item.structure = structure;
            item.holder = holder;
            item.drawCell = drawCell;
            item.drawRot = drawRot;
            item.doorOpen01 = run.DoorOpenPctFor(structure);
            item.sunShadow01 = Math.Clamp(presenter.SunShadow01(run, holder, visible01), 0f, 1f);

            CellRect footprint = GenAdj.OccupiedRect(drawCell, drawRot, structure.def.Size);
            int northCells = ULS_LiftClipRenderer.NorthExtensionCells(structure, drawRot, sinkPerHiddenUnitMax);
            int spreadCells = structure is Frame ? 0 : ULS_LiftClipRenderer.ShadowSpreadCells(map, structure, drawRot);
            item.drawBounds = new CellRect(footprint.minX - spreadCells, footprint.minZ - spreadCells,
                footprint.Width + 2 * spreadCells, footprint.Height + 2 * spreadCells + northCells);
        }
    }

    internal static void ClearShared()
    {
        runless.Clear();
        runless.edgeStarts.Release();
        foreach (ULS_GroupDrawStructure item in runless.structures)
        {
            item.structure = null;
            item.holder = null;
        }
    }

    internal static bool HoldsMap(Map map)
    {
        return ReferenceEquals(runless.map, map);
    }

    internal static bool IsSharedEmpty =>
        runless.map == null && runless.run == null && runless.groupComp == null && runless.members.Count == 0 && runless.memberCells.Count == 0 && runless.rowRuns.IsEmpty &&
        runless.structures.TrueForAll(item => item.structure == null && item.holder == null) &&
        runless.edgeStarts.IsEmpty && runless.platformContent.Count == 0;

    private ULS_GroupDrawStructure ItemAt(int index)
    {
        while (structures.Count <= index)
        {
            structures.Add(new ULS_GroupDrawStructure());
        }

        return structures[index];
    }

    private void Clear()
    {
        filledTick = int.MinValue;
        filledSinkCurve = default;
        filledRunsVersion = 0;
        filledThingCount = -1;
        filledSettingsEpoch = 0;
        filledCoverBits = 0;
        filledShadowsVisible = false;
        run = null;
        map = null;
        groupComp = null;
        groupId = 0;
        visible01 = 0f;
        inPillarSegment = false;
        pillarSink01 = 0f;
        inCoverSegment = false;
        coverSlide01 = 0f;
        coverLift01 = 0f;
        sinkPerHiddenUnit = 0f;
        sinkPerHiddenUnitMax = 0f;
        presenter = ULS_LiftPresenter.Default;
        motion = ULS_PlatformMotion.Flat;
        platformWellDepth = 0f;
        effectiveSink = 0f;
        memberCells.Clear();
        rowRuns.Invalidate();
        members.Clear();
        structureScratch.Clear();
        structureCount = 0;
        edgeStarts.Invalidate();
        platformContent.Clear();
        contentCollected = false;
    }
}
