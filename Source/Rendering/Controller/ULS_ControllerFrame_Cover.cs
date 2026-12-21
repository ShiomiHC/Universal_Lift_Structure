namespace Universal_Lift_Structure;

internal static partial class ULS_ControllerFrame
{
    internal const float CoverPlateLift = SeamLift + 0.01f + 0.0006f;
    internal const float StaticCoverStripLift = PanelLift + 0.001f;

    internal const float ShaftCoverPlateLift = ShaftApronLift + 0.0004f;
    internal const float ShaftCoverStripLift = ShaftPanelLift + 0.0005f;

    internal static void ClassifyForCover(Map map, IntVec3 cell, int groupId, Span<EdgeKind> edges,
        Span<CornerKind> corners, Span<float> outerStart, Span<float> outerEnd)
    {
        ClassifyController(map, map.GetComponent<ULS_ControllerGroupMapComponent>(), cell, groupId, edges, corners);
        for (int side = 0; side < 4; side++)
        {
            int row = StripRow(edges, corners, side);
            outerStart[side] = OuterStartX((StripEnd)(row / EndKinds));
            outerEnd[side] = 1f - OuterStartX((StripEnd)(row % EndKinds));
        }
    }

    internal static int StripRowOf(ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners, int side)
    {
        return StripRow(edges, corners, side);
    }

    internal static Vector2 StripUv(int row, float x, float y)
    {
        return new Vector2(StripU(x), StripV(row, y));
    }

    internal static Vector3 PlaceOnStrip(int side, float x, float y, Vector3 origin)
    {
        return Place(side, x, y, origin);
    }

    internal static (float from, float to) PanelSpanInCell(int side)
    {
        return side is 0 or 3 ? (PanelX0, PanelX1) : (1f - PanelX1, 1f - PanelX0);
    }

    internal const float FrameMidline = FrameWidth / 2f;

    internal const float LampLineX0 = PanelX0;
    internal const float LampLineX1 = PanelX1;
    internal const float LampLineY = (PanelY0 + PanelY1) / 2f;

    internal static void StripCorners(ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners, int side,
        Vector3[] verts, Vector2[] uvs)
    {
        int row = StripRow(edges, corners, side);
        FillStrip(side, (StripEnd)(row / EndKinds), (StripEnd)(row % EndKinds), verts, uvs);
    }

    internal static void PanelCorners(int side, Vector3[] verts, Vector2[] uvs)
    {
        FillPanel(side, Vector3.zero, verts, uvs);
    }

    internal static int PackShape(ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners)
    {
        int shape = 0;
        for (int i = 0; i < 4; i++)
        {
            shape |= (int)edges[i] << (i * 2);
            shape |= (int)corners[i] << (8 + i * 2);
        }

        return shape;
    }
    internal readonly record struct IndicatorLifts(float glow, float lamp, float halo);

    private static readonly IndicatorLifts StaticIndicatorLifts =
        new IndicatorLifts(FrameLift + GlowLift, PanelLift + LampLift, PanelLift + LampLift + 0.0005f);

    private static void DrawShaftStripCover(Map map, Building_LiftController controller, IntVec3 cell, Vector3 origin,
        float shaftAltitude)
    {
        DrawCoverPart(map, controller, cell, origin, shaftAltitude, ULS_TransitCoverDraw.Part.Strips);
    }

    private static void DrawPillarPlateCover(Map map, Building_LiftController controller, IntVec3 cell, Vector3 origin,
        float shaftAltitude)
    {
        DrawCoverPart(map, controller, cell, origin, shaftAltitude, ULS_TransitCoverDraw.Part.CoverPlate);
    }

    private static void DrawCoverPart(Map map, Building_LiftController controller, IntVec3 cell, Vector3 origin,
        float shaftAltitude, ULS_TransitCoverDraw.Part part)
    {
        Matrix4x4 matrix = Matrix4x4.TRS(new Vector3(origin.x, shaftAltitude, origin.z), Quaternion.identity,
            Vector3.one);
        int count = ULS_TransitCoverDraw.Collect(map, controller, cell, part);
        bool overWater = OverWaterLook(controller);
        for (int i = 0; i < count; i++)
        {
            ULS_MeshDraw.Draw(ULS_TransitCoverDraw.Results[i].mesh, matrix,
                OverWater(ULS_TransitCoverDraw.Results[i].material, overWater), ULS_ClipBuffer.None);
        }
    }

    internal static Color LitColor(ControllerLook look, int colorSlot)
    {
        return look == ControllerLook.Auto ? ULS_TargetColors.ColorOfSlot(colorSlot) : ULS_ControllerPalette.ManualLamp;
    }

    private static void EmitLitIndicators(SectionLayer layer, Map map, IntVec3 cell, ReadOnlySpan<EdgeKind> edges,
        ReadOnlySpan<CornerKind> corners, Vector3 center, in IndicatorLifts lifts,
        in ULS_Materials.ControllerIndicators indicators, bool lit, Color haloColor, IntVec3 panelCell, int panelSide,
        bool switching = false)
    {
        bool lampHere = indicators.HasLamp && panelSide >= 0 && panelCell == cell;
        ULS_ControllerCoverGlow.CellBury bury = ULS_ControllerCoverGlow.Sample(map, cell);
        if (!bury.Any)
        {
            if (indicators.HasBand)
            {
                EmitBandGlow(layer, edges, corners, At(center, lifts.glow), indicators);
            }

            if (lampHere)
            {
                EmitLamp(layer, PanelMeshes[panelSide], At(center, lifts.lamp), indicators);
            }

            return;
        }

        var heat = ULS_ControllerCoverHeat.Of(edges, panelCell, panelSide, usable: true);
        if (lit)
        {
            Mesh halo = ULS_ControllerCoverGlow.HaloMesh(map, bury, edges, corners, indicators.HasBand, heat,
                includeLamp: !switching);
            Emit(layer, halo, At(center, lifts.halo), ULS_ControllerCoverGlow.HaloMaterial(haloColor));
        }

        if (switching && bury.AnyScattering)
        {
            Mesh halo = ULS_ControllerCoverGlow.HaloMesh(map, bury, edges, corners, false, heat);
            Emit(layer, halo, At(center, lifts.halo),
                SectionLayer_ULS_ControllerGlow.WarningLight(ULS_ControllerCoverGlow.HaloMaterial(haloColor)));
        }

        if (indicators.HasBand)
        {
            Mesh line = ULS_ControllerCoverGlow.LineMesh(map, bury, edges, corners, heat);
            if (indicators.bandHalo != null)
            {
                Emit(layer, line, At(center, lifts.glow), indicators.bandHalo);
            }

            Emit(layer, line, At(center, lifts.glow), indicators.bandCore);
        }

        if (lampHere)
        {
            EmitLamp(layer, ULS_ControllerCoverGlow.LampMesh(map, bury, edges, corners, heat), At(center, lifts.lamp),
                indicators);
        }
    }

    private static Vector3 At(Vector3 center, float lift)
    {
        return center + new Vector3(0f, lift, 0f);
    }
}
