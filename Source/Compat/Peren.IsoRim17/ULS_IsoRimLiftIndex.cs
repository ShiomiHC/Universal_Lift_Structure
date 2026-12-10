using System.Collections.Generic;
using IsoRim;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimLiftIndex
{
    private sealed class Entry
    {
        internal int frame = -1;
        internal int tick = int.MinValue;
        internal readonly HashSet<IntVec3> holes = new();
        internal readonly HashSet<IntVec3> slabHoles = new();
        internal readonly Dictionary<IntVec3, float> holeDepth = new();
        internal readonly Dictionary<IntVec3, ULS_GroupLiftRun> holeRun = new();
        internal readonly Dictionary<Building, ULS_GroupLiftRun> runByStructure = new();
        internal readonly HashSet<ULS_GroupLiftRun> runs = new();
        internal readonly Dictionary<IntVec3, Building> containerSide = new();
    }

    private static readonly Entry Idle = new();

    private readonly Dictionary<Map, Entry> entries = new();
    private readonly HashSet<IntVec3> cellScratch = new();
    private readonly List<Building> structureScratch = new();

    internal ULS_GroupLiftRun BakingRun { get; set; }

    internal bool IsEmpty => entries.Count == 0 && BakingRun == null;

    internal void Clear()
    {
        entries.Clear();
        BakingRun = null;
    }

    internal void ForgetMap(Map map)
    {
        entries.Remove(map);
    }

    internal bool IsHole(Map map, IntVec3 cell)
    {
        return map != null && EntryFor(map).holes.Contains(cell);
    }

    internal bool HasHoles(Map map)
    {
        return map != null && EntryFor(map).holes.Count != 0;
    }

    internal bool IsSlabHole(Map map, IntVec3 cell)
    {
        return map != null && EntryFor(map).slabHoles.Contains(cell);
    }

    internal bool HasSlabHoles(Map map)
    {
        return map != null && EntryFor(map).slabHoles.Count != 0;
    }

    internal IReadOnlyCollection<IntVec3> HolesOf(Map map)
    {
        return EntryFor(map).holes;
    }

    internal IReadOnlyDictionary<IntVec3, float> HoleDepthsOf(Map map)
    {
        return EntryFor(map).holeDepth;
    }

    internal IReadOnlyDictionary<IntVec3, ULS_GroupLiftRun> HoleRunsOf(Map map)
    {
        return EntryFor(map).holeRun;
    }

    internal bool TryGetRun(Building structure, out ULS_GroupLiftRun run)
    {
        run = null;
        Map map = structure?.MapHeld;
        return map != null && EntryFor(map).runByStructure.TryGetValue(structure, out run);
    }

    internal bool TryGetContentRun(Thing thing, out ULS_GroupLiftRun run)
    {
        return ULS_DrawSuppression.TryGetPlatformContentRun(thing, out run) && EntryFor(thing.Map).runs.Contains(run);
    }

    internal bool Presents(Thing thing)
    {
        Map map = thing?.MapHeld;
        if (map == null || EntryFor(map).runs.Count == 0)
        {
            return false;
        }

        return thing is Building building && TryGetRun(building, out _) ||
               ULS_IsoRimLiftBake.BakesContent(thing) &&
               (TryGetContentRun(thing, out _) || ULS_DrawSuppression.PillarRider(thing));
    }

    internal bool TryGetContainerSideStructureAt(Map map, IntVec3 cell, out Building structure)
    {
        structure = null;
        return map != null && EntryFor(map).containerSide.TryGetValue(cell, out structure);
    }

    internal bool TryGetRunAt(Map map, IntVec3 cell, out ULS_GroupLiftRun run)
    {
        run = null;
        return map != null && cell.InBounds(map) && cell.GetEdifice(map) is { } edifice &&
               EntryFor(map).runByStructure.TryGetValue(edifice, out run);
    }

    private Entry EntryFor(Map map)
    {
        ULS_IsoRimLiftPresenter presenter = ULS_IsoRimLiftPresenter.Instance;
        if (!ULS_LiftPresenter.IsRegistered(presenter) ||
            !ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _) ||
            !groupComp.LiftRuns.HasAnyLiftRun)
        {
            entries.Remove(map);
            return Idle;
        }

        if (!entries.TryGetValue(map, out Entry entry))
        {
            entry = new Entry();
            entries[map] = entry;
        }

        int frame = RealTime.frameCount;
        int tick = Find.TickManager.TicksGame;
        if (entry.frame == frame && entry.tick == tick)
        {
            return entry;
        }

        entry.frame = frame;
        entry.tick = tick;
        entry.holes.Clear();
        entry.slabHoles.Clear();
        entry.holeDepth.Clear();
        entry.holeRun.Clear();
        entry.runByStructure.Clear();
        entry.runs.Clear();
        entry.containerSide.Clear();
        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
        {
            if (run.settled || !presenter.Accepts(run))
            {
                continue;
            }

            entry.runs.Add(run);
            run.CollectDrawStructures(structureScratch);
            foreach (Building structure in structureScratch)
            {
                entry.runByStructure[structure] = run;
                if (!structure.Spawned && run.TryGetStructureDrawPose(structure, out IntVec3 anchor, out Rot4 rot))
                {
                    foreach (IntVec3 cell in GenAdj.OccupiedRect(anchor, rot, structure.def.size))
                    {
                        entry.containerSide[cell] = structure;
                    }
                }
            }

            structureScratch.Clear();
            if (run.TryGetStructureVisible01(out _))
            {
                run.CollectMemberCells(cellScratch);
                entry.holes.UnionWith(cellScratch);
                float depth = presenter.PlatformDepthCells(run);
                foreach (IntVec3 cell in cellScratch)
                {
                    entry.holeDepth[cell] = depth;
                    entry.holeRun[cell] = run;
                    if (ULS_IsoRimFloorBand.IsUpper(map, cell))
                    {
                        entry.slabHoles.Add(cell);
                    }
                }

                cellScratch.Clear();
            }
        }

        return entry;
    }
}
