namespace Universal_Lift_Structure;

internal static class ULS_DrawCompatHooks
{
    internal static Func<Graphic_Linked, bool> LinkedPrintsItself;

    internal delegate bool MatrixProjector(ref Matrix4x4 matrix);

    internal static MatrixProjector ProjectMatrix;
    internal static Func<bool> View3DActive;
    internal static Func<bool> StaticView3DActive;

    internal static Func<bool> SunShadowMeshReplaced;

    internal static Func<bool> NorthShadowStrip;

    internal static Func<float, float?> OverlayAltitude;

    internal delegate void LiftIndicatorPlacer(IntVec3 cell, ref Matrix4x4 matrix);

    internal static LiftIndicatorPlacer PlaceLiftIndicator;

    internal static Func<float> GroupOutlineCurtainHeight;

    internal static Func<Building, Rect, bool> DrawOverhangFlash3D;

    internal static Func<Vector3> UnredirectedDrawOffset;

    internal static Func<Thing, bool> HostedDrawBegin;

    internal static Action HostedDrawEnd;

    internal static Func<Building, bool> HeldHostedDraws;

    internal static Action<Building> DrawHeldHosted;

    internal static Action<Pawn> LoweredPoseCaptured;

    internal static Action<SectionLayer, LayerSubMesh> HeldSunShadowAppend;

    internal static Action<ULS_GroupLiftRun, Thing> CaptureBegin;

    internal static Action CaptureEnd;

    internal static Action OwnDrawBegin;

    internal static Action OwnDrawEnd;

    internal static Func<SectionLayer, bool?> HeldSunShadowShouldDraw;
}
