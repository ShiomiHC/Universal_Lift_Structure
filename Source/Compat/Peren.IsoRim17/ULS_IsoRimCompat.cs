using HarmonyLib;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[StaticConstructorOnStartup]
internal static class ULS_IsoRimCompat
{
    internal const string HarmonyId = "shiomi.UniversalLiftStructure.IsoRim";

    static ULS_IsoRimCompat()
    {
        RimWorld.MapMeshFlagDef[] flags = [ULS_IsoRimMapMeshFlagDefOf.ULS_LiftShaftWalls,
            ULS_IsoRimMapMeshFlagDefOf.ULS_LiftShaftFixtures, ULS_IsoRimMapMeshFlagDefOf.ULS_RuinPits];
        ULS_RenderDirty.Check(flags);
        foreach (RimWorld.MapMeshFlagDef flag in System.Linq.Enumerable.Concat(ULS_RenderDirty.CoreFlags, flags))
        {
            if (((ulong)flag & (1UL << 63)) != 0)
            {
                ULS_RenderDirty.Collision(flag, "IsoRim[63]");
            }
        }

        (ULS_RenderDirty.Walls, ULS_RenderDirty.Fixtures, ULS_RenderDirty.Pits) = (flags[0], flags[1], flags[2]);
        ULS_IsoRimDraw.Install();
        ULS_DrawCompatHooks.LoweredPoseCaptured = ULS_IsoRimLiftPresenter.Instance.figureFreeze.Seal;
        ULS_DrawCompatHooks.CaptureBegin = ULS_IsoRimLiftPresenter.Instance.PrintCapture.BeginCapture;
        ULS_DrawCompatHooks.CaptureEnd = ULS_IsoRimLiftPresenter.Instance.PrintCapture.EndCapture;
        ULS_DrawCompatHooks.OwnDrawBegin = ULS_IsoRimFlatCapture.Begin;
        ULS_DrawCompatHooks.OwnDrawEnd = ULS_IsoRimFlatCapture.End;
        ULS_DrawCompatHooks.UnredirectedDrawOffset = ULS_IsoRimDraw.FloorTranslation;
        ULS_DrawCompatHooks.HostedDrawBegin = ULS_IsoRimHostedDraw.Begin;
        ULS_DrawCompatHooks.HostedDrawEnd = ULS_IsoRimHostedDraw.End;
        ULS_LiftPresenter.Register(ULS_IsoRimLiftPresenter.Instance);
        IsoRim.Api.FlyLayer(typeof(SectionLayer_ULS_IsoRimRuinPits));
        IsoRim.Api.FlyLayer(typeof(SectionLayer_ULS_IsoRimShaftWalls));
        ULS_IsoRimHeldLayers.Register();
        ULS_IsoRimDirtyLayers.Install();
        ULS_TrayShots.Measure = ULS_IsoRimTrayShots.Measure;
        ULS_OverhangModelHooks.ModelFootprint = ULS_IsoRimOverhang.ModelFootprint;
        ULS_DrawCompatHooks.DrawOverhangFlash3D = ULS_IsoRimOverhang.DrawFlash;
        new HarmonyLib.Harmony(HarmonyId).PatchAll(typeof(ULS_IsoRimCompat).Assembly);
    }
}

internal static class ULS_IsoRimDraw
{
    private const float OverlayGroundLift = 0.004f;

    private const float GroupOutlineCurtainTrueHeight = 0.3f;

    private const float LiftIndicatorTrueHeight = 0.3f;

    internal static void Install()
    {
        ULS_DrawCompatHooks.ProjectMatrix = Project;
        ULS_DrawCompatHooks.View3DActive = View3DActive;
        ULS_DrawCompatHooks.StaticView3DActive = () => View3D.Active;
        ULS_DrawCompatHooks.SunShadowMeshReplaced = () => SunShadowsSS.ReplacesGround && IsoRimMod.Settings.walls3D;
        ULS_DrawCompatHooks.NorthShadowStrip = () => View3D.Active && !ULS_DrawCompatHooks.SunShadowMeshReplaced();
        ULS_DrawCompatHooks.OverlayAltitude = altOffset => View3D.Active ? OverlayGroundLift / View3D.Squash + altOffset : null;
        ULS_DrawCompatHooks.GroupOutlineCurtainHeight = () => View3D.Active ? GroupOutlineCurtainTrueHeight / View3D.Squash : 0f;
        ULS_DrawCompatHooks.PlaceLiftIndicator = PlaceLiftIndicator;
    }

    private static void PlaceLiftIndicator(IntVec3 cell, ref Matrix4x4 matrix)
    {
        if (!View3D.Ready)
        {
            return;
        }

        Vector3 pivot = cell.ToVector3Shifted();
        pivot.y = matrix.m13;
        matrix = Matrix4x4.Translate(new Vector3(0f, LiftIndicatorTrueHeight / View3D.Squash, 0f)) *
                 View3D.UprightMatrix(pivot) * matrix;
    }

    internal static float DrawLift;

    internal static Vector3 FloorTranslation()
    {
        return DrawHook.floor
            ? new Vector3(DrawHook.floorMatrix.m03, DrawHook.floorMatrix.m13, DrawHook.floorMatrix.m23)
            : Vector3.zero;
    }

    private static bool View3DActive() => View3D.Ready || Floors.On;

    private static bool Project(ref Matrix4x4 matrix)
    {
        if (DrawLift != 0f)
        {
            matrix = Matrix4x4.Translate(new Vector3(0f, DrawLift / View3D.Squash, 0f)) * matrix;
        }

        if (!Floors.On || Floors.InDrawnSpace)
        {
            return true;
        }

        int row = ULS_MeshDraw.AnchorRow;
        int anchorFloor = row >= 0 ? Floors.FloorOfRow(row) : -1;
        if (anchorFloor > 0)
        {
            if (!Floors.RowMatrix(row, out Matrix4x4 floor) &&
                !(ULS_MeshDraw.AnchorAboveView && anchorFloor == Floors.PointerTop + 1))
            {
                return false;
            }

            matrix = floor * matrix;
            return true;
        }

        return Floors.Drawn(ref matrix);
    }
}
