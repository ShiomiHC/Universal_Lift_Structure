namespace Universal_Lift_Structure;

[StaticConstructorOnStartup]
internal static partial class ULS_ControllerFrame
{
    internal enum EdgeKind : byte
    {
        Exposed,
        Linked,
        Seam
    }

    internal enum CornerKind : byte
    {
        Empty,
        Same,
        Other
    }

    private enum StripEnd
    {
        Miter,
        Flat,
        Concave,
        Notch,
        VConcave
    }

    internal enum ControllerLook : byte
    {
        Manual,
        Auto,
        AutoManual
    }

    internal static bool HasAutoFrame(ControllerLook look) => look != ControllerLook.Manual;

    internal const float FrameWidth = 39f / 256f;

    private const float ManualFrameOuter = 36f / 256f;

    internal static float FrameOuter(bool auto)
    {
        return auto ? FrameWidth : ManualFrameOuter;
    }

    private const int EndKinds = 5;

    private const int RowStripPixels = 44;
    private const int RowPadPixels = 4;
    private const int RowPixels = RowStripPixels + 2 * RowPadPixels;
    private const int SheetPixels = RowPixels * EndKinds * EndKinds;

    private const float PanelX0 = 56f / 256f;
    private const float PanelX1 = 200f / 256f;
    private const float PanelY0 = 5f / 256f;
    private const float PanelY1 = 31f / 256f;

    private const float SeamLift = 0.003f;
    private const float ApronLift = 0.008f;
    private const float FrameLift = 0.012f;
    private const float GlowLift = 0.001f;

    private const float PanelLift = 0.014f;
    private const float LampLift = 0.002f;

    private const float ShaftBandBase = 0.03f;
    private const float PillarBandBase = -0.02f;
    private const float PillarBandSpan = 0.01f;

    internal static float ShaftBandAltitude => AltitudeLayer.Floor.AltitudeFor() + ShaftBandBase;

    private const float WellBandRaise = 0.09f;

    internal static float WellBandAltitude =>
        ULS_LiftPresenter.AnyRestPrintAtZero ? ShaftBandAltitude : ShaftBandAltitude + WellBandRaise;

    private const float ShaftFloorLift = SoftShadowBase + 0.004f;

    private const float SoftShadowBase = 0.1f;

    internal static float SoftShadowAltitude => AltitudeLayer.Floor.AltitudeFor() + SoftShadowBase;

    internal static float PillarBandAltitude(float sink01)
    {
        return AltitudeLayer.Floor.AltitudeFor() + PillarBandBase - sink01 * PillarBandSpan;
    }

    private static float PillarCellAltitude(bool overWater, float pillarSink01)
    {
        return overWater
            ? PillarBandAltitude(SideSinkStepFor(pillarSink01) / (float)SideSinkSteps)
            : ShaftBandAltitude;
    }

    internal static bool OverWaterLook(Building_LiftController controller)
    {
        return Comp_ULS_ControllerDeck.IsWaterVariant(controller);
    }

    internal const float ShaftSeamLift = 0.001f;
    internal const float ShaftFrameLift = 0.002f;
    private const float ShaftApronLift = 0.0015f;
    private const float ShaftGlowLift = 0.003f;
    private const float ShaftPanelLift = 0.004f;

    private static readonly Mesh[,] StripMeshes = new Mesh[4, EndKinds * EndKinds];
    private static readonly Mesh[] PanelMeshes = new Mesh[4];

    static ULS_ControllerFrame()
    {
        Vector3[] verts = new Vector3[4];
        Vector2[] uvs = new Vector2[4];
        int[] tris = { 0, 1, 2, 0, 2, 3 };
        for (int side = 0; side < 4; side++)
        {
            for (int row = 0; row < EndKinds * EndKinds; row++)
            {
                FillStrip(side, (StripEnd)(row / EndKinds), (StripEnd)(row % EndKinds), verts, uvs);
                StripMeshes[side, row] = BuildMesh($"uls_frame_strip_{side}_{row}", verts, uvs, tris);
            }

            FillPanel(side, Vector3.zero, verts, uvs);
            PanelMeshes[side] = BuildMesh($"uls_frame_panel_{side}", verts, uvs, tris);
        }

        BuildDeckUndersideMeshes(verts, uvs, tris);
    }

    private static Mesh BuildMesh(string name, Vector3[] verts, Vector2[] uvs, int[] tris)
    {
        Mesh mesh = ULS_EngineMeshWriter.NewMesh(name);
        ULS_EngineMeshWriter.Write(mesh, verts, tris, uv: uvs);
        return mesh;
    }

    internal static bool TryGetControllerGroupAt(Map map, ULS_ControllerGroupMapComponent comp, IntVec3 from,
        IntVec3 to, out int groupId)
    {
        groupId = 0;
        if (!to.InBounds(map))
        {
            return false;
        }

        if (ModsConfig.OdysseyActive &&
            (map.terrainGrid.FoundationAt(to)?.IsSubstructure ?? false) !=
            (map.terrainGrid.FoundationAt(from)?.IsSubstructure ?? false))
        {
            return false;
        }

        return comp.TryGetGroupIdAt(to, out groupId);
    }

    private static bool TryGetShownControllerGroupAt(Map map, ULS_ControllerGroupMapComponent comp, IntVec3 from,
        IntVec3 to, int askerGroupId, out int groupId)
    {
        if (!TryGetControllerGroupAt(map, comp, from, to, out groupId))
        {
            return false;
        }

        if (!ULS_Utility.TryGetControllerAt(map, to, out Building_LiftController shown))
        {
            return true;
        }

        return PresenceOf(shown, askerGroupId) == Presence.Shown;
    }

    private enum Presence : byte
    {
        Shown,
        Hidden,
        SinkingPillar,
        LoweredAway
    }

    private static Presence PresenceOf(Building_LiftController controller, int askerGroupId)
    {
        ULS_ControllerPaint paint = ULS_ControllerPaint.Of(controller);
        bool otherWater = controller.ControllerGroupId != askerGroupId && Comp_ULS_ControllerDeck.IsWaterVariant(controller);
        if (otherWater && paint.PillarSinking)
        {
            return Presence.SinkingPillar;
        }

        if (!paint.Drawn)
        {
            return otherWater ? Presence.LoweredAway : Presence.Hidden;
        }

        return Presence.Shown;
    }

    internal static bool IsSinkingPillarAt(Map map, IntVec3 cell, int askerGroupId)
    {
        return PresenceAt(map, cell, askerGroupId) == Presence.SinkingPillar;
    }

    private static bool IsVacatedByOtherGroupAt(Map map, IntVec3 cell, int askerGroupId)
    {
        return PresenceAt(map, cell, askerGroupId) is Presence.SinkingPillar or Presence.LoweredAway;
    }

    private static Presence PresenceAt(Map map, IntVec3 cell, int askerGroupId)
    {
        return cell.InBounds(map) && ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller)
            ? PresenceOf(controller, askerGroupId)
            : Presence.Hidden;
    }

    internal static bool HasFrameAt(Map map, IntVec3 from, IntVec3 to, int groupId)
    {
        ULS_ControllerGroupMapComponent comp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        return !TryGetShownControllerGroupAt(map, comp, from, to, groupId, out int other) || other != groupId;
    }

    private static void ClassifyController(Map map, ULS_ControllerGroupMapComponent comp, IntVec3 cell, int groupId,
        Span<EdgeKind> edges, Span<CornerKind> corners)
    {
        for (int i = 0; i < 4; i++)
        {
            IntVec3 neighbor = cell + GenAdj.CardinalDirections[i];
            edges[i] = !TryGetShownControllerGroupAt(map, comp, cell, neighbor, groupId, out int other)
                ? IsVacatedByOtherGroupAt(map, neighbor, groupId) ? EdgeKind.Seam : EdgeKind.Exposed
                : other == groupId ? EdgeKind.Linked
                : EdgeKind.Seam;

            IntVec3 diagonal = neighbor + GenAdj.CardinalDirections[(i + 1) % 4];
            corners[i] = !TryGetShownControllerGroupAt(map, comp, cell, diagonal, groupId, out int diagonalGroup)
                ? CornerKind.Empty
                : diagonalGroup == groupId ? CornerKind.Same
                : CornerKind.Other;
        }
    }

    private static void ClassifyBlueprint(Graphic_Linked graphic, Thing blueprint,
        Span<EdgeKind> edges, Span<CornerKind> corners)
    {
        IntVec3 cell = blueprint.Position;
        for (int i = 0; i < 4; i++)
        {
            IntVec3 neighbor = cell + GenAdj.CardinalDirections[i];
            edges[i] = graphic.ShouldLinkWith(neighbor, blueprint) ? EdgeKind.Linked : EdgeKind.Exposed;
            corners[i] = graphic.ShouldLinkWith(neighbor + GenAdj.CardinalDirections[(i + 1) % 4], blueprint)
                ? CornerKind.Same
                : CornerKind.Empty;
        }
    }

    private static StripEnd EndToward(ReadOnlySpan<EdgeKind> edges, int towards, CornerKind corner)
    {
        if (corner != CornerKind.Empty)
        {
            return corner == CornerKind.Same ? StripEnd.Concave : StripEnd.VConcave;
        }

        if (edges[towards] == EdgeKind.Exposed)
        {
            return StripEnd.Miter;
        }

        return edges[towards] == EdgeKind.Seam ? StripEnd.Notch : StripEnd.Flat;
    }

    internal static void StripEnds(ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners, int side,
        out int start, out int end)
    {
        int row = StripRow(edges, corners, side);
        start = row / EndKinds;
        end = row % EndKinds;
    }

    internal static void Classify(Map map, IntVec3 cell, int groupId, Span<EdgeKind> edges, Span<CornerKind> corners)
    {
        ClassifyController(map, map.GetComponent<ULS_ControllerGroupMapComponent>(), cell, groupId, edges, corners);
    }

    internal static int SeamEdgeMask(Map map, IntVec3 cell, int groupId)
    {
        Span<EdgeKind> edges = stackalloc EdgeKind[4];
        Span<CornerKind> corners = stackalloc CornerKind[4];
        Classify(map, cell, groupId, edges, corners);
        return MaskWhere(edges, EdgeKind.Seam, EdgeKind.Seam);
    }

    internal static int SeamCornerMask(Map map, IntVec3 cell, int groupId, ReadOnlySpan<EdgeKind> edges,
        ReadOnlySpan<CornerKind> corners)
    {
        int mask = 0;
        for (int c = 0; c < 4; c++)
        {
            int next = (c + 1) % 4;
            if (edges[c] == EdgeKind.Linked && edges[next] == EdgeKind.Linked && corners[c] != CornerKind.Same &&
                (corners[c] == CornerKind.Other || IsVacatedByOtherGroupAt(map,
                    cell + GenAdj.CardinalDirections[c] + GenAdj.CardinalDirections[next], groupId)))
            {
                mask |= 1 << c;
            }
        }

        return mask;
    }

    private static void SeamMaterials(Map map, IntVec3 cell, int groupId, ReadOnlySpan<EdgeKind> edges,
        ReadOnlySpan<CornerKind> corners, in ControllerMaterials materials, out Material seam, out Material seamCorner)
    {
        int edgeMask = MaskWhere(edges, EdgeKind.Seam, EdgeKind.Seam);
        int cornerMask = SeamCornerMask(map, cell, groupId, edges, corners);
        seam = edgeMask == 0
            ? null
            : MaterialAtlasPool.SubMaterialFromAtlas(materials.seamAtlas, (LinkDirections)edgeMask);
        seamCorner = cornerMask == 0
            ? null
            : MaterialAtlasPool.SubMaterialFromAtlas(materials.seamCornerAtlas, (LinkDirections)cornerMask);
    }

    private static int StripRow(ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners, int side)
    {
        int ccw = (side + 3) % 4;
        int cw = (side + 1) % 4;
        StripEnd start = EndToward(edges, ccw, corners[ccw]);
        StripEnd end = EndToward(edges, cw, corners[side]);
        return (int)start * EndKinds + (int)end;
    }

    internal static (float start, float end) StripSpanAtMidline(ReadOnlySpan<EdgeKind> edges,
        ReadOnlySpan<CornerKind> corners, int side)
    {
        int ccw = (side + 3) % 4;
        int cw = (side + 1) % 4;
        float scale = FrameMidline / FrameWidth;
        float start = OuterStartX(EndToward(edges, ccw, corners[ccw])) * scale;
        float end = 1f - OuterStartX(EndToward(edges, cw, corners[side])) * scale;
        return (start, end);
    }

    private static Mesh StripMeshFor(ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners, int side)
    {
        return StripMeshes[side, StripRow(edges, corners, side)];
    }

    private static int MaskWhere(ReadOnlySpan<EdgeKind> edges, EdgeKind a, EdgeKind b)
    {
        int mask = 0;
        for (int i = 0; i < 4; i++)
        {
            if (edges[i] == a || edges[i] == b)
            {
                mask |= 1 << i;
            }
        }

        return mask;
    }

    internal static bool IsAutoLook(Map map, Building_LiftController controller)
    {
        return ResolveLook(map, map.GetComponent<ULS_ControllerGroupMapComponent>(), controller.def,
            controller.ControllerGroupId, out _, out _) is ControllerLook.Auto or ControllerLook.AutoManual;
    }

    internal static ControllerLook ResolveLook(Map map, ULS_ControllerGroupMapComponent comp, ThingDef controllerDef,
        int groupId, out int colorSlot, out bool usable)
    {
        usable = comp.IsGroupUsable(groupId);
        colorSlot = -1;
        if (!ULS_AutoGroupUtility.IsAutoControllerDef(controllerDef))
        {
            return ControllerLook.Manual;
        }

        ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoComp.TryGetGroupKind(groupId, out ULS_PassageGroupKind kind) && kind == ULS_PassageGroupKind.Manual)
        {
            return ControllerLook.AutoManual;
        }

        if (!autoComp.TryGetGroupFilterView(groupId, out ULS_GroupFilterView view))
        {
            usable = false;
            return ControllerLook.Auto;
        }

        colorSlot = view.colorSlot;
        return ControllerLook.Auto;
    }

    internal readonly struct ControllerMaterials
    {
        internal readonly Material frame;
        internal readonly Material panel;
        internal readonly Material seamAtlas;
        internal readonly Material seamCornerAtlas;

        internal ControllerMaterials(Material frame, Material panel, Material seamAtlas, Material seamCornerAtlas)
        {
            this.seamCornerAtlas = seamCornerAtlas;
            this.frame = frame;
            this.panel = panel;
            this.seamAtlas = seamAtlas;
        }

        internal ControllerMaterials OverWater()
        {
            return new ControllerMaterials(ULS_LiftPresenter.ForOverWater(frame), ULS_LiftPresenter.ForOverWater(panel),
                ULS_LiftPresenter.ForOverWater(seamAtlas), ULS_LiftPresenter.ForOverWater(seamCornerAtlas));
        }
    }

    internal static ControllerMaterials MaterialsFor(ControllerLook look, bool usable)
    {
        return look == ControllerLook.Manual
            ? new ControllerMaterials(ULS_Materials.ControllerFrame,
                usable ? ULS_Materials.ControllerPanelManual : ULS_Materials.ControllerPanelOff,
                ULS_Materials.ControllerSeamAtlas, ULS_Materials.ControllerSeamCornerAtlas)
            : new ControllerMaterials(ULS_Materials.ControllerFrameAuto,
                look == ControllerLook.AutoManual && usable
                    ? ULS_Materials.ControllerPanelManual
                    : ULS_Materials.ControllerPanelOff,
                ULS_Materials.ControllerSeamAtlasAuto, ULS_Materials.ControllerSeamCornerAtlasAuto);
    }

    internal static ULS_Materials.ControllerIndicators IndicatorsFor(ControllerLook look, int colorSlot,
        bool usable, bool lit, bool switching = false)
    {
        if (usable && switching)
        {
            var bands = IndicatorsFor(look, colorSlot, true, lit);
            var lamps = IndicatorsFor(look, colorSlot, true, true);
            return new ULS_Materials.ControllerIndicators(bands.bandHalo, bands.bandCore,
                SectionLayer_ULS_ControllerGlow.WarningLight(lamps.lampHalo),
                SectionLayer_ULS_ControllerGlow.WarningLight(lamps.lampFace),
                SectionLayer_ULS_ControllerGlow.WarningLight(lamps.lampHighlight));
        }

        if (!usable)
        {
            return default;
        }

        if (look != ControllerLook.Auto)
        {
            return lit ? ULS_Materials.ControllerIndicatorsManualLit : default;
        }

        if (!lit)
        {
            return ULS_Materials.AutoIdle(colorSlot);
        }

        return ULS_LiftPresenter.SoftBandGlow
            ? ULS_Materials.AutoLitSoft(colorSlot)
            : ULS_Materials.AutoLit(colorSlot);
    }

    private static bool IsGroupLit(Map map, ULS_ControllerGroupMapComponent comp, ControllerLook look, int groupId,
        bool usable)
    {
        if (!usable)
        {
            return false;
        }

        return look != ControllerLook.Auto
            ? comp.LiftRuns.HasActiveLiftInGroup(groupId)
            : map.GetComponent<ULS_AutoGroupMapComponent>().IsGroupSensing(groupId);
    }

    private static void EmitBandGlow(SectionLayer layer, ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners,
        Vector3 origin, in ULS_Materials.ControllerIndicators indicators, in PillarClip clip = default)
    {
        if (indicators.bandHalo != null)
        {
            EmitBandLayer(layer, edges, corners, origin, indicators.bandHalo, clip);
        }

        EmitBandLayer(layer, edges, corners, origin, indicators.bandCore, clip);
    }

    private static void EmitBandLayer(SectionLayer layer, ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners,
        Vector3 origin, Material material, in PillarClip clip)
    {
        for (int side = 0; side < 4; side++)
        {
            if (edges[side] == EdgeKind.Exposed)
            {
                Emit(layer, Clipped(StripMeshFor(edges, corners, side), clip), origin, material);
            }
        }
    }

    private static void EmitLamp(SectionLayer layer, Mesh mesh, Vector3 origin,
        in ULS_Materials.ControllerIndicators indicators)
    {
        Emit(layer, mesh, origin, indicators.lampHalo);
        Emit(layer, mesh, origin, indicators.lampFace);
        Emit(layer, mesh, origin, indicators.lampHighlight);
    }

    private static Vector3 Place(int side, float x, float y, Vector3 origin)
    {
        float a = x - 0.5f;
        float b = 0.5f + y;
        return side switch
        {
            0 => new Vector3(origin.x + a, origin.y, origin.z + b),
            1 => new Vector3(origin.x + b, origin.y, origin.z - a),
            2 => new Vector3(origin.x - a, origin.y, origin.z - b),
            _ => new Vector3(origin.x - b, origin.y, origin.z + a)
        };
    }

    private static float OuterStartX(StripEnd end)
    {
        return end switch
        {
            StripEnd.Miter => -FrameWidth,
            StripEnd.Concave or StripEnd.VConcave => FrameWidth,
            _ => 0f
        };
    }

    private static float StripU(float x)
    {
        return (x + FrameWidth) / (1f + 2f * FrameWidth);
    }

    private static float StripV(int row, float y)
    {
        float pixel = row * RowPixels + RowPadPixels + (FrameWidth - y) / FrameWidth * RowStripPixels;
        return 1f - pixel / SheetPixels;
    }

    private static void FillStrip(int side, StripEnd start, StripEnd end, Vector3[] verts, Vector2[] uvs)
    {
        Vector3 origin = Vector3.zero;
        int row = (int)start * EndKinds + (int)end;
        float outerStart = OuterStartX(start);
        float outerEnd = 1f - OuterStartX(end);

        verts[0] = Place(side, 0f, 0f, origin);
        verts[1] = Place(side, outerStart, FrameWidth, origin);
        verts[2] = Place(side, outerEnd, FrameWidth, origin);
        verts[3] = Place(side, 1f, 0f, origin);

        uvs[0] = new Vector2(StripU(0f), StripV(row, 0f));
        uvs[1] = new Vector2(StripU(outerStart), StripV(row, FrameWidth));
        uvs[2] = new Vector2(StripU(outerEnd), StripV(row, FrameWidth));
        uvs[3] = new Vector2(StripU(1f), StripV(row, 0f));
    }

    private static void FillPanel(int side, Vector3 origin, Vector3[] verts, Vector2[] uvs)
    {
        verts[0] = Place(side, PanelX0, PanelY0, origin);
        verts[1] = Place(side, PanelX0, PanelY1, origin);
        verts[2] = Place(side, PanelX1, PanelY1, origin);
        verts[3] = Place(side, PanelX1, PanelY0, origin);

        uvs[0] = new Vector2(0f, 0f);
        uvs[1] = new Vector2(0f, 1f);
        uvs[2] = new Vector2(1f, 1f);
        uvs[3] = new Vector2(1f, 0f);
    }

    private static readonly Vector3[] printVerts = new Vector3[4];
    private static readonly Vector2[] printUvs = new Vector2[4];

    private static void PrintQuad(SectionLayer layer, Material material, Vector3[] verts, Vector2[] uvs)
    {
        LayerSubMesh subMesh = layer.GetSubMesh(material);
        int count = subMesh.verts.Count;
        for (int i = 0; i < 4; i++)
        {
            subMesh.verts.Add(verts[i]);
            subMesh.uvs.Add(new Vector3(uvs[i].x, uvs[i].y, 0f));
            subMesh.colors.Add(new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue));
        }

        subMesh.tris.Add(count);
        subMesh.tris.Add(count + 1);
        subMesh.tris.Add(count + 2);
        subMesh.tris.Add(count);
        subMesh.tris.Add(count + 2);
        subMesh.tris.Add(count + 3);
    }

    private static void PrintStrips(SectionLayer layer, Vector3 cellCenter, ReadOnlySpan<EdgeKind> edges,
        ReadOnlySpan<CornerKind> corners, Material frameMaterial)
    {
        Vector3 origin = cellCenter + new Vector3(0f, FrameLift, 0f);
        for (int side = 0; side < 4; side++)
        {
            if (edges[side] != EdgeKind.Exposed)
            {
                continue;
            }

            ULS_LayerPrint.PrintMesh(layer, frameMaterial, StripMeshFor(edges, corners, side), origin);
        }
    }

    internal static void PrintController(SectionLayer layer, Building_LiftController controller,
        Graphic_Linked graphic)
    {
        foreach (IntVec3 cell in controller.OccupiedRect())
        {
            PrintControllerCell(layer, controller, graphic, cell);
        }
    }

    private static void PrintControllerCell(SectionLayer layer, Building_LiftController controller,
        Graphic_Linked graphic, IntVec3 cell)
    {
        Map map = controller.Map;
        ULS_ControllerGroupMapComponent comp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        int groupId = controller.ControllerGroupId;

        Span<EdgeKind> edges = stackalloc EdgeKind[4];
        Span<CornerKind> corners = stackalloc CornerKind[4];
        ClassifyController(map, comp, cell, groupId, edges, corners);

        CellPrint print = StaticCellPrint(map, comp, controller, cell, edges, corners);
        if (ULS_LiftPresenter.PrintControllerModel(layer, controller, cell, print))
        {
            return;
        }

        bool overWater = print.overWater;
        ControllerMaterials materials = MaterialsFor(print.look, print.usable);
        if (overWater)
        {
            materials = materials.OverWater();
        }

        Vector3 center = new Vector3(cell.x + 0.5f, ULS_LiftPresenter.RestPrintBase, cell.z + 0.5f);
        bool shaftOpen = print.shaftOpen;
        bool covered = print.covered;
        bool panelHere = print.panelSide >= 0;
        int panelSide = print.panelSide;

        Material inlayAtlas = shaftOpen
            ? ULS_LiftPresenter.For(controller.AttachedLiftRun).ShaftFloorAtlas
            : covered
                ? ULS_Materials.ControllerCoverAtlas
                : ULS_Materials.AtRestQueue(graphic.SubGraphic.MatSingleFor(controller));
        if (inlayAtlas != null)
        {
            LinkDirections inlayLinks =
                (LinkDirections)MaskWhere(edges, EdgeKind.Linked, shaftOpen ? EdgeKind.Linked : EdgeKind.Seam);
            Printer_Plane.PrintPlane(layer, shaftOpen ? center + new Vector3(0f, ShaftFloorLift, 0f) : center, Vector2.one,
                MaterialAtlasPool.SubMaterialFromAtlas(OverWater(inlayAtlas, overWater), inlayLinks));
        }

        SeamMaterials(map, cell, groupId, edges, corners, materials, out Material seam, out Material seamCorner);
        if (seam != null)
        {
            Printer_Plane.PrintPlane(layer, center + new Vector3(0f, SeamLift, 0f), Vector2.one, seam);
        }

        if (seamCorner != null)
        {
            Printer_Plane.PrintPlane(layer, center + new Vector3(0f, SeamLift, 0f), Vector2.one, seamCorner);
        }

        PrintStrips(layer, center, edges, corners, materials.frame);

        if (panelHere)
        {
            FillPanel(panelSide, center + new Vector3(0f, PanelLift, 0f), printVerts, printUvs);
            PrintQuad(layer, materials.panel, printVerts, printUvs);
        }
    }

    private static CellPrint StaticCellPrint(Map map, ULS_ControllerGroupMapComponent comp,
        Building_LiftController controller, IntVec3 cell, ReadOnlySpan<EdgeKind> edges,
        ReadOnlySpan<CornerKind> corners)
    {
        int groupId = controller.ControllerGroupId;
        ControllerLook look = ResolveLook(map, comp, controller.def, groupId, out int colorSlot,
            out bool usable);
        bool inFlight = ULS_ControllerPaint.Of(controller).InFlight;
        bool shaftOpen = inFlight && !controller.IsInPillarSegment;
        bool covered = inFlight || controller.PresentedPhase != ULS_LiftPhase.Raised;
        bool panelHere = comp.TryGetPanelPlacement(groupId, out IntVec3 panelCell, out int panelSide) &&
                         panelCell == cell;
        return new CellPrint(edges, corners, look, colorSlot, usable, OverWaterLook(controller), shaftOpen,
            covered, panelHere ? panelSide : -1, IsGroupLit(map, comp, look, groupId, usable));
    }

    internal readonly ref struct CellPrint
    {
        internal readonly ReadOnlySpan<EdgeKind> edges;
        internal readonly ReadOnlySpan<CornerKind> corners;
        internal readonly ControllerLook look;
        internal readonly int colorSlot;
        internal readonly bool usable;
        internal readonly bool overWater;
        internal readonly bool shaftOpen;
        internal readonly bool covered;
        internal readonly int panelSide;
        internal readonly bool groupLit;

        internal bool lit => panelSide >= 0 && groupLit;

        internal CellPrint(ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners, ControllerLook look,
            int colorSlot, bool usable, bool overWater, bool shaftOpen, bool covered,
            int panelSide, bool groupLit)
        {
            this.edges = edges;
            this.corners = corners;
            this.look = look;
            this.colorSlot = colorSlot;
            this.usable = usable;
            this.overWater = overWater;
            this.shaftOpen = shaftOpen;
            this.covered = covered;
            this.panelSide = panelSide;
            this.groupLit = groupLit;
        }
    }

    internal delegate void CellPrintSink(Building_LiftController controller, IntVec3 cell, in CellPrint print);

    internal static void ResolvePillarCellPrint(Map map, IntVec3 cell, int groupId, CellPrintSink sink)
    {
        if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
        {
            return;
        }

        ULS_ControllerGroupMapComponent comp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        Span<EdgeKind> edges = stackalloc EdgeKind[4];
        Span<CornerKind> corners = stackalloc CornerKind[4];
        ClassifyController(map, comp, cell, groupId, edges, corners);
        ControllerLook look = ResolveLook(map, comp, controller.def, groupId, out int colorSlot,
            out bool usable);
        bool panelHere = comp.TryGetPanelPlacement(groupId, out IntVec3 panelCell, out int panelSide) &&
                         panelCell == cell;
        CellPrint print = new CellPrint(edges, corners, look, colorSlot, usable, OverWaterLook(controller),
            shaftOpen: false, covered: true, panelHere ? panelSide : -1,
            IsGroupLit(map, comp, look, groupId, usable));
        sink(controller, cell, print);
    }

    internal static Material OverWater(Material material, bool overWater)
    {
        return overWater ? ULS_LiftPresenter.ForOverWater(material) : material;
    }

    internal static void PrintBlueprint(SectionLayer layer, Thing blueprint, Graphic_Linked graphic)
    {
        Span<EdgeKind> edges = stackalloc EdgeKind[4];
        Span<CornerKind> corners = stackalloc CornerKind[4];
        ClassifyBlueprint(graphic, blueprint, edges, corners);

        Material inlayAtlas = graphic.SubGraphic.MatSingleFor(blueprint);
        Vector3 center = blueprint.TrueCenter();
        Printer_Plane.PrintPlane(layer, center, Vector2.one,
            MaterialAtlasPool.SubMaterialFromAtlas(inlayAtlas,
                (LinkDirections)MaskWhere(edges, EdgeKind.Linked, EdgeKind.Linked)));

        MaterialRequest request = new MaterialRequest(ULS_Materials.ControllerFrameBlueprintTexture,
            inlayAtlas.shader, inlayAtlas.color)
        {
            renderQueue = inlayAtlas.renderQueue
        };
        PrintStrips(layer, center, edges, corners, MaterialPool.MatFrom(request));
    }

    internal static void DrawPillarCell(Map map, IntVec3 cell, int shaftGroupId, float pillarSink01)
    {
        ULS_ControllerGroupMapComponent comp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        Span<EdgeKind> edges = stackalloc EdgeKind[4];
        Span<CornerKind> corners = stackalloc CornerKind[4];
        ClassifyController(map, comp, cell, shaftGroupId, edges, corners);

        bool hasController = ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller);
        bool usable = false;
        int colorSlot = -1;
        ControllerLook look = hasController
            ? ResolveLook(map, comp, controller.def, shaftGroupId, out colorSlot, out usable)
            : ControllerLook.Manual;
        ControllerMaterials materials = MaterialsFor(look, usable);
        bool overWater = hasController && Comp_ULS_ControllerDeck.IsWaterVariant(controller);
        Material inlayAtlas;
        if (hasController && OverWaterLook(controller))
        {
            materials = materials.OverWater();
            inlayAtlas = ULS_LiftPresenter.ForOverWater(ULS_Materials.ControllerCoverAtlas);
        }
        else
        {
            inlayAtlas = ULS_Materials.ControllerCoverAtlas;
        }

        bool auto = HasAutoFrame(look);
        Vector3 center = cell.ToVector3Shifted();
        int sinkStep = 0;
        float cellAltitude = PillarCellAltitude(overWater, pillarSink01);
        PillarClip clip = default;
        if (overWater)
        {
            bool space = map.generatorDef.renderWorld;
            sinkStep = SideSinkStepFor(pillarSink01);
            center.z -= SideSinkTravelFor(auto, space) * sinkStep / SideSinkSteps;
            clip = ResolvePillarClip(map, cell, shaftGroupId, auto, space, sinkStep);
        }

        Vector3 cellCenter = center;

        center.y = cellAltitude;
        ULS_MeshDraw.Draw(Clipped(MeshPool.plane10, clip), Matrix4x4.TRS(center, Quaternion.identity, Vector3.one),
            MaterialAtlasPool.SubMaterialFromAtlas(inlayAtlas,
                (LinkDirections)MaskWhere(edges, EdgeKind.Linked, EdgeKind.Seam)), ULS_ClipBuffer.None);

        SeamMaterials(map, cell, shaftGroupId, edges, corners, materials, out Material seam, out Material seamCorner);
        center.y = cellAltitude + ShaftSeamLift;
        if (seam != null)
        {
            ULS_MeshDraw.Draw(Clipped(MeshPool.plane10, clip), Matrix4x4.TRS(center, Quaternion.identity, Vector3.one),
                seam, ULS_ClipBuffer.None);
        }

        if (seamCorner != null)
        {
            ULS_MeshDraw.Draw(Clipped(MeshPool.plane10, clip), Matrix4x4.TRS(center, Quaternion.identity, Vector3.one),
                seamCorner, ULS_ClipBuffer.None);
        }

        center.y = cellAltitude + ShaftFrameLift;
        for (int side = 0; side < 4; side++)
        {
            if (edges[side] == EdgeKind.Exposed)
            {
                ULS_MeshDraw.Draw(Clipped(StripMeshFor(edges, corners, side), clip),
                    Matrix4x4.TRS(center, Quaternion.identity, Vector3.one), materials.frame, ULS_ClipBuffer.None);
            }
        }

        bool coverable = hasController && clip.mask == 0;
        if (coverable)
        {
            DrawShaftStripCover(map, controller, cell, cellCenter, cellAltitude);
            DrawPillarPlateCover(map, controller, cell, cellCenter, cellAltitude);
        }

        bool lit = IsGroupLit(map, comp, look, shaftGroupId, usable);
        ULS_Materials.ControllerIndicators indicators = IndicatorsFor(look, colorSlot, usable, lit);
        if (indicators.HasBand && !coverable)
        {
            center.y = cellAltitude + ShaftGlowLift;
            EmitBandGlow(null, edges, corners, center, indicators, clip);
        }

        if (hasController)
        {
            DrawDeckUnderside(map, controller, cell, cellCenter, edges, corners, auto,
                cellAltitude + ShaftApronLift, sinkStep, clip);
        }

        if (!comp.TryGetPanelPlacement(shaftGroupId, out IntVec3 panelCell, out int panelSide))
        {
            panelSide = -1;
        }

        bool panelHere = hasController && panelSide >= 0 && panelCell == cell;
        if (panelHere)
        {
            center.y = cellAltitude + ShaftPanelLift;
            ULS_MeshDraw.Draw(Clipped(PanelMeshes[panelSide], clip),
                Matrix4x4.TRS(center, Quaternion.identity, Vector3.one), materials.panel, ULS_ClipBuffer.None);
        }

        if (indicators.Any && coverable)
        {
            EmitLitIndicators(null, map, cell, edges, corners, cellCenter,
                new IndicatorLifts(cellAltitude + ShaftGlowLift, cellAltitude + ShaftPanelLift + LampLift,
                    cellAltitude + ShaftPanelLift + LampLift + 0.0005f),
                indicators, lit, LitColor(look, colorSlot), panelCell, panelSide);
        }
        else if (indicators.HasLamp && panelHere)
        {
            center.y = cellAltitude + ShaftPanelLift + LampLift;
            EmitLamp(null, Clipped(PanelMeshes[panelSide], clip), center, indicators);
        }
    }

    internal static void PrintGroupIndicators(SectionLayer layer, Building_LiftController controller, IntVec3 cell)
    {
        int groupId = controller.ControllerGroupId;
        if (groupId < 1)
        {
            return;
        }

        Map map = controller.Map;
        ULS_ControllerGroupMapComponent comp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        Span<EdgeKind> edges = stackalloc EdgeKind[4];
        Span<CornerKind> corners = stackalloc CornerKind[4];
        ClassifyController(map, comp, cell, groupId, edges, corners);

        if (ULS_LiftPresenter.PrintControllerModelGlow(layer, controller, cell,
                StaticCellPrint(map, comp, controller, cell, edges, corners)))
        {
            return;
        }

        ControllerLook look = ResolveLook(map, comp, controller.def, groupId, out int colorSlot,
            out bool usable);
        bool lit = IsGroupLit(map, comp, look, groupId, usable);
        bool switching = usable && comp.Intents.ShowTrayWarning(groupId);
        ULS_Materials.ControllerIndicators indicators = IndicatorsFor(look, colorSlot, usable, lit, switching);
        if (!indicators.Any)
        {
            return;
        }

        bool auto = HasAutoFrame(look);
        if (!comp.TryGetPanelPlacement(groupId, out IntVec3 panelCell, out int panelSide))
        {
            panelSide = -1;
        }

        EmitLitIndicators(layer, map, cell, edges, corners,
            new Vector3(cell.x + 0.5f, ULS_LiftPresenter.RestPrintBase, cell.z + 0.5f),
            StaticIndicatorLifts, indicators, lit, LitColor(look, colorSlot), panelCell, panelSide, switching);
    }
}
