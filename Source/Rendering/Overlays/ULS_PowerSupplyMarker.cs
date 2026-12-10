namespace Universal_Lift_Structure;

[StaticConstructorOnStartup]
internal static class ULS_PowerSupplyMarker
{
    internal const OverlayTypes OverlayType = (OverlayTypes)(1 << 24);

    private const int NeedsPowerAltIndex = 2;

    private static readonly Material OverCapacityMat = MaterialPool.MatFrom("UI/Overlays/ULS/PowerOverCapacity",
        ShaderDatabase.MetaOverlay);

    internal static void DrawOverCapacity(Thing thing)
    {
        thing.Map.overlayDrawer.DrawOverlay(thing, OverlayType);
    }

    internal static void RenderIfMarked(OverlayDrawer drawer, Thing thing, OverlayTypes types)
    {
        if ((types & OverlayType) != 0)
        {
            Patch_OverlayDrawer_PowerOverCapacity.RenderPulsing(drawer, thing, OverCapacityMat, NeedsPowerAltIndex, false);
        }
    }
}
