namespace Universal_Lift_Structure;

internal static partial class ULS_PlatformPawnDraw
{
    internal const int FadeOutTicks = 10;

    internal readonly struct Entry
    {
        internal readonly float sink;
        internal readonly ULS_LiftClipLines lines;
        internal readonly bool clip;
        internal readonly bool viewCarried;
        private readonly Vector3 displacement;
        private readonly int sizeAlongZ;

        internal Entry(float sink, in ULS_LiftClipLines lines, Vector3 displacement = default, bool viewCarried = false)
            : this(sink, lines, clip: true, displacement, viewCarried, 0)
        {
        }

        private Entry(float sink, in ULS_LiftClipLines lines, bool clip, Vector3 displacement, bool viewCarried,
            int sizeAlongZ)
        {
            this.sink = sink;
            this.lines = lines;
            this.clip = clip;
            this.displacement = displacement;
            this.viewCarried = viewCarried;
            this.sizeAlongZ = sizeAlongZ;
        }

        internal Vector3 Offset => viewCarried ? Vector3.zero : displacement;

        internal Vector3 ViewOffset => viewCarried ? displacement : Vector3.zero;

        internal Vector3 Displacement => displacement;

        internal bool Displaces => sink != 0f || displacement != Vector3.zero;

        internal static Entry Unclipped(float sink, Vector3 displacement = default, bool viewCarried = false)
        {
            return new Entry(sink, default, clip: false, displacement, viewCarried, 0);
        }

        internal static Entry WithTransition(float sink, in ULS_LiftClipLines lines, int sizeAlongZ)
        {
            return new Entry(sink, lines, clip: true, Vector3.zero, viewCarried: false, sizeAlongZ);
        }

        internal Entry WithoutSideBand()
        {
            return new Entry(sink, lines with
            {
                west = float.NegativeInfinity, east = float.PositiveInfinity, bandTop = float.NegativeInfinity
            }, clip, displacement, viewCarried, sizeAlongZ);
        }

        internal Entry Presented(in ULS_PlatformMotion motion)
        {
            return new Entry(motion.SinkOf(sink), lines, clip && motion.shaftClip, motion.offset,
                motion.viewCarriesPawns, sizeAlongZ);
        }

        internal Entry NotViewCarried()
        {
            return new Entry(sink, lines, clip, displacement, viewCarried: false, sizeAlongZ);
        }

        internal Entry WithSouthStartOffset(float startOffset)
        {
            if (sizeAlongZ == 0)
            {
                return this;
            }

            return WithSouthShift(ULS_LiftClipRenderer.SouthClipLineRel(lines.south, startOffset, sink) -
                                  lines.south);
        }

        internal Entry Blended(float sink, Vector3 displacement)
        {
            return new Entry(sink, lines, clip, displacement, viewCarried, sizeAlongZ);
        }

        internal Entry WithSouthShift(float delta)
        {
            return new Entry(sink, new ULS_LiftClipLines(lines.south + delta, lines.west, lines.east,
                lines.bandTop + delta), clip, displacement, viewCarried, sizeAlongZ);
        }
    }

    private struct Shown
    {
        internal float sink;
        internal Vector3 offset;
        internal bool viewCarried;
        internal bool inTable;
        internal bool blending;
        internal float fadeFrom;
        internal Vector3 fadeFromOffset;
        internal int fadeStart;
        internal Entry target;
        internal float southStart;
        internal IntVec3 cell;
        internal int visitedFrame;
    }

    internal readonly struct LoweredDraw
    {
        internal readonly Thing thing;
        internal readonly Pawn pawn;
        internal readonly ULS_LoweredRecord record;
        internal readonly IntVec3 cell;
        internal readonly CellRect footprint;

        internal readonly Vector3 lunge;

        internal LoweredDraw(Thing thing, Pawn pawn, ULS_LoweredRecord record, IntVec3 cell, CellRect footprint,
            Vector3 lunge = default)
        {
            this.thing = thing;
            this.pawn = pawn;
            this.record = record;
            this.cell = cell;
            this.footprint = footprint;
            this.lunge = lunge;
        }
    }

    private static readonly Dictionary<Pawn, Entry> table = new Dictionary<Pawn, Entry>();

    private static Map filledMap;

    [ULS_ScratchBuffer]
    private static readonly Dictionary<IntVec3, Entry> cellEntries = new Dictionary<IntVec3, Entry>();

    private readonly record struct ClipInput(float Sink, ULS_ShaftBounds Bounds, float Visible01, ULS_PlatformMotion Motion)
    {
        internal Entry For(CellRect rect) => EntryFor(rect, Sink, Bounds, Visible01).WithoutSideBand().Presented(Motion);
    }

    [ULS_ScratchBuffer]
    private static readonly Dictionary<ULS_GroupLiftRun, ClipInput> clipByRun = new();

    [ULS_ScratchBuffer]
    private static readonly Dictionary<IntVec3, ULS_GroupLiftRun> cellRuns = new Dictionary<IntVec3, ULS_GroupLiftRun>();

    [ULS_ScratchBuffer]
    private static readonly HashSet<ULS_GroupLiftRun> runsWithCells = new HashSet<ULS_GroupLiftRun>();

    [ULS_ScratchBuffer]
    private static readonly HashSet<ULS_GroupLiftRun> newRuns = new HashSet<ULS_GroupLiftRun>();

    [ULS_ScratchBuffer]
    private static readonly HashSet<ULS_GroupLiftRun> culledRuns = new HashSet<ULS_GroupLiftRun>();

    internal const int RunViewMargin = 4;

    [ULS_ScratchBuffer]
    private static readonly List<ULS_GroupLiftRun> runScratch = new List<ULS_GroupLiftRun>();

    [ULS_ScratchBuffer]
    private static readonly List<Thing> thingScratch = new List<Thing>();

    [ULS_ScratchBuffer]
    private static readonly Dictionary<Thing, Entry> footprintEntries = new Dictionary<Thing, Entry>();

    [ULS_ScratchBuffer]
    private static readonly List<Pawn> multiCellPawns = new List<Pawn>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LoweredRecord> recordScratch = new List<ULS_LoweredRecord>();

    private static readonly List<LoweredDraw> loweredDraws = new List<LoweredDraw>();

    private static readonly List<(ULS_GroupLiftRun run, CellRect rect, float southZ)> edgeSouths =
        new List<(ULS_GroupLiftRun run, CellRect rect, float southZ)>();

    private static readonly Dictionary<ULS_GroupLiftRun, (int first, int last)> loweredChains =
        new Dictionary<ULS_GroupLiftRun, (int first, int last)>();

    private static readonly List<int> loweredNext = new List<int>();

    private static readonly Dictionary<ULS_GroupLiftRun, (int first, int last)> edgeSouthChains =
        new Dictionary<ULS_GroupLiftRun, (int first, int last)>();

    private static readonly List<int> edgeSouthNext = new List<int>();

    private readonly record struct PendingSouth(ULS_GroupLiftRun run, Thing thing, Pawn drawPawn, CellRect rect,
        float ownOffset);

    [ULS_ScratchBuffer]
    private static readonly List<PendingSouth> pendingSouths = new List<PendingSouth>();

    private static readonly Dictionary<ULS_GroupLiftRun, Dictionary<Thing, int>> ridersByRun =
        new Dictionary<ULS_GroupLiftRun, Dictionary<Thing, int>>();

    private static readonly Dictionary<Thing, Shown> shownByThing = new Dictionary<Thing, Shown>();

    private static readonly Dictionary<Pawn, float> bodyZByPawn = new Dictionary<Pawn, float>();
    private static readonly Dictionary<Pawn, float> southBelowFrame = new Dictionary<Pawn, float>();
    private static readonly Dictionary<Pawn, float> southBelowBody = new Dictionary<Pawn, float>();

    private static Map trackedMap;

    private static int lastFillTick;

    private static int fillFrame;

    private static bool reuseValid;
    private static int reuseMapId;
    private static int reuseTick;
    private static int reuseRunsVersion;
    private static int reuseThingCount;
    private static int reuseFillSerial;
    private static int reuseViewMinX;
    private static int reuseViewMinZ;
    private static int reuseViewMaxX;
    private static int reuseViewMaxZ;

    [ULS_ScratchBuffer]
    private static readonly List<ULS_GroupLiftRun> edgeRunsScratch = new List<ULS_GroupLiftRun>();

    internal static bool HasShownPawns => shownByThing.Count > 0;

    internal static bool IsEmpty =>
        table.Count == 0 && loweredDraws.Count == 0 && edgeSouths.Count == 0 && loweredChains.Count == 0 &&
        loweredNext.Count == 0 && edgeSouthChains.Count == 0 && edgeSouthNext.Count == 0 && scopes.Count == 0 && freeMeshes.Count == 0 && borrowedByFrame[0].Count == 0 &&
        borrowedByFrame[1].Count == 0 &&
        ridersByRun.Count == 0 &&
        shownByThing.Count == 0 && bodyZByPawn.Count == 0 && southBelowFrame.Count == 0 &&
        southBelowBody.Count == 0;

    internal static void ClearStaticCaches()
    {
        table.Clear();
        filledMap = null;
        scopes.Clear();
        cellEntries.Clear();
        clipByRun.Clear();
        cellRuns.Clear();
        runsWithCells.Clear();
        newRuns.Clear();
        culledRuns.Clear();
        runScratch.Clear();
        thingScratch.Clear();
        footprintEntries.Clear();
        multiCellPawns.Clear();
        recordScratch.Clear();
        loweredDraws.Clear();
        loweredChains.Clear();
        loweredNext.Clear();
        edgeSouths.Clear();
        edgeSouthChains.Clear();
        edgeSouthNext.Clear();
        pendingSouths.Clear();
        ridersByRun.Clear();
        shownByThing.Clear();
        trackedMap = null;
        bodyZByPawn.Clear();
        southBelowFrame.Clear();
        southBelowBody.Clear();
        fillFrame = 0;
        reuseValid = false;
        reuseMapId = 0;
        edgeRunsScratch.Clear();
        foreach (Mesh mesh in freeMeshes)
        {
            mesh?.Dispose();
        }

        freeMeshes.Clear();
        foreach (List<Mesh> frame in borrowedByFrame)
        {
            foreach (Mesh mesh in frame)
            {
                mesh?.Dispose();
            }

            frame.Clear();
        }

        borrowFrame = 0;
    }

    internal static bool HoldsMap(Map map)
    {
        return ReferenceEquals(trackedMap, map) || ReferenceEquals(filledMap, map);
    }

    internal static void Fill(Map map)
    {
        ReturnBorrowedTwoFramesAgo();
        if (CanReuse(map))
        {
            return;
        }

        reuseValid = false;
        edgeRunsScratch.Clear();
        edgeRunsScratch.AddRange(edgeSouthChains.Keys);
        table.Clear();
        ClearChainedLists();
        pendingSouths.Clear();
        filledMap = null;
        if (map == null || map.Disposed || !DebugViewSettings.drawThingsDynamic ||
            !ULS_LiftPresentation.AnimationActive)
        {
            for (int i = 0; i < edgeRunsScratch.Count; i++)
            {
                edgeRunsScratch[i].drawContext.InvalidateEdgeStarts();
            }

            edgeRunsScratch.Clear();
            ResetTracking();
            return;
        }

        int now = Find.TickManager.TicksGame;
        if (!ReferenceEquals(map, trackedMap))
        {
            ResetTracking();
            trackedMap = map;
            lastFillTick = now;
        }

        fillFrame++;
        foreach (KeyValuePair<Pawn, float> pair in southBelowFrame)
        {
            southBelowBody[pair.Key] = pair.Value;
        }

        southBelowFrame.Clear();
        bodyZByPawn.Clear();
        cellEntries.Clear();
        clipByRun.Clear();
        cellRuns.Clear();
        newRuns.Clear();
        culledRuns.Clear();
        footprintEntries.Clear();
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp != null)
        {
            CollectRuns(map, groupComp);
        }

        runsWithCells.Clear();
        foreach (ULS_GroupLiftRun run in cellRuns.Values)
        {
            runsWithCells.Add(run);
        }

        PruneRiders();
        runsWithCells.Clear();
        culledRuns.Clear();
        if (cellRuns.Count > 0)
        {
            VisitSpawned(map, now);
        }

        thingScratch.Clear();
        foreach (KeyValuePair<Thing, Shown> pair in shownByThing)
        {
            if (pair.Value.visitedFrame != fillFrame)
            {
                thingScratch.Add(pair.Key);
            }
        }

        for (int i = 0; i < thingScratch.Count; i++)
        {
            Thing thing = thingScratch[i];
            Pawn drawPawn = thing as Pawn ?? (thing as Corpse)?.InnerPawn;
            if (drawPawn == null || !thing.Spawned || !ReferenceEquals(thing.Map, map) ||
                thing is Pawn { CarriedBy: not null })
            {
                shownByThing.Remove(thing);
                continue;
            }

            Visit(thing, drawPawn, now);
        }

        thingScratch.Clear();
        foreach (ULS_GroupLiftRun run in edgeSouthChains.Keys)
        {
            edgeRunsScratch.Add(run);
        }

        for (int i = 0; i < edgeRunsScratch.Count; i++)
        {
            edgeRunsScratch[i].drawContext.InvalidateEdgeStarts();
        }

        edgeRunsScratch.Clear();
        ResolveSouthStarts(map);
        PruneSouthMeasurements();
        lastFillTick = now;
        if (table.Count > 0)
        {
            filledMap = map;
        }

        if (table.Count == 0 && shownByThing.Count == 0)
        {
            reuseValid = true;
            reuseMapId = map.uniqueID;
            reuseTick = now;
            reuseRunsVersion = groupComp?.RenderView.LiftRunsVersion ?? 0;
            reuseThingCount = map.listerThings.AllThings.Count;
            reuseFillSerial = ULS_GroupDrawContext.FillSerialSource;
            CellRect view = ULS_GroupLiftDraw.CurrentViewRect(map);
            reuseViewMinX = view.minX;
            reuseViewMinZ = view.minZ;
            reuseViewMaxX = view.maxX;
            reuseViewMaxZ = view.maxZ;
        }
    }

    private static bool CanReuse(Map map)
    {
        if (!reuseValid || table.Count != 0 || shownByThing.Count != 0 || map == null || map.Disposed ||
            map.uniqueID != reuseMapId || !DebugViewSettings.drawThingsDynamic ||
            !ULS_LiftPresentation.AnimationActive || Find.TickManager.TicksGame != reuseTick ||
            map.listerThings.AllThings.Count != reuseThingCount ||
            ULS_GroupDrawContext.FillSerialSource != reuseFillSerial)
        {
            return false;
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if ((groupComp?.RenderView.LiftRunsVersion ?? 0) != reuseRunsVersion)
        {
            return false;
        }

        CellRect view = ULS_GroupLiftDraw.CurrentViewRect(map);
        return view.minX == reuseViewMinX && view.minZ == reuseViewMinZ && view.maxX == reuseViewMaxX &&
               view.maxZ == reuseViewMaxZ;
    }

    private static void VisitSpawned(Map map, int now)
    {
        if (cellRuns.Count <= 20 && map.mapPawns.AllPawnsSpawnedCount >= 512)
        {
            VisitMemberCells(map, now);
            return;
        }

        VisitAllSpawned(map, now);
    }

    private static void VisitAllSpawned(Map map, int now)
    {
        IReadOnlyList<Pawn> spawned = map.mapPawns.AllPawnsSpawned;
        for (int i = 0; i < spawned.Count; i++)
        {
            Pawn pawn = spawned[i];
            if (pawn.CarriedBy == null)
            {
                Visit(pawn, pawn, now);
            }
        }

        List<Thing> corpses = map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse);
        for (int i = 0; i < corpses.Count; i++)
        {
            if (corpses[i] is Corpse { InnerPawn: { } inner } corpse)
            {
                Visit(corpse, inner, now);
            }
        }
    }

    private static void VisitMemberCells(Map map, int now)
    {
        foreach (IntVec3 cell in cellRuns.Keys)
        {
            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing.Position != cell)
                {
                    continue;
                }

                if (thing is Pawn { CarriedBy: null } pawn)
                {
                    Visit(pawn, pawn, now);
                }
                else if (thing is Corpse { InnerPawn: { } inner } corpse)
                {
                    Visit(corpse, inner, now);
                }
            }
        }
    }

    private static void PruneSouthMeasurements()
    {
        pawnScratch.Clear();
        foreach (Pawn pawn in southBelowBody.Keys)
        {
            if (!table.ContainsKey(pawn))
            {
                pawnScratch.Add(pawn);
            }
        }

        for (int i = 0; i < pawnScratch.Count; i++)
        {
            southBelowBody.Remove(pawnScratch[i]);
        }

        pawnScratch.Clear();
    }

    [ULS_ScratchBuffer]
    private static readonly List<Pawn> pawnScratch = new List<Pawn>();

    private static void CollectRuns(Map map, ULS_ControllerGroupMapComponent groupComp)
    {
        bool multiCellCollected = false;
        CellRect viewRect = ULS_GroupLiftDraw.CurrentViewRect(map);
        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
        {
            if (run.settled)
            {
                continue;
            }

            if (!ULS_GroupLiftDraw.IsRunInView(groupComp, run, viewRect, RunViewMargin))
            {
                culledRuns.Add(run);
                continue;
            }

            ULS_GroupDrawContext context = ULS_GroupDrawContext.For(map, run);
            if (context.run == null)
            {
                continue;
            }

            if (!ridersByRun.ContainsKey(run))
            {
                ridersByRun.Add(run, new Dictionary<Thing, int>());
                newRuns.Add(run);
            }

            foreach (IntVec3 cell in context.memberCells)
            {
                cellRuns[cell] = run;
            }

            if (context.inPillarSegment)
            {
                continue;
            }

            float sink = context.effectiveSink;
            if (sink <= 0f && context.motion.offset == Vector3.zero)
            {
                continue;
            }

            var clip = new ClipInput(sink, ULS_ShaftBounds.FromContext(context), context.visible01, context.motion);
            clipByRun[run] = clip;

            if (!multiCellCollected)
            {
                CollectMultiCellPawns(map);
                multiCellCollected = true;
            }

            for (int i = 0; i < multiCellPawns.Count; i++)
            {
                Thing thing = multiCellPawns[i];
                CellRect rect = thing.OccupiedRect();
                if (AllInside(rect, context.memberCells))
                {
                    footprintEntries[thing] = clip.For(rect);
                }
            }

            if (run.contentInContainer)
            {
                CollectLowered(map, run, context, clip);
            }
        }
    }

    internal static Entry EntryFor(CellRect rect, float sink, ULS_ShaftBounds bounds, float visible01)
    {
        ULS_SideClipFrame side = ULS_SideClipFrame.For(rect, bounds, 0f);
        float south = ULS_LiftOverhang.SouthBoundary(rect, bounds);
        return Entry.WithTransition(sink, side.Lines(south, visible01), side.bandDepth);
    }

    private static Entry CellEntry(IntVec3 cell, in ClipInput clip)
    {
        if (!cellEntries.TryGetValue(cell, out Entry entry))
        {
            entry = clip.For(CellRect.SingleCell(cell));
            cellEntries.Add(cell, entry);
        }

        return entry;
    }

    private static bool AllInside(CellRect rect, HashSet<IntVec3> cells)
    {
        foreach (IntVec3 cell in rect)
        {
            if (!cells.Contains(cell))
            {
                return false;
            }
        }

        return true;
    }

    private static bool FootprintOnRun(Thing thing, ULS_GroupLiftRun run)
    {
        foreach (IntVec3 cell in thing.OccupiedRect())
        {
            if (!cellRuns.TryGetValue(cell, out ULS_GroupLiftRun at) || at != run)
            {
                return false;
            }
        }

        return true;
    }

    private static void CollectMultiCellPawns(Map map)
    {
        multiCellPawns.Clear();
        IReadOnlyList<Pawn> spawned = map.mapPawns.AllPawnsSpawned;
        for (int i = 0; i < spawned.Count; i++)
        {
            if (ULS_LoweredContents.IsMultiCell(spawned[i].def) && spawned[i].CarriedBy == null)
            {
                multiCellPawns.Add(spawned[i]);
            }
        }
    }

    private static void CollectLowered(Map map, ULS_GroupLiftRun run, ULS_GroupDrawContext context, in ClipInput clip)
    {
        foreach (Building_LiftController member in context.members)
        {
            recordScratch.Clear();
            ULS_ControllerContainers.RecordsAnchoredAt(map, member.Position, recordScratch);
            for (int i = 0; i < recordScratch.Count; i++)
            {
                ULS_LoweredRecord record = recordScratch[i];
                Thing lowered = record.thing;
                Pawn pawn = lowered as Pawn ?? (lowered as Corpse)?.InnerPawn;
                if (pawn == null)
                {
                    continue;
                }

                CellRect rect = ULS_LoweredPlacement.Footprint(record);
                float? selfDrawnCenterZ = ULS_LoweredThingWorker.For(lowered).SelfDrawn
                    ? rect.minZ + rect.Height * 0.5f
                    : null;
                Entry holderEntry = clip.For(rect);
                AddLowered(run, lowered, pawn, record, ULS_LoweredPlacement.Anchor(record), rect,
                    selfDrawnCenterZ != null ? holderEntry.NotViewCarried() : holderEntry, selfDrawnCenterZ);
            }
        }

        recordScratch.Clear();
    }

    private static void AddLowered(ULS_GroupLiftRun run, Thing thing, Pawn pawn, ULS_LoweredRecord record, IntVec3 cell,
        CellRect rect, in Entry entry, float? centerZ)
    {
        Vector3 lunge = centerZ.HasValue ? Vector3.zero : ULS_PlatformPawnPose.StrikeLunge(thing, pawn, record, cell);
        float bodyZ = centerZ ?? cell.ToVector3Shifted().z + lunge.z +
            (record is { drawPoseCaptured: true } ? record.drawBodyOffset.z : 0f);
        table[pawn] = DeferSouthStart(run, null, pawn, rect, entry, PawnSouthZ(pawn, bodyZ, rect));
        loweredDraws.Add(new LoweredDraw(thing, pawn, record, cell, rect, lunge));
        Link(loweredChains, loweredNext, run);
    }

    private static void ClearChainedLists()
    {
        loweredDraws.Clear();
        loweredChains.Clear();
        loweredNext.Clear();
        edgeSouths.Clear();
        edgeSouthChains.Clear();
        edgeSouthNext.Clear();
    }

    private static void Link(Dictionary<ULS_GroupLiftRun, (int first, int last)> chains, List<int> next,
        ULS_GroupLiftRun run)
    {
        int index = next.Count;
        next.Add(-1);
        if (chains.TryGetValue(run, out (int first, int last) chain))
        {
            next[chain.last] = index;
            chains[run] = (chain.first, index);
        }
        else
        {
            chains.Add(run, (index, index));
        }
    }

    private static Entry DeferSouthStart(ULS_GroupLiftRun run, Thing thing, Pawn drawPawn, CellRect rect,
        in Entry target, float southZ)
    {
        edgeSouths.Add((run, rect, southZ));
        Link(edgeSouthChains, edgeSouthNext, run);
        pendingSouths.Add(new PendingSouth(run, thing, drawPawn, rect,
            ULS_LiftClipRenderer.SouthStartOffset(target.lines.south, southZ, pinned: false)));
        return target;
    }

    private static void ResolveSouthStarts(Map map)
    {
        for (int i = 0; i < pendingSouths.Count; i++)
        {
            PendingSouth pending = pendingSouths[i];
            ULS_GroupDrawContext context = ULS_GroupDrawContext.For(map, pending.run);
            float offset = context.EdgeStarts.StartOffset(pending.rect, ULS_ShaftBounds.FromContext(context),
                pending.ownOffset, ownPinned: false);
            if (table.TryGetValue(pending.drawPawn, out Entry entry) && entry.clip)
            {
                table[pending.drawPawn] = entry.WithSouthStartOffset(offset);
            }

            if (pending.thing != null && shownByThing.TryGetValue(pending.thing, out Shown shown) &&
                shown.inTable && shown.visitedFrame == fillFrame)
            {
                shown.southStart = offset;
                shownByThing[pending.thing] = shown;
            }
        }

        pendingSouths.Clear();
    }

    internal static void AddEdgeSouths(ULS_GroupLiftRun run, ULS_ShaftBounds bounds, ULS_ShaftEdgeStarts into)
    {
        if (!edgeSouthChains.TryGetValue(run, out (int first, int last) chain))
        {
            return;
        }

        for (int i = chain.first; i >= 0; i = edgeSouthNext[i])
        {
            into.Add(edgeSouths[i].rect, bounds, edgeSouths[i].southZ, pinned: false);
        }
    }

    internal static void LoweredDrawsOf(ULS_GroupLiftRun run, List<LoweredDraw> outDraws)
    {
        if (!loweredChains.TryGetValue(run, out (int first, int last) chain))
        {
            return;
        }

        for (int i = chain.first; i >= 0; i = loweredNext[i])
        {
            outDraws.Add(loweredDraws[i]);
        }
    }

    internal static void RidersOf(ULS_GroupLiftRun run, List<Thing> into)
    {
        if (run != null && ridersByRun.TryGetValue(run, out Dictionary<Thing, int> riders))
        {
            into.AddRange(riders.Keys);
        }
    }

    private static void PruneRiders()
    {
        runScratch.Clear();
        foreach (KeyValuePair<ULS_GroupLiftRun, Dictionary<Thing, int>> pair in ridersByRun)
        {
            ULS_GroupLiftRun run = pair.Key;
            if (culledRuns.Contains(run))
            {
                continue;
            }

            if (run.settled || !runsWithCells.Contains(run))
            {
                runScratch.Add(run);
                continue;
            }

            thingScratch.Clear();
            foreach (Thing thing in pair.Value.Keys)
            {
                if (!thing.Spawned || !ReferenceEquals(thing.Map, trackedMap) ||
                    thing is Pawn { CarriedBy: not null } ||
                    !cellRuns.TryGetValue(thing.Position, out ULS_GroupLiftRun at) || at != run)
                {
                    thingScratch.Add(thing);
                }
            }

            for (int i = 0; i < thingScratch.Count; i++)
            {
                pair.Value.Remove(thingScratch[i]);
            }
        }

        for (int i = 0; i < runScratch.Count; i++)
        {
            ridersByRun.Remove(runScratch[i]);
        }

        runScratch.Clear();
        thingScratch.Clear();
    }

    private static void Visit(Thing thing, Pawn drawPawn, int now)
    {
        IntVec3 cell = thing.Position;
        bool inTable = false;
        Entry target = default;
        if (cellRuns.TryGetValue(cell, out ULS_GroupLiftRun run))
        {
            Dictionary<Thing, int> riders = ridersByRun[run];
            if (!run.owner.CoverDrop.IsTrayBound(thing, run, now))
            {
                riders.Remove(thing);
            }
            else
            {
                int poseKey = ULS_GroupSinkSources.SinkPoseKey(drawPawn);
                if (!riders.TryGetValue(thing, out int mergedKey) || mergedKey != poseKey)
                {
                    riders[thing] = poseKey;
                    if (RaisesGroupSink(run, thing) &&
                        (!ULS_LoweredContents.IsMultiCell(thing.def) || FootprintOnRun(thing, run)))
                    {
                        ULS_LiftClipRenderer.RaiseGroupSinkFor(run, drawPawn);
                    }
                }
            }

            bool multiCell = ULS_LoweredContents.IsMultiCell(thing.def);
            if (riders.ContainsKey(thing) && clipByRun.TryGetValue(run, out ClipInput clip))
            {
                if (multiCell)
                {
                    inTable = footprintEntries.TryGetValue(thing, out target);
                }
                else
                {
                    target = CellEntry(cell, clip);
                    inTable = true;
                }
            }

            if (inTable)
            {
                CellRect rect = multiCell ? thing.OccupiedRect() : CellRect.SingleCell(cell);
                target = DeferSouthStart(run, thing, drawPawn, rect, target, PawnSouthZ(drawPawn, RestBodyZ(thing, drawPawn), rect));
                if (target.viewCarried && ULS_LoweredThingWorker.For(thing).SelfDrawn)
                {
                    target = target.NotViewCarried();
                }
            }
        }

        bool tracked = shownByThing.TryGetValue(thing, out Shown shown);
        if (!tracked && !inTable)
        {
            return;
        }

        if (inTable)
        {
            if (!tracked)
            {
                shown = default;
                if (!newRuns.Contains(run) && thing.TickSpawned < lastFillTick)
                {
                    shown.blending = true;
                    shown.fadeFrom = 0f;
                    shown.fadeFromOffset = Vector3.zero;
                    shown.fadeStart = now;
                }
            }
            else if (!shown.inTable)
            {
                shown.blending = true;
                shown.fadeFrom = shown.sink;
                shown.fadeFromOffset = shown.offset;
                shown.fadeStart = now;
            }

            float sink = target.sink;
            Vector3 offset = target.Displacement;
            if (shown.blending)
            {
                float t = FadeProgress(shown.fadeStart, now);
                sink = float.Lerp(shown.fadeFrom, target.sink, t);
                offset = Vector3.Lerp(shown.fadeFromOffset, target.Displacement, t);
                shown.blending = t < 1f;
            }

            shown.sink = sink;
            shown.offset = offset;
            shown.viewCarried = target.viewCarried;
            shown.inTable = true;
            shown.target = target;
            shown.southStart = 0f;
            shown.cell = cell;
            shown.visitedFrame = fillFrame;
            shownByThing[thing] = shown;
            table[drawPawn] = target.Blended(sink, offset);
            return;
        }

        if (shown.inTable || !shown.blending)
        {
            shown.inTable = false;
            shown.blending = true;
            shown.fadeFrom = shown.sink;
            shown.fadeFromOffset = shown.offset;
            shown.fadeStart = now;
        }

        float progress = FadeProgress(shown.fadeStart, now);
        if (progress >= 1f || shown.fadeFrom <= 0f && shown.fadeFromOffset == Vector3.zero)
        {
            shownByThing.Remove(thing);
            return;
        }

        shown.sink = shown.fadeFrom * (1f - progress);
        shown.offset = shown.fadeFromOffset * (1f - progress);
        shown.visitedFrame = fillFrame;
        shownByThing[thing] = shown;
        table[drawPawn] = shown.target.clip && cell.AdjacentTo8WayOrInside(shown.cell)
            ? FadeOutEntry(thing, drawPawn, shown)
            : Entry.Unclipped(shown.sink, shown.offset, shown.viewCarried);
    }

    private static Entry FadeOutEntry(Thing thing, Pawn drawPawn, in Shown shown)
    {
        float own = ULS_LiftClipRenderer.SouthStartOffset(shown.target.lines.south,
            PawnSouthZ(drawPawn, RestBodyZ(thing, drawPawn), drawPawn.OccupiedRect()), pinned: false);
        return shown.target.Blended(shown.sink, shown.offset)
            .WithSouthStartOffset(Math.Min(shown.southStart, own));
    }

    private static bool RaisesGroupSink(ULS_GroupLiftRun run, Thing thing)
    {
        return !run.contentInContainer && (thing is not Pawn || run.direction == ULS_LiftDirection.Lowering);
    }

    private static float RestBodyZ(Thing thing, Pawn drawPawn) =>
        drawPawn.GetPosture() != PawnPosture.Standing &&
        ULS_PlatformPawnPose.TryRestBodyPos(thing, drawPawn, out Vector3 bodyPos)
            ? bodyPos.z
            : thing.DrawPos.z;

    private static float PawnSouthZ(Pawn pawn, float bodyZ, CellRect footprint)
    {
        if (ULS_LoweredThingWorker.For(pawn).SouthEdgeZ(pawn, bodyZ, footprint) is { } southZ)
        {
            return southZ;
        }

        bodyZByPawn[pawn] = bodyZ;
        if (southBelowBody.TryGetValue(pawn, out float below))
        {
            return bodyZ - below;
        }

        if (pawn.RaceProps.Humanlike)
        {
            return bodyZ - HumanlikeMeshPoolUtility.HumanlikeBodyWidthForPawn(pawn) * 0.70710677f;
        }

        Graphic body = pawn.Drawer.renderer.BodyGraphic;
        return body == null ? float.PositiveInfinity : bodyZ - body.drawSize.magnitude * 0.5f;
    }

    private static float FadeProgress(int fadeStart, int now)
    {
        return Math.Clamp((now - fadeStart) / (float)FadeOutTicks, 0f, 1f);
    }

    private static void ResetTracking()
    {
        ridersByRun.Clear();
        shownByThing.Clear();
        trackedMap = null;
        bodyZByPawn.Clear();
        southBelowFrame.Clear();
        southBelowBody.Clear();
    }

    internal static bool TryGet(Pawn pawn, out Entry entry)
    {
        entry = default;
        if (pawn == null || table.Count == 0 || !ReferenceEquals(pawn.MapHeld, filledMap))
        {
            return false;
        }

        return table.TryGetValue(pawn, out entry);
    }
}
