using System.Collections.Generic;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimTrayPieces
{
    private readonly ULS_IsoRimLiftPresenter presenter;

    internal ULS_IsoRimTrayPieces(ULS_IsoRimLiftPresenter presenter)
    {
        this.presenter = presenter;
    }

    private readonly List<ULS_IsoRimLiftBake.Baked> modelBakeScratch = new();
    private readonly List<ULS_IsoRimLiftBake.Baked> blockBakeScratch = new();
    private readonly List<ULS_IsoRimLiftBake.Baked> modelRaisedScratch = new();

    internal void DrawStructureBatch(ULS_GroupDrawContext context, CellRect viewRect)
    {
        if (!presenter.states.TryGetValue(context.run, out ULS_IsoRimRunState state))
        {
            return;
        }

        ulong key = 14695981039346656037UL;
        CellRect wholeMap = CellRect.WholeMap(context.map);
        bool any = false;
        CellRect drawn = default;
        for (int i = 0; i < context.StructureCount; i++)
        {
            ULS_GroupDrawStructure item = context.StructureAt(i);
            if (!state.bakes.TryGetValue(item.structure, out ULS_IsoRimLiftBake.Baked baked) || baked == null)
            {
                continue;
            }

            bool drawable = ULS_GroupLiftDraw.ThingDrawable(context.map, item.structure.def, item.drawCell,
                item.drawBounds, wholeMap);
            key = (key ^ (ulong)(uint)item.structure.thingIDNumber) * 1099511628211UL;
            key = (key ^ (drawable ? 1UL : 2UL)) * 1099511628211UL;
            key = (key ^ (StructureRaised(context, item.structure) ? 3UL : 4UL)) * 1099511628211UL;
            if (drawable)
            {
                drawn = any ? drawn.Encapsulate(item.drawBounds) : item.drawBounds;
                any = true;
            }
        }

        if (key != state.batchKey)
        {
            RebuildStructureBatch(context, state, wholeMap);
            state.batchKey = key;
        }

        if (!any || !drawn.Overlaps(viewRect))
        {
            return;
        }

        Matrix4x4 matrix = Matrix4x4.Translate(context.motion.offset);
        using (new ULS_IsoRimLiftScope(0f))
        {
            DrawBatch(state.blockBatch, matrix, state.trayRise);
        }

        float plate = ULS_IsoRimPlateSurface.Thickness(covered: false);
        using (new ULS_IsoRimLiftScope(plate))
        {
            DrawBatch(state.modelBatch, matrix, state.trayRise);
        }

        using (new ULS_IsoRimLiftScope(Bridges.Deck + plate))
        {
            DrawBatch(state.modelBatchRaised, matrix, state.trayRise);
        }
    }

    private bool StructureRaised(ULS_GroupDrawContext context, Building structure)
    {
        return DeckLiftOver(context.map, StructureRect(context, structure)) > 0f;
    }

    private void RebuildStructureBatch(ULS_GroupDrawContext context, ULS_IsoRimRunState state, CellRect wholeMap)
    {
        DisposeStructureBatch(state);
        for (int i = 0; i < context.StructureCount; i++)
        {
            ULS_GroupDrawStructure item = context.StructureAt(i);
            if (state.bakes.TryGetValue(item.structure, out ULS_IsoRimLiftBake.Baked baked) && baked != null &&
                ULS_GroupLiftDraw.ThingDrawable(context.map, item.structure.def, item.drawCell, item.drawBounds,
                    wholeMap))
            {
                List<ULS_IsoRimLiftBake.Baked> into = Forms.For(item.structure.def).form == Form3D.Block
                    ? blockBakeScratch
                    : StructureRaised(context, item.structure) ? modelRaisedScratch : modelBakeScratch;
                into.Add(baked);
            }
        }

        ULS_IsoRimLiftBake.MergeByMaterial(blockBakeScratch, state.blockBatch);
        ULS_IsoRimLiftBake.MergeByMaterial(modelBakeScratch, state.modelBatch);
        ULS_IsoRimLiftBake.MergeByMaterial(modelRaisedScratch, state.modelBatchRaised);
        blockBakeScratch.Clear();
        modelBakeScratch.Clear();
        modelRaisedScratch.Clear();
    }

    private static void DrawBatch(List<(Mesh mesh, Material material)> batch, Matrix4x4 matrix, float trayRise)
    {
        foreach ((Mesh mesh, Material material) in batch)
        {
            ULS_IsoRimLiftBake.DrawPart(mesh,
                material == R3DMaterials.GroundShadow ? ULS_IsoRimLiftBake.RaisedBy(matrix, trayRise) : matrix, material);
        }
    }

    internal static void DisposeStructureBatch(ULS_IsoRimRunState state)
    {
        foreach ((Mesh mesh, Material _) in state.blockBatch)
        {
            mesh.Dispose();
        }

        foreach ((Mesh mesh, Material _) in state.modelBatch)
        {
            mesh.Dispose();
        }

        foreach ((Mesh mesh, Material _) in state.modelBatchRaised)
        {
            mesh.Dispose();
        }

        state.blockBatch.Clear();
        state.modelBatch.Clear();
        state.modelBatchRaised.Clear();
        state.batchKey = 0UL;
    }

    private float DeckLiftOver(Map map, CellRect rect)
    {
        foreach (IntVec3 cell in rect)
        {
            if (presenter.RaisedDeck.IsRaised(map, cell))
            {
                return Bridges.Deck;
            }
        }

        return 0f;
    }

    internal float CarriedLift(Map map, CellRect rect)
    {
        return DeckLiftOver(map, rect) + ULS_IsoRimPlateSurface.Thickness(covered: false);
    }

    private static CellRect StructureRect(ULS_GroupDrawContext context, Building structure)
    {
        return !structure.Spawned && context.run.TryGetStructureDrawPose(structure, out IntVec3 cell, out Rot4 rot)
            ? GenAdj.OccupiedRect(cell, rot, structure.def.Size)
            : structure.OccupiedRect();
    }

    internal float StructureLift(ULS_GroupDrawContext context, Building structure)
    {
        return Forms.For(structure.def).form switch
        {
            Form3D.Block => 0f,
            Form3D.Ground => DeckLiftOver(context.map, StructureRect(context, structure)),
            _ => CarriedLift(context.map, StructureRect(context, structure))
        };
    }

    internal ULS_IsoRimLiftBake.Baked BakedFor(ULS_GroupDrawContext context, Thing structure)
    {
        return presenter.states.TryGetValue(context.run, out ULS_IsoRimRunState state) &&
               state.bakes.TryGetValue(structure, out ULS_IsoRimLiftBake.Baked baked)
            ? baked
            : null;
    }

    internal bool TryDrawPlatformContent(ULS_GroupDrawContext context, Thing thing, IntVec3 rootCell, Rot4 rot)
    {
        ULS_IsoRimCompat.DrawLift = ULS_IsoRimLiftBake.BakesBlock(thing)
            ? 0f
            : CarriedLift(context.map, GenAdj.OccupiedRect(rootCell, rot, thing.def.Size));
        if (!presenter.states.TryGetValue(context.run, out ULS_IsoRimRunState state))
        {
            return false;
        }

        if (!state.bakes.TryGetValue(thing, out ULS_IsoRimLiftBake.Baked baked) || baked == null)
        {
            return context.run.InContainer(thing) && TryDrawLiveItemInContainer(context, state, thing, rootCell, rot);
        }

        if (thing.def.seeThroughFog || !context.map.fogGrid.IsFogged(rootCell))
        {
            baked.Draw(context.motion.offset, state.trayRise);
            Patch_IsoRimFlameLift.DrawStaged(context.map, thing, rootCell, rot, context.motion.offset);
        }

        return true;
    }

    private static bool TryDrawLiveItemInContainer(ULS_GroupDrawContext context, ULS_IsoRimRunState state, Thing thing, IntVec3 rootCell,
        Rot4 rot)
    {
        if (thing.Spawned || !LiveItems.Is(thing.def) || !ULS_IsoRimLiftBake.CanStage())
        {
            return false;
        }

        if (!thing.def.seeThroughFog && context.map.fogGrid.IsFogged(rootCell))
        {
            return true;
        }

        ULS_IsoRimLiftBake.StagedThing staged = default;
        bool posed = false;
        try
        {
            staged = ULS_IsoRimLiftBake.StagePose(context.map, thing, rootCell, rot);
            posed = true;
            float baseFix = state.liveBases.TryGetValue(thing, out float recorded)
                ? recorded - Forms.BaseUnder(thing, storageOnly: true)
                : 0f;
            Vector3 lift = new Vector3(0f, (ULS_IsoRimCompat.DrawLift + baseFix) / View3D.Squash, 0f);
            using (new ULS_IsoRimFloorScope(Matrix4x4.Translate(context.motion.offset + lift)))
            {
                return LiveItems.Draw(thing);
            }
        }
        finally
        {
            if (posed)
            {
                ULS_IsoRimLiftBake.UnstagePose(staged);
            }
        }
    }
}
