using System;
using System.Collections.Generic;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimLoweredFigures
{
    private readonly ULS_IsoRimLiftPresenter presenter;

    internal ULS_IsoRimLoweredFigures(ULS_IsoRimLiftPresenter presenter)
    {
        this.presenter = presenter;
    }

    private readonly List<Building_LiftController> memberScratch = new();
    private readonly List<Thing> riderScratch = new();
    private readonly List<ULS_LoweredRecord> settledRecordScratch = new();

    internal static Matrix4x4 DeckFloor()
    {
        return AboveViewFloor() *
               Matrix4x4.Translate(new Vector3(0f, ULS_IsoRimCompat.DrawLift / View3D.Squash, 0f));
    }

    internal void DrawLoweredPawn(in ULS_PlatformPawnDraw.LoweredDraw lowered)
    {
        Pawn pawn = lowered.pawn;
        Matrix4x4 deck = DeckFloor();
        if (pawn.IsHiddenFromPlayer() || !ULS_PlatformPawnDraw.TryGet(pawn, out ULS_PlatformPawnDraw.Entry entry))
        {
            return;
        }

        if (!TryReplayFrozen(pawn, entry.Displacement + lowered.lunge))
        {
            using (new ULS_LoweredRest.BedScope(pawn, lowered.record))
            using (new ULS_IsoRimFloorScope(Matrix4x4.Translate(entry.ViewOffset) * deck))
            {
                Patch_IsoRimFigureShadowSink.LoweredPlate = ULS_IsoRimPlateSurface.Thickness(covered: false);
                try
                {
                    pawn.Drawer.renderer.RenderPawnAt(lowered.cell.ToVector3Shifted() + lowered.lunge + entry.Offset,
                        neverAimWeapon: true);
                }
                finally
                {
                    Patch_IsoRimFigureShadowSink.LoweredPlate = 0f;
                }
            }
        }

        using (ULS_PlatformPawnDraw.Push(pawn, noClip: false))
        {
            ULS_PlatformShieldDraw.DrawBuiltIn(pawn, lowered.record, lowered.cell.ToVector3Shifted() + lowered.lunge);
        }
    }

    private bool TryReplayFrozen(Pawn pawn, Vector3 offset)
    {
        if (!ULS_MeshDraw.AnchorAboveView)
        {
            return presenter.figureFreeze.TryReplay(pawn, offset);
        }

        using (new ULS_IsoRimFloorScope(AboveViewFloor()))
        {
            return presenter.figureFreeze.TryReplay(pawn, offset);
        }
    }

    internal static bool AboveViewRow(int row)
    {
        if (!Floors.On)
        {
            return false;
        }

        int k = Floors.FloorOfRow(row);
        return k >= 1 && k == Floors.PointerTop + 1 && !Floors.Shown(k);
    }

    internal int ViewRowShift(ULS_GroupLiftRun run)
    {
        if (!Floors.On)
        {
            return 0;
        }

        run.CollectDrawMembers(memberScratch);
        try
        {
            if (memberScratch.Count == 0 || !AboveViewRow(memberScratch[0].Position.z))
            {
                return 0;
            }

            Building_LiftController first = memberScratch[0];
            Func<Map, IntVec3, bool, IntVec3> stacked = ULS_FloorCompatHooks.StackedCell;
            IntVec3 below = stacked != null ? stacked(first.Map, first.Position, false) : IntVec3.Invalid;
            if (!below.IsValid)
            {
                ULS_LogText.ReportOnce("ULS_Log_Error_Visual_IsoRim_AboveViewStackMissing", first.thingIDNumber,
                    first.Position);
                return 0;
            }

            return below.z - first.Position.z;
        }
        finally
        {
            memberScratch.Clear();
        }
    }

    internal static Matrix4x4 AboveViewFloor()
    {
        if (!ULS_MeshDraw.AnchorAboveView)
        {
            return Matrix4x4.identity;
        }

        Floors.RowMatrix(ULS_MeshDraw.AnchorRow, out Matrix4x4 floor);
        return floor;
    }

    internal void DrawSettled(Map map, ULS_ControllerGroupMapComponent groupComp, CellRect viewRect)
    {
        presenter.figureFreeze.Prune();
        Func<Map, IntVec3, bool, IntVec3> stacked = ULS_FloorCompatHooks.StackedCell;
        int k = Floors.PointerTop + 1;
        if (stacked == null || !Floors.On || k < 1 || Floors.Shown(k))
        {
            return;
        }

        foreach (Building_LiftController controller in groupComp.GetAllControllers())
        {
            if (Floors.FloorOfRow(controller.Position.z) != k || !ULS_IsoRimLoweredPrint.Shows(controller))
            {
                continue;
            }

            IntVec3 below = stacked(map, controller.Position, false);
            if (below.IsValid)
            {
                DrawSettledPawns(map, controller, below.z - controller.Position.z, viewRect);
            }
        }
    }

    private void DrawSettledPawns(Map map, Building_LiftController controller, int rowShift, CellRect viewRect)
    {
        IntVec3 cell = controller.Position;
        var displacement = new Vector3(0f, -ULS_IsoRimSinkDepth.RestPlatformDepth(controller) / View3D.Squash, 0f);
        float lift = presenter.DeckLift(map, cell) + ULS_IsoRimPlateSurface.Thickness(covered: false);
        using var anchor = new ULS_DrawAnchorScope(cell);
        using var aboveView = new ULS_AnchorAboveViewScope(true);
        settledRecordScratch.Clear();
        ULS_ControllerContainers.RecordsAnchoredAt(map, cell, ULS_TrayScope.Current, settledRecordScratch);
        try
        {
            foreach (ULS_LoweredRecord record in settledRecordScratch)
            {
                DrawSettledPawn(map, record, ULS_LoweredPlacement.Anchor(record), ULS_LoweredPlacement.Footprint(record),
                    rowShift, viewRect, displacement, lift);
            }
        }
        finally
        {
            settledRecordScratch.Clear();
        }
    }

    private void DrawSettledPawn(Map map, ULS_LoweredRecord record, IntVec3 cell, CellRect footprint, int rowShift,
        CellRect viewRect, Vector3 displacement, float lift)
    {
        Thing thing = record.thing;
        Pawn pawn = thing as Pawn ?? (thing as Corpse)?.InnerPawn;
        if (pawn == null || pawn.IsHiddenFromPlayer() || ULS_LoweredThingWorker.For(thing).SelfDrawn ||
            !ULS_GroupLiftDraw.ThingDrawable(map, thing.def, cell, footprint.MovedBy(0, rowShift), viewRect))
        {
            return;
        }

        if (TryReplayFrozen(pawn, displacement))
        {
            return;
        }

        Matrix4x4 deck = AboveViewFloor() * Matrix4x4.Translate(new Vector3(0f, lift / View3D.Squash, 0f));
        using (new ULS_LoweredRest.BedScope(pawn, record))
        using (new ULS_IsoRimFloorScope(Matrix4x4.Translate(displacement) * deck))
        {
            Patch_IsoRimFigureShadowSink.LoweredPlate = ULS_IsoRimPlateSurface.Thickness(covered: false);
            try
            {
                pawn.Drawer.renderer.RenderPawnAt(cell.ToVector3Shifted(), neverAimWeapon: true);
            }
            finally
            {
                Patch_IsoRimFigureShadowSink.LoweredPlate = 0f;
            }
        }
    }

    internal void DrawMapSideRidersAboveView(ULS_GroupDrawContext context)
    {
        Map map = context.map;
        CellRect wholeMap = CellRect.WholeMap(map);
        Matrix4x4 floor = AboveViewFloor();
        ULS_PlatformPawnDraw.RidersOf(context.run, riderScratch);
        try
        {
            foreach (Thing thing in riderScratch)
            {
                if (!thing.Spawned || thing.Map != map || thing is Pawn pawn && pawn.IsHiddenFromPlayer() ||
                    !ULS_GroupLiftDraw.ThingDrawable(map, thing.def, thing.Position, thing.OccupiedRect(), wholeMap))
                {
                    continue;
                }

                using (new ULS_IsoRimFloorScope(floor * Floors.ExtraMatrix(thing)))
                {
                    thing.DrawNowAt(thing.DrawPos);
                }
            }
        }
        finally
        {
            riderScratch.Clear();
        }

        IReadOnlyList<ULS_PlatformContentItem> items = context.PlatformContent();
        for (int i = 0; i < items.Count; i++)
        {
            Thing thing = items[i].thing;
            if (!thing.Spawned || !ULS_PlatformContentDraw.DrawsDynamicOnMap(thing) ||
                !ULS_GroupLiftDraw.ThingDrawable(map, thing.def, thing.Position, thing.OccupiedRect(), wholeMap))
            {
                continue;
            }

            ULS_PlatformPawnDraw.ScopeToken scope = ULS_PlatformContentDraw.PushMapSideScope(thing, context.run);
            try
            {
                using (new ULS_IsoRimFloorScope(floor * Floors.ExtraMatrix(thing)))
                {
                    thing.DrawNowAt(thing.DrawPos);
                }
            }
            finally
            {
                ULS_PlatformPawnDraw.Pop(scope);
            }
        }
    }
}
