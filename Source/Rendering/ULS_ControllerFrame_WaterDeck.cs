namespace Universal_Lift_Structure;

internal static partial class ULS_ControllerFrame
{
    private const int SideEndKinds = 4;
    private const float SideRowDepth = 352f / 256f;

    private const float SideFaceLength = 96f / 256f;
    private const float SideSpaceCut = 154f / 256f;

    private const int SideSinkSteps = 32;

    private static readonly float SideAltitude = AltitudeLayer.TerrainScatter.AltitudeFor() + 0.01f;

    private static readonly float SeamSideAltitude = AltitudeLayer.TerrainScatter.AltitudeFor() - 0.005f;

    private enum SidePart
    {
        West,
        Front,
        East
    }

    private const int SideParts = 3;

    private static readonly Mesh[,,] SideMeshes = new Mesh[2, SideEndKinds * SideEndKinds, SideParts];

    private static readonly Mesh[,,] SeamSideMeshes = new Mesh[2, SideParts, 2];
    private const float SeamSideRise = 12f / 256f;
    private static readonly Mesh[,] SeamCapMeshes = new Mesh[2, 2];

    private static Mesh BridgePropsMesh;

    private const float SeamCapDepth = 6f / 256f;
    private const float SeamCapVdRatio = 14f / 32f;

    private const float SeamCapSlant = 14f / 9f;

    private enum SeamPart : byte
    {
        None,
        Flat,
        Raised
    }

    private static void BuildDeckUndersideMeshes(Vector3[] verts, Vector2[] uvs, int[] tris)
    {
        verts[0] = new Vector3(-0.5f, 0f, -1.5f);
        verts[1] = new Vector3(-0.5f, 0f, -0.5f);
        verts[2] = new Vector3(0.5f, 0f, -0.5f);
        verts[3] = new Vector3(0.5f, 0f, -1.5f);
        uvs[0] = new Vector2(0f, 0f);
        uvs[1] = new Vector2(0f, 1f);
        uvs[2] = new Vector2(1f, 1f);
        uvs[3] = new Vector2(1f, 0f);
        BridgePropsMesh = BuildMesh("uls_waterdeck_bridge_props", verts, uvs, tris);

        for (int auto = 0; auto < 2; auto++)
        {
            for (int row = 0; row < SideEndKinds * SideEndKinds; row++)
            {
                for (int part = 0; part < SideParts; part++)
                {
                    if (FillSide(auto == 1, row, (SidePart)part, verts, uvs))
                    {
                        SideMeshes[auto, row, part] =
                            BuildMesh($"uls_waterdeck_side_{auto}_{row}_{part}", verts, uvs, tris);
                    }
                }
            }
        }

        for (int auto = 0; auto < 2; auto++)
        {
            for (int part = 0; part < SideParts; part++)
            {
                for (int raised = 0; raised < 2; raised++)
                {
                    FillSeamSide(auto == 1, (SidePart)part, raised == 1, verts, uvs);
                    SeamSideMeshes[auto, part, raised] =
                        BuildMesh($"uls_waterdeck_side_seam_{auto}_{part}_{raised}", verts, uvs, tris);
                }
            }

            for (int east = 0; east < 2; east++)
            {
                FillSeamCap(auto == 1, east == 1, verts, uvs);
                SeamCapMeshes[auto, east] = BuildMesh($"uls_waterdeck_seam_cap_{auto}_{east}", verts, uvs, tris);
            }
        }
    }

    private static void FillSeamSide(bool auto, SidePart part, bool raised, Vector3[] verts, Vector2[] uvs)
    {
        float outer = FrameOuter(auto);
        (float x0, float x1) = part switch
        {
            SidePart.West => (-outer, 0f),
            SidePart.East => (1f, 1f + outer),
            _ => (0f, 1f)
        };
        const float edge = -0.5f;
        float rise = raised ? SeamSideRise : 0f;
        float vTop = raised ? 1f : SideRowDepth / (SideRowDepth + SeamSideRise);
        verts[0] = new Vector3(-0.5f + x0, 0f, edge - SideRowDepth);
        verts[1] = new Vector3(-0.5f + x0, 0f, edge + rise);
        verts[2] = new Vector3(-0.5f + x1, 0f, edge + rise);
        verts[3] = new Vector3(-0.5f + x1, 0f, edge - SideRowDepth);
        uvs[0] = new Vector2(StripU(x0), 0f);
        uvs[1] = new Vector2(StripU(x0), vTop);
        uvs[2] = new Vector2(StripU(x1), vTop);
        uvs[3] = new Vector2(StripU(x1), 0f);
    }

    private static void FillSeamCap(bool auto, bool east, Vector3[] verts, Vector2[] uvs)
    {
        float span = FrameOuter(auto) * (1f - SeamCapVdRatio);
        float slant = SeamCapDepth * SeamCapSlant;
        float x0 = east ? 1f : -span;
        float x1 = east ? 1f + span : 0f;
        const float edge = -0.5f;
        verts[0] = new Vector3(-0.5f + x0 + (east ? 0f : slant), 0f, edge - SeamCapDepth);
        verts[1] = new Vector3(-0.5f + x0, 0f, edge);
        verts[2] = new Vector3(-0.5f + x1, 0f, edge);
        verts[3] = new Vector3(-0.5f + x1 - (east ? slant : 0f), 0f, edge - SeamCapDepth);
        uvs[0] = new Vector2(0f, 0f);
        uvs[1] = new Vector2(0f, 1f);
        uvs[2] = new Vector2(1f, 1f);
        uvs[3] = new Vector2(1f, 0f);
    }

    private struct DeckUnderside
    {
        private byte overWater;
        private byte sides;
        private byte caps;
        private ushort seams;

        internal readonly bool OverWater(int side) => (overWater & (1 << side)) != 0;
        internal readonly bool Side(SidePart part) => (sides & (1 << (int)part)) != 0;
        internal readonly SeamPart Seam(SidePart part) => (SeamPart)((seams >> (2 * (int)part)) & 3);
        internal readonly bool Cap(int end) => (caps & (1 << end)) != 0;

        internal void SetOverWater(int side, bool on) => overWater = Set(overWater, side, on);
        internal void SetSide(SidePart part, bool on) => sides = Set(sides, (int)part, on);
        internal void SetSeam(SidePart part, SeamPart kind) => seams |= (ushort)((int)kind << (2 * (int)part));
        internal void SetCap(int end, bool on) => caps = Set(caps, end, on);

        private static byte Set(byte bits, int index, bool on) => on ? (byte)(bits | (1 << index)) : bits;
    }

    internal static bool HasDeckUnderside(Map map, Building_LiftController controller, IntVec3 cell)
    {
        return Comp_ULS_ControllerDeck.IsWaterVariant(controller) ||
               map.terrainGrid.TopTerrainAt(cell).exposesToVacuum;
    }

    private static bool ResolveDeckUnderside(Map map, Building_LiftController controller, IntVec3 cell,
        ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners, out DeckUnderside under)
    {
        under = default;
        if (!HasDeckUnderside(map, controller, cell) ||
            map.terrainGrid.FoundationAt(cell) != ULS_TerrainDefOf.ULS_LiftBase)
        {
            return false;
        }

        int groupId = controller.ControllerGroupId;
        for (int side = 0; side < 4; side++)
        {
            under.SetOverWater(side, edges[side] == EdgeKind.Exposed &&
                                     IsOpenWater(map, cell + GenAdj.CardinalDirections[side], groupId));
        }

        IntVec3 southCell = cell + IntVec3.South;
        bool southOpen = edges[2] == EdgeKind.Exposed && !(southCell.InBounds(map) && !under.OverWater(2) &&
                                                         map.terrainGrid.FoundationAt(southCell) == null);
        bool seam = edges[2] == EdgeKind.Seam && IsVacatedByOtherGroupAt(map, southCell, groupId);
        under.SetSide(SidePart.Front, under.OverWater(2));
        under.SetSeam(SidePart.Front, seam ? SeamPart.Raised : SeamPart.None);
        for (int end = 0; end < 2; end++)
        {
            SidePart part = end == 0 ? SidePart.West : SidePart.East;
            int side = end == 0 ? 3 : 1;
            IntVec3 beside = cell + GenAdj.CardinalDirections[side];
            IntVec3 diagonal = beside + IntVec3.South;
            bool exposed = edges[side] == EdgeKind.Exposed;
            under.SetSide(part, southOpen && exposed && IsOpenWater(map, diagonal, groupId));

            SeamPart seamPart = !(seam && exposed && IsWaterOrVacated(map, diagonal, groupId))
                ? SeamPart.None
                : IsWaterOrVacated(map, beside, groupId) ? SeamPart.Raised : SeamPart.Flat;
            under.SetSeam(part, seamPart);
            under.SetCap(end, seam && exposed && corners[end == 0 ? 2 : 1] == CornerKind.Empty &&
                              seamPart == SeamPart.None);
        }

        return true;
    }

    private static bool IsWaterOrVacated(Map map, IntVec3 cell, int groupId)
    {
        return IsOpenWater(map, cell, groupId) || IsVacatedByOtherGroupAt(map, cell, groupId);
    }

    private static Material SideMaterial(Map map, bool auto)
    {
        return ULS_Materials.WaterDeckSide[ULS_Materials.WaterDeckSideIndex(auto, map.generatorDef.renderWorld)];
    }

    private static int SideEndClass(StripEnd end)
    {
        return end switch
        {
            StripEnd.Miter => 0,
            StripEnd.Flat => 1,
            StripEnd.Notch => 2,
            _ => 3
        };
    }

    private static int SideRow(ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners)
    {
        int row = StripRow(edges, corners, 2);
        return SideEndClass((StripEnd)(row / EndKinds)) * SideEndKinds + SideEndClass((StripEnd)(row % EndKinds));
    }

    private static float SideEndExtent(int endClass, bool auto)
    {
        return endClass switch
        {
            0 => FrameWidth,
            3 => -FrameOuter(auto),
            _ => 0f
        };
    }

    private static bool SidePartRange(bool auto, int row, SidePart part, out float x0, out float x1)
    {
        int west = row % SideEndKinds;
        int east = row / SideEndKinds;
        x0 = 0f;
        x1 = 0f;
        switch (part)
        {
            case SidePart.West:
                x0 = -SideEndExtent(west, auto);
                return west == 0;
            case SidePart.East:
                x0 = 1f;
                x1 = 1f + SideEndExtent(east, auto);
                return east == 0;
            default:
                x0 = west == 0 ? 0f : -SideEndExtent(west, auto);
                x1 = east == 0 ? 1f : 1f + SideEndExtent(east, auto);
                return true;
        }
    }

    private static bool FillSide(bool auto, int row, SidePart part, Vector3[] verts, Vector2[] uvs)
    {
        if (!SidePartRange(auto, row, part, out float x0, out float x1))
        {
            return false;
        }

        const float top = -0.5f;
        float vTop = 1f - (float)row / (SideEndKinds * SideEndKinds);
        float vBottom = 1f - (float)(row + 1) / (SideEndKinds * SideEndKinds);
        verts[0] = new Vector3(-0.5f + x0, 0f, top - SideRowDepth);
        verts[1] = new Vector3(-0.5f + x0, 0f, top);
        verts[2] = new Vector3(-0.5f + x1, 0f, top);
        verts[3] = new Vector3(-0.5f + x1, 0f, top - SideRowDepth);
        uvs[0] = new Vector2(StripU(x0), vBottom);
        uvs[1] = new Vector2(StripU(x0), vTop);
        uvs[2] = new Vector2(StripU(x1), vTop);
        uvs[3] = new Vector2(StripU(x1), vBottom);
        return true;
    }

    internal static void PrintDeckUnderside(SectionLayer layer, Building_LiftController controller, IntVec3 cell)
    {
        Map map = controller.Map;
        Span<EdgeKind> edges = stackalloc EdgeKind[4];
        Span<CornerKind> corners = stackalloc CornerKind[4];
        ClassifyController(map, map.GetComponent<ULS_ControllerGroupMapComponent>(), cell,
            controller.ControllerGroupId, edges, corners);
        if (!ResolveDeckUnderside(map, controller, cell, edges, corners, out DeckUnderside under))
        {
            return;
        }

        Vector3 center = cell.ToVector3Shifted();
        EmitDeckUnderside(layer, map, in under, edges, corners, ULS_AutoGroupUtility.IsAutoControllerDef(controller.def), center,
            ULS_LiftPresenter.RestPrintBase + ApronLift, 0, default, Comp_ULS_ControllerDeck.IsWaterVariant(controller));
    }

    internal static void PrintHiddenDeckUnderside(SectionLayer layer, Building_LiftController controller, IntVec3 cell)
    {
        Map map = controller.Map;
        if (!ULS_LiftPresenter.FlatDeckSides || !HiddenDeckFrontAt(map, controller, cell))
        {
            return;
        }

        IntVec3 east = cell + IntVec3.East;
        bool loop = ULS_Utility.TryGetControllerAt(map, east, out Building_LiftController eastController) &&
                    HiddenDeckPropsAt(map, eastController, east);
        TerrainDef bridge = TerrainDefOf.HeavyBridge;
        Graphic graphic = map.generatorDef.renderWorld
            ? loop ? bridge.spaceBridgePropsLoopGraphic : bridge.spaceBridgePropsRightGraphic
            : loop ? bridge.bridgePropsLoopGraphic : bridge.bridgePropsRightGraphic;
        Emit(layer, BridgePropsMesh, new Vector3(cell.x + 0.5f, SideAltitude, cell.z + 0.5f),
            OverWater(graphic.MatSingle, Comp_ULS_ControllerDeck.IsWaterVariant(controller)));
    }

    private static bool HiddenDeckPropsAt(Map map, Building_LiftController controller, IntVec3 cell)
    {
        ULS_ControllerPaint paint = ULS_ControllerPaint.Of(controller);
        return !paint.StaticPrinted && !paint.InFlight && HiddenDeckFrontAt(map, controller, cell);
    }

    private static bool HiddenDeckFrontAt(Map map, Building_LiftController controller, IntVec3 cell)
    {
        Span<EdgeKind> edges = stackalloc EdgeKind[4];
        Span<CornerKind> corners = stackalloc CornerKind[4];
        ClassifyController(map, map.GetComponent<ULS_ControllerGroupMapComponent>(), cell,
            controller.ControllerGroupId, edges, corners);
        return ResolveDeckUnderside(map, controller, cell, edges, corners, out DeckUnderside under) &&
               under.Side(SidePart.Front);
    }

    private static Material SeamSideMaterial(Map map, bool auto)
    {
        return ULS_Materials.WaterDeckSideSeam[ULS_Materials.WaterDeckSideIndex(auto, map.generatorDef.renderWorld)];
    }

    private static void DrawDeckUnderside(Map map, Building_LiftController controller, IntVec3 cell, Vector3 center,
        ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners, bool auto, float apronAltitude, int sinkStep,
        in PillarClip clip)
    {
        if (ResolveDeckUnderside(map, controller, cell, edges, corners, out DeckUnderside under))
        {
            EmitDeckUnderside(null, map, in under, edges, corners, auto, center, apronAltitude, sinkStep, clip,
                Comp_ULS_ControllerDeck.IsWaterVariant(controller));
        }
    }

    private static void EmitDeckUnderside(SectionLayer layer, Map map, in DeckUnderside under,
        ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners, bool auto, Vector3 center, float apronAltitude,
        int sinkStep, in PillarClip clip, bool overWater)
    {
        int a = auto ? 1 : 0;
        if (auto)
        {
            for (int side = 1; side < 4; side += 2)
            {
                if (under.OverWater(side))
                {
                    Emit(layer, Clipped(StripMeshFor(edges, corners, side), clip),
                        new Vector3(center.x, apronAltitude, center.z), OverWater(ULS_Materials.WaterDeckApron, overWater));
                }
            }
        }

        if (!ULS_LiftPresenter.FlatDeckSides)
        {
            return;
        }

        int row = SideRow(edges, corners);
        Vector3 side0 = new Vector3(center.x, SideAltitude, center.z);
        for (int part = 0; part < SideParts; part++)
        {
            if (under.Side((SidePart)part))
            {
                Emit(layer, sinkStep > 0
                        ? GetSideSinkMesh(auto, row, (SidePart)part, map.generatorDef.renderWorld, sinkStep)
                        : SideMeshes[a, row, part],
                    side0, OverWater(SideMaterial(map, auto), overWater));
            }
        }

        Vector3 seam0 = new Vector3(center.x, SeamSideAltitude, center.z);
        for (int part = 0; part < SideParts; part++)
        {
            SeamPart kind = under.Seam((SidePart)part);
            if (kind != SeamPart.None)
            {
                Emit(layer, SeamSideMeshes[a, part, kind == SeamPart.Raised ? 1 : 0], seam0,
                    OverWater(SeamSideMaterial(map, auto), overWater));
            }
        }

        for (int end = 0; end < 2; end++)
        {
            if (under.Cap(end))
            {
                Emit(layer, SeamCapMeshes[a, end], seam0, OverWater(ULS_Materials.WaterDeckSeamCap, overWater));
            }
        }
    }

    private static void Emit(SectionLayer layer, Mesh mesh, Vector3 at, Material material)
    {
        if (mesh == null)
        {
            return;
        }

        if (layer == null)
        {
            ULS_MeshDraw.Draw(mesh, Matrix4x4.TRS(at, Quaternion.identity, Vector3.one), material);
        }
        else
        {
            ULS_LayerPrint.PrintMesh(layer, material, mesh, at);
        }
    }

    private static int SideSinkStepFor(float sink01)
    {
        return Math.Clamp((int)MathF.Round(Math.Clamp(sink01, 0f, 1f) * SideSinkSteps), 0, SideSinkSteps);
    }

    private static float SideCutFor(bool auto, bool space)
    {
        return space ? SideSpaceCut : SideFaceLength + FrameOuter(auto);
    }

    private static float SideSinkTravelFor(bool auto, bool space)
    {
        return SideCutFor(auto, space) - FrameOuter(auto);
    }

    private readonly record struct SideSinkKey(byte auto, byte row, byte part, byte space, byte step);

    private static readonly Dictionary<SideSinkKey, Mesh> SideSinkMeshes = new Dictionary<SideSinkKey, Mesh>();

    private static Mesh GetSideSinkMesh(bool auto, int row, SidePart part, bool space, int step)
    {
        SideSinkKey key = new SideSinkKey((byte)(auto ? 1 : 0), (byte)row, (byte)part, (byte)(space ? 1 : 0),
            (byte)step);
        if (SideSinkMeshes.TryGetValue(key, out Mesh cached))
        {
            return cached;
        }

        Mesh mesh = BuildSideSinkMesh(auto, row, part, space, step / (float)SideSinkSteps);
        SideSinkMeshes.Add(key, mesh);
        return mesh;
    }

    private static Mesh BuildSideSinkMesh(bool auto, int row, SidePart part, bool space, float sink01)
    {
        if (sink01 >= 1f - 1e-5f || !SidePartRange(auto, row, part, out float x0, out float x1))
        {
            return null;
        }

        float cutD = SideCutFor(auto, space);
        float sinkD = sink01 * SideSinkTravelFor(auto, space);
        float squeeze = 1f - sink01;
        float vTop = 1f - (float)row / (SideEndKinds * SideEndKinds);
        float vPerCell = 1f / (SideEndKinds * SideEndKinds) / SideRowDepth;

        float BottomAt(float x) => cutD - Math.Max(0f, Math.Max(-x, x - 1f));

        List<float> breaks = new List<float> { x0, x1 };
        foreach (float x in new[] { 0f, 1f, sinkD - cutD, 1f + cutD - sinkD })
        {
            if (x > x0 + 1e-5f && x < x1 - 1e-5f)
            {
                breaks.Add(x);
            }
        }

        breaks.Sort();

        PolygonClipper clipper = new PolygonClipper();

        void Add(float x, float depth, float texDepth)
        {
            clipper.Add(new Vector3(x - 0.5f, 0f, -0.5f - depth), new Vector2(StripU(x), vTop - texDepth * vPerCell));
        }

        void Commit()
        {
            clipper.Clip(alongX: false, -0.5f, keepGreater: false);
            clipper.Commit();
        }

        for (int i = 0; i + 1 < breaks.Count; i++)
        {
            float xa = breaks[i];
            float xb = breaks[i + 1];
            if (xb - xa < 1e-5f)
            {
                continue;
            }

            float ba = BottomAt(xa);
            float bb = BottomAt(xb);
            float wa = ba - sinkD;
            float wb = bb - sinkD;

            if (Math.Max(wa, wb) > 1e-5f)
            {
                Add(xa, wa, wa);
                Add(xa, 0f, 0f);
                Add(xb, 0f, 0f);
                Add(xb, wb, wb);
                Commit();
            }

            Add(xa, wa + (SideRowDepth - ba) * squeeze, SideRowDepth);
            Add(xa, wa, ba);
            Add(xb, wb, bb);
            Add(xb, wb + (SideRowDepth - bb) * squeeze, SideRowDepth);
            Commit();
        }

        return clipper.IsEmpty
            ? null
            : clipper.ToMesh($"uls_waterdeck_side_sink_{(auto ? 1 : 0)}_{row}_{(int)part}_{(space ? 1 : 0)}");
    }

    internal static void ClearSideSinkCache()
    {
        foreach (Mesh mesh in SideSinkMeshes.Values)
        {
            if (mesh != null)
            {
                mesh.Dispose();
            }
        }

        SideSinkMeshes.Clear();
        foreach (Mesh mesh in PillarClipMeshes.Values)
        {
            mesh.Dispose();
        }

        PillarClipMeshes.Clear();
    }

    internal static bool IsSideSinkCacheEmpty => SideSinkMeshes.Count == 0 && PillarClipMeshes.Count == 0;

    internal static void WarmSideSinkCacheForProbe()
    {
        GetSideSinkMesh(auto: false, row: 0, SidePart.Front, space: false, step: 1);
    }

    private static bool IsOpenWater(Map map, IntVec3 cell, int askerGroupId)
    {
        if (!cell.InBounds(map))
        {
            return false;
        }

        if (IsSinkingPillarAt(map, cell, askerGroupId))
        {
            return true;
        }

        return ULS_DeckTerrainRender.PresentedOpenWaterAt(map, cell);
    }
}
