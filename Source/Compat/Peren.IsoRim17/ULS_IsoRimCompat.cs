using HarmonyLib;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[StaticConstructorOnStartup]
internal static class ULS_IsoRimCompat
{
    internal const string HarmonyId = "shiomi.UniversalLiftStructure.IsoRim";

    private const float OverlayGroundLift = 0.004f;

    private const float GroupOutlineCurtainTrueHeight = 0.3f;

    static ULS_IsoRimCompat()
    {
        ULS_DrawCompatHooks.ProjectMatrix = Project;
        ULS_DrawCompatHooks.SunShadowMeshReplaced = () => SunShadowsSS.ReplacesGround && IsoRimMod.Settings.walls3D;
        ULS_DrawCompatHooks.OverlayAltitude = altOffset => OverlayGroundLift / View3D.Squash + altOffset;
        ULS_DrawCompatHooks.GroupOutlineCurtainHeight = () => View3D.Active ? GroupOutlineCurtainTrueHeight / View3D.Squash : 0f;
        ULS_DrawCompatHooks.LoweredPoseCaptured = ULS_IsoRimLiftPresenter.Instance.figureFreeze.Seal;
        ULS_DrawCompatHooks.CaptureBegin = ULS_IsoRimLiftPresenter.Instance.PrintCapture.BeginCapture;
        ULS_DrawCompatHooks.CaptureEnd = ULS_IsoRimLiftPresenter.Instance.PrintCapture.EndCapture;
        ULS_DrawCompatHooks.OwnDrawBegin = ULS_IsoRimFlatCapture.Begin;
        ULS_DrawCompatHooks.OwnDrawEnd = ULS_IsoRimFlatCapture.End;
        ULS_DrawCompatHooks.UnredirectedDrawOffset = FloorTranslation;
        ULS_LiftPresenter.Register(ULS_IsoRimLiftPresenter.Instance);
        IsoRim.Api.FlyLayer(typeof(SectionLayer_ULS_IsoRimRuinPits));
        IsoRim.Api.FlyLayer(typeof(SectionLayer_ULS_IsoRimShaftWalls));
        ULS_IsoRimHeldLayers.Register();
        ULS_OverhangModelHooks.ModelFootprint = ULS_IsoRimOverhang.ModelFootprint;
        ULS_DrawCompatHooks.DrawOverhangFlash3D = ULS_IsoRimOverhang.DrawFlash;
        new HarmonyLib.Harmony(HarmonyId).PatchAll(typeof(ULS_IsoRimCompat).Assembly);
    }

    internal static float DrawLift;

    private static Vector3 FloorTranslation()
    {
        return DrawHook.floor
            ? new Vector3(DrawHook.floorMatrix.m03, DrawHook.floorMatrix.m13, DrawHook.floorMatrix.m23)
            : Vector3.zero;
    }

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
