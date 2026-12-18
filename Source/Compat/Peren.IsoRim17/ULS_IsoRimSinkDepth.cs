using System;
using System.Collections.Generic;
using IsoRim;
using RimWorld;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimSinkDepth
{
    internal const float Clearance = ULS_CoverCloseLayout.TravelDrop + ULS_CoverCloseLayout.RibHeight + CoverGap;

    private const float CoverGap = 0.015f;

    private const float StoreyCapInset = 0.02f;

    private const float TrayOverBottom = 0.01f;

    [ULS_ScratchBuffer]
    private static readonly List<Building_LiftController> capMemberScratch = new();

    internal static float CapToStorey(ULS_GroupLiftRun run, float need, bool includeRestDepth = true)
    {
        run.CollectDrawMembers(capMemberScratch);
        try
        {
            Building_LiftController first = capMemberScratch.Count > 0 ? capMemberScratch[0] : null;
            if (first == null || !ULS_IsoRimFloorBand.IsUpper(first.Map, first.Position))
            {
                return need;
            }

            if (includeRestDepth && run.direction == ULS_LiftDirection.Raising)
            {
                foreach (Building_LiftController member in capMemberScratch)
                {
                    need = Math.Max(need, RestPlatformDepth(member));
                }
            }

            return Math.Min(need, UpperShaftDepth(first.Map, first.Position));
        }
        finally
        {
            capMemberScratch.Clear();
        }
    }

    private static float UpperShaftDepth(Map map, IntVec3 upperCell)
    {
        return StoreyOf(map, upperCell) + Clearance - StoreyCapInset;
    }

    private static float StoreyOf(Map map, IntVec3 upperCell)
    {
        Func<Map, IntVec3, bool, IntVec3> stacked = ULS_FloorCompatHooks.StackedCell ??
                                                     throw new InvalidOperationException(
                                                         ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_IsoRim_UpperShaftNoFloorHook"));
        Floors.ColumnFloor(map, upperCell, out float upper, out _);
        Floors.ColumnFloor(map, stacked(map, upperCell, false), out float lower, out _);
        return upper - lower;
    }

    internal static float TrayRise(Map map, IntVec3 cell, float depth)
    {
        if (!ULS_IsoRimFloorBand.IsUpper(map, cell))
        {
            return 0f;
        }

        float top = StoreyOf(map, cell) - depth + ULS_IsoRimPlateSurface.Thickness(covered: false);
        return Math.Max(0f, ULS_IsoRimWallColumn.BottomLift + TrayOverBottom - top);
    }

    internal static float RestPlatformDepth(Building_LiftController controller)
    {
        float cap = UpperShaftDepth(controller.Map, controller.Position);
        return controller.restPlatformDepth >= 0f ? Math.Min(controller.restPlatformDepth, cap) : cap;
    }

    internal static float HeightOf(Thing thing)
    {
        if (thing is Building_Door && ULS_IsoRimRuinPits.DoorShows3D(thing.def))
        {
            return View3D.WallHeight;
        }

        ThingForm form = Forms.For(thing.def);
        if (form.form == Form3D.Block)
        {
            return form.height;
        }

        if (form.form != Form3D.Model || form.model is not { HasModel: true })
        {
            return 0f;
        }

        return WallMount.Is(thing.def)
            ? WallMount.TopOf(thing)
            : ULS_IsoRimLiftBake.BaseHeight(thing) + form.model.DrawnHeight(thing.def);
    }
}
