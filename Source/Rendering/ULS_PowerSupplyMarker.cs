namespace Universal_Lift_Structure;

[StaticConstructorOnStartup]
internal static class ULS_PowerSupplyMarker
{
    internal const OverlayTypes OverlayType = (OverlayTypes)(1 << 24);

    private const float VanillaOverlayAltStep = 0.03658537f;
    private const int NeedsPowerAltIndex = 2;

    private static readonly Material OverCapacityMat = MaterialPool.MatFrom("UI/Overlays/ULS/PowerOverCapacity",
        ShaderDatabase.MetaOverlay);

    internal static void DrawOverCapacity(Thing thing)
    {
        if (Patch_OverlayDrawer_PowerOverCapacity.Fallback.Missing)
        {
            DrawSelf(thing);
            return;
        }

        thing.Map.overlayDrawer.DrawOverlay(thing, OverlayType);
    }

    internal static void RenderIfMarked(OverlayDrawer drawer, Thing thing, OverlayTypes types)
    {
        if ((types & OverlayType) != 0)
        {
            Patch_OverlayDrawer_PowerOverCapacity.RenderPulsing(drawer, thing, OverCapacityMat, NeedsPowerAltIndex, false);
        }
    }

    private static void DrawSelf(Thing thing)
    {
        Vector3 drawPos = thing.TrueCenter();
        drawPos.y = AltitudeLayer.MetaOverlays.AltitudeFor() + VanillaOverlayAltStep * NeedsPowerAltIndex;

        float pulse = (MathF.Sin((Time.realtimeSinceStartup + 397f * (thing.thingIDNumber % 571)) * 4f) + 1f) * 0.5f;
        Material material = FadedMaterialPool.FadedVersionOf(OverCapacityMat, 0.3f + pulse * 0.7f);
        ULS_MeshDraw.Draw(MeshPool.plane08, drawPos, Quaternion.identity, material);
    }
}
