using System.Collections.Generic;
using IsoRim;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimRunBake
{
    private readonly List<Building> structureScratch = new();
    private readonly List<ULS_PlatformContentItem> contentScratch = new();
    private readonly HashSet<IntVec3> candidateCellScratch = new();
    private readonly List<ULS_IsoRimLiftBake.Placement> placementScratch = new();
    private readonly List<ULS_IsoRimLiftBake.StagedThing> stagedScratch = new();

    private readonly HashSet<Thing> mapSideBakeScratch = new();

    private readonly List<ULS_IsoRimLiftBake.StagedThing> trayStagedScratch = new();

    private readonly Dictionary<Thing, int> marksScratch = new();

    private static bool NeedsBake(ULS_IsoRimRunState state, Thing thing) =>
        !state.bakes.TryGetValue(thing, out ULS_IsoRimLiftBake.Baked baked) || baked != null && baked.MarksChanged(thing);

    internal void BakeMissing(ULS_GroupLiftRun run, ULS_IsoRimRunState state)
    {
        run.CollectDrawStructures(structureScratch);
        for (int i = 0; i < structureScratch.Count; i++)
        {
            Building structure = structureScratch[i];
            if (structure.Spawned && (NeedsBake(state, structure) ||
                                      state.bakedLit.TryGetValue(structure, out bool lit) &&
                                      lit != SectionLayer_IsoRimBodies.Lit(structure)))
            {
                mapSideBakeScratch.Add(structure);
            }
        }

        ULS_PlatformContentDraw.CollectContent(run, contentScratch);
        for (int i = 0; i < contentScratch.Count; i++)
        {
            Thing thing = contentScratch[i].thing;
            if (thing.Spawned && NeedsBake(state, thing) && !mapSideBakeScratch.Contains(thing))
            {
                mapSideBakeScratch.Add(thing);
            }
        }

        run.CollectMemberCells(candidateCellScratch);
        foreach (IntVec3 cell in candidateCellScratch)
        {
            List<Thing> things = run.owner.map.thingGrid.ThingsListAtFast(cell);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing.Position == cell && ULS_LoweredContents.IsContentKind(thing) &&
                    NeedsBake(state, thing) && !mapSideBakeScratch.Contains(thing) &&
                    run.owner.CoverDrop.IsDropCandidate(thing, run))
                {
                    mapSideBakeScratch.Add(thing);
                }
            }
        }

        if (mapSideBakeScratch.Count > 0)
        {
            Map map = run.owner.map;
            if (candidateCellScratch.Count == 0)
            {
                run.CollectMemberCells(candidateCellScratch);
            }

            try
            {
                foreach (Thing thing in mapSideBakeScratch)
                {
                    marksScratch[thing] = Patch_IsoRimDamage.Count(thing);
                }

                ULS_IsoRimLiftBake.StageTray(run, map, candidateCellScratch, trayStagedScratch);
                foreach (Thing thing in mapSideBakeScratch)
                {
                    int marks = marksScratch[thing];
                    if (thing is Building structure && run.StructureSet.Contains(structure))
                    {
                        if (state.bakes.TryGetValue(structure, out ULS_IsoRimLiftBake.Baked stale))
                        {
                            stale?.Dispose();
                            ULS_IsoRimTrayPieces.DisposeStructureBatch(state);
                        }

                        state.bakes[structure] = ULS_IsoRimLiftBake.TryBake(run, structure, trayCells: candidateCellScratch, marks: marks);
                        TrackLit(state, structure);
                    }
                    else
                    {
                        BakeContent(run, state, thing, candidateCellScratch, marks);
                    }
                }
            }
            finally
            {
                ULS_IsoRimLiftBake.Unstage(map, trayStagedScratch);
                mapSideBakeScratch.Clear();
                marksScratch.Clear();
            }
        }

        candidateCellScratch.Clear();
        for (int i = 0; i < structureScratch.Count; i++)
        {
            Building structure = structureScratch[i];
            if (!state.heights.ContainsKey(structure))
            {
                state.heights[structure] = ULS_IsoRimSinkDepth.HeightOf(structure);
            }
        }

        BakeContainerSide(run, state);
        contentScratch.Clear();
        structureScratch.Clear();
    }

    private static void TrackLit(ULS_IsoRimRunState state, Building structure)
    {
        if (structure.def.drawerType == DrawerType.RealtimeOnly &&
            SectionLayer_IsoRimBodies.HasFire(Forms.For(structure.def).model))
        {
            state.bakedLit[structure] = SectionLayer_IsoRimBodies.Lit(structure);
        }
    }

    private static void BakeContent(ULS_GroupLiftRun run, ULS_IsoRimRunState state, Thing thing, HashSet<IntVec3> trayCells,
        int marks, ULS_LoweredRecord record = null)
    {
        if (state.bakes.TryGetValue(thing, out ULS_IsoRimLiftBake.Baked stale))
        {
            stale?.Dispose();
        }

        bool bakes = ULS_IsoRimLiftBake.BakesContent(thing);
        state.bakes[thing] = bakes ? ULS_IsoRimLiftBake.TryBake(run, thing, record, trayCells: trayCells, marks: marks) : null;
        state.heights[thing] = bakes ? ULS_IsoRimSinkDepth.HeightOf(thing) : 0f;
        if (LiveItems.Is(thing.def))
        {
            state.liveBases[thing] = Forms.BaseUnder(thing, storageOnly: true);
        }
    }

    private void BakeContainerSide(ULS_GroupLiftRun run, ULS_IsoRimRunState state)
    {
        bool pending = false;
        Map map = null;
        for (int i = 0; i < structureScratch.Count; i++)
        {
            Building structure = structureScratch[i];
            map ??= structure.MapHeld;
            if (!structure.Spawned && NeedsBake(state, structure))
            {
                pending = true;
                marksScratch[structure] = Patch_IsoRimDamage.Count(structure);
            }

            if (!structure.Spawned && run.TryGetStructureDrawPose(structure, out IntVec3 cell, out Rot4 rot))
            {
                placementScratch.Add(new ULS_IsoRimLiftBake.Placement(structure, cell, rot));
            }
        }

        for (int i = 0; i < contentScratch.Count; i++)
        {
            ULS_PlatformContentItem item = contentScratch[i];
            map ??= item.thing.MapHeld;
            if (!item.thing.Spawned)
            {
                if (NeedsBake(state, item.thing))
                {
                    pending = true;
                    marksScratch[item.thing] = Patch_IsoRimDamage.Count(item.thing);
                }

                pending |= NeedsCapture(run, item.thing);
                placementScratch.Add(new ULS_IsoRimLiftBake.Placement(item.thing, item.rootCell, item.rot));
            }
        }

        if (!pending || map == null || !ULS_IsoRimLiftBake.CanStage())
        {
            placementScratch.Clear();
            marksScratch.Clear();
            return;
        }

        run.CollectMemberCells(candidateCellScratch);
        using var _ = new PooledList<(int index, Thing thing)>(out var trayPieces);
        ULS_IsoRimLiftBake.CollectTray(run, map, candidateCellScratch, trayPieces);
        try
        {
            ULS_IsoRimLiftBake.Stage(map, placementScratch, stagedScratch);
            placementScratch.Clear();
            ULS_IsoRimLiftBake.StageTray(map, trayPieces, trayStagedScratch);
            foreach (ULS_IsoRimLiftBake.StagedThing staged in stagedScratch)
            {
                if (!marksScratch.Remove(staged.thing, out int marks))
                {
                    continue;
                }

                if (staged.thing is Building structure && run.structureRecords.ContainsKey(structure))
                {
                    if (state.bakes.TryGetValue(structure, out ULS_IsoRimLiftBake.Baked stale))
                    {
                        stale?.Dispose();
                        ULS_IsoRimTrayPieces.DisposeStructureBatch(state);
                    }

                    state.bakes[structure] = ULS_IsoRimLiftBake.TryBake(run, structure, trayCells: candidateCellScratch, marks: marks);
                    TrackLit(state, structure);
                }
                else
                {
                    BakeContent(run, state, staged.thing, candidateCellScratch, marks, ContentRecordOf(staged.thing));
                }
            }

            foreach (ULS_IsoRimLiftBake.StagedThing staged in stagedScratch)
            {
                if (NeedsCapture(run, staged.thing))
                {
                    ULS_PlatformContentDraw.CapturePrint(staged.thing, run, ContentRecordOf(staged.thing));
                }
            }
        }
        finally
        {
            candidateCellScratch.Clear();
            marksScratch.Clear();
            ULS_IsoRimLiftBake.Unstage(map, trayStagedScratch);
            ULS_IsoRimLiftBake.Unstage(map, stagedScratch);
        }
    }

    private bool NeedsCapture(ULS_GroupLiftRun run, Thing thing)
    {
        Form3D form = Forms.For(thing).form;
        return form is Form3D.Extruded or Form3D.Worn && !ULS_IsoRimLiftBake.BakesModel(thing) &&
               !ULS_PlatformContentDraw.DrawsDynamicInContainer(thing) &&
               !ULS_PlatformContentDraw.HasCapturedPrint(thing, run, ContentRecordOf(thing));
    }

    private ULS_LoweredRecord ContentRecordOf(Thing thing)
    {
        for (int i = 0; i < contentScratch.Count; i++)
        {
            if (contentScratch[i].thing == thing)
            {
                return contentScratch[i].record;
            }
        }

        return null;
    }
}
