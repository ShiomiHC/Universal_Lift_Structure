namespace Universal_Lift_Structure;

[StaticConstructorOnStartup]
internal static class ULS_ControllerCover
{
    private const float SandBelowSnow = 0.0003f;

    internal static readonly ULS_CoverKind Snow = new ULS_CoverKind(
        MatLoader.LoadMat("ULS/ControllerSnow"), new CachedTexture("Other/SnowPolluted"),
        static () => DebugViewSettings.drawSnow, static (map, cell) => map.snowGrid.GetDepth(cell),
        ULS_PlatformCover.CarriedSnow, ULS_PlatformCover.PlateSnowOf,
        lift: 0f, heated: true, scatters: true, buryStart: 0.6f, buryEnd: 0.95f,
        glowUnder: 0f, lampUnder: 0.1f);

    internal static readonly ULS_CoverKind Sand = new ULS_CoverKind(
        MatLoader.LoadMat("ULS/ControllerSand"), new CachedTexture("Other/WindsweptSandPolluted"),
        static () => ModsConfig.OdysseyActive && DebugViewSettings.drawSand,
        static (map, cell) => cell.GetSandDepth(map), ULS_PlatformCover.CarriedSand,
        ULS_PlatformCover.PlateSandOf,
        lift: -SandBelowSnow, heated: false, scatters: false, buryStart: 0.2f, buryEnd: 0.8f,
        glowUnder: 0.3f, lampUnder: 0.6f);

    internal static readonly ULS_CoverKind[] Kinds = { Sand, Snow };

    private const float MinVisibleDepth = 0.01f;

    static ULS_ControllerCover()
    {
        foreach (ULS_CoverKind kind in Kinds)
        {
            foreach (Material material in kind.materials)
            {
                material.SetVector(FrameBuryId, new Vector4(kind.buryStart, kind.buryEnd, 0f, 0f));
                material.SetVector(HeatFadeId,
                    new Vector4(ULS_ControllerCoverHeat.FrameFade, ULS_ControllerCoverHeat.LampFade, 0f, 0f));
                material.SetTexture(FrameMaskManualId, ULS_Materials.ControllerFrame.mainTexture);
                material.SetTexture(FrameMaskAutoId, ULS_Materials.ControllerFrameAuto.mainTexture);
            }
        }
    }

    private static readonly int FrameBuryId = Shader.PropertyToID("_FrameBury");
    private static readonly int HeatFadeId = Shader.PropertyToID("_HeatFade");
    private static readonly int FrameMaskManualId = Shader.PropertyToID("_FrameMaskManual");
    private static readonly int FrameMaskAutoId = Shader.PropertyToID("_FrameMaskAuto");

    internal static bool AnyVisible
    {
        get
        {
            foreach (ULS_CoverKind kind in Kinds)
            {
                if (kind.Visible)
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal static void ApplyPollutedTextures()
    {
        if (ModsConfig.BiotechActive)
        {
            foreach (ULS_CoverKind kind in Kinds)
            {
                foreach (Material material in kind.materials)
                {
                    material.SetTexture(ShaderPropertyIDs.PollutedTex, kind.pollutedTex.Texture);
                }
            }
        }
    }

    internal const int FieldSide = 5;

    private static readonly float[,] cellScratch = new float[3, 3];

    private static readonly bool[,] ownScratch = new bool[3, 3];

    internal static void FillField(Map map, IntVec3 cell, ULS_CoverKind kind, ULS_CoverSurface surface, int groupId,
        float[,] field)
    {
        ReadDepths(map, cell, kind, surface, groupId);
        SpreadByGroup(map, cell, groupId, field);
    }

    internal static bool TryFillField(Map map, IntVec3 cell, ULS_CoverKind kind, ULS_CoverSurface surface,
        int groupId, float[,] field)
    {
        if (!(ReadDepths(map, cell, kind, surface, groupId) > FieldSkipDepth))
        {
            return false;
        }

        SpreadByGroup(map, cell, groupId, field);
        return true;
    }

    private const float FieldSkipDepth = MinVisibleDepth * 0.999f;

    private static float ReadDepths(Map map, IntVec3 cell, ULS_CoverKind kind, ULS_CoverSurface surface, int groupId)
    {
        float self = DepthAt(map, cell, kind, surface, groupId);
        float max = self;
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                IntVec3 c = new IntVec3(cell.x + dx, 0, cell.z + dz);
                float depth = c.InBounds(map) ? DepthAt(map, c, kind, surface, groupId) : self;
                cellScratch[dx + 1, dz + 1] = depth;
                max = Math.Max(max, depth);
            }
        }

        return max;
    }

    private static void SpreadByGroup(Map map, IntVec3 cell, int groupId, float[,] field)
    {
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                IntVec3 c = new IntVec3(cell.x + dx, 0, cell.z + dz);
                ownScratch[dx + 1, dz + 1] = !c.InBounds(map) || (dx == 0 && dz == 0) ||
                                             (ULS_Utility.TryGetControllerAt(map, c,
                                                  out Building_LiftController member) &&
                                              member.ControllerGroupId == groupId);
            }
        }

        Spread(field, outsideFirst: true);
    }

    internal static void FillPollutionField(Map map, IntVec3 cell, float[,] field)
    {
        float self = map.pollutionGrid.IsPolluted(cell) ? 1f : 0f;
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                IntVec3 c = new IntVec3(cell.x + dx, 0, cell.z + dz);
                cellScratch[dx + 1, dz + 1] = !c.InBounds(map) ? self : map.pollutionGrid.IsPolluted(c) ? 1f : 0f;
            }
        }

        Spread(field, outsideFirst: false);
    }

    private static float DepthAt(Map map, IntVec3 cell, ULS_CoverKind kind, ULS_CoverSurface surface, int groupId)
    {
        if (surface != ULS_CoverSurface.Ground &&
            ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) &&
            controller.ControllerGroupId == groupId)
        {
            if (surface == ULS_CoverSurface.Plate)
            {
                return kind.plateOf(controller);
            }

            if (controller.CoverSealed)
            {
                return kind.carriedOf(controller);
            }
        }

        return kind.depthAt(map, cell);
    }

    private static void Spread(float[,] field, bool outsideFirst)
    {
        for (int i = 0; i < FieldSide; i++)
        {
            int x0 = i / 2;
            int x1 = (i + 1) / 2;
            for (int j = 0; j < FieldSide; j++)
            {
                int z0 = j / 2;
                int z1 = (j + 1) / 2;
                float sum = 0f;
                float outsideSum = 0f;
                int outside = 0;
                for (int x = x0; x <= x1; x++)
                {
                    for (int z = z0; z <= z1; z++)
                    {
                        sum += cellScratch[x, z];
                        if (outsideFirst && !ownScratch[x, z])
                        {
                            outsideSum += cellScratch[x, z];
                            outside++;
                        }
                    }
                }

                field[i, j] = outside > 0 ? outsideSum / outside : sum / ((x1 - x0 + 1) * (z1 - z0 + 1));
            }
        }
    }

    internal static bool FieldVisible(float[,] field, bool inCell)
    {
        int from = inCell ? 1 : 0;
        int to = inCell ? FieldSide - 2 : FieldSide - 1;
        for (int i = from; i <= to; i++)
        {
            for (int j = from; j <= to; j++)
            {
                if (field[i, j] > MinVisibleDepth)
                {
                    return true;
                }
            }
        }

        return false;
    }

    internal static float SampleField(float[,] field, float u, float v)
    {
        float fx = Math.Clamp(u, -0.5f, 1.5f) * 2f + 1f;
        float fz = Math.Clamp(v, -0.5f, 1.5f) * 2f + 1f;
        int x0 = Math.Min((int)fx, FieldSide - 2);
        int z0 = Math.Min((int)fz, FieldSide - 2);
        float tx = fx - x0;
        float tz = fz - z0;
        float a = float.Lerp(field[x0, z0], field[x0 + 1, z0], tx);
        float b = float.Lerp(field[x0, z0 + 1], field[x0 + 1, z0 + 1], tx);
        return float.Lerp(a, b, tz);
    }

    private static readonly float[,] depthScratch = new float[FieldSide, FieldSide];

    private static readonly float[,] pollutionScratch = new float[FieldSide, FieldSide];

    internal static void PrintCell(SectionLayer layer, Map map, Building_LiftController controller, IntVec3 cell)
    {
        Span<ULS_ControllerFrame.EdgeKind> edges = stackalloc ULS_ControllerFrame.EdgeKind[4];
        Span<ULS_ControllerFrame.CornerKind> corners = stackalloc ULS_ControllerFrame.CornerKind[4];
        Span<float> outerStart = stackalloc float[4];
        Span<float> outerEnd = stackalloc float[4];
        bool classified = false;

        bool plate = !ULS_ControllerPaint.Of(controller).InFlight || controller.IsInPillarSegment;
        ULS_LiftPresenter.ControllerModelTopsFor(controller, out ControllerModelTops tops);
        float restBase = ULS_LiftPresenter.RestPrintBase;
        foreach (ULS_CoverKind kind in Kinds)
        {
            if (!kind.Visible)
            {
                continue;
            }

            if (!TryFillField(map, cell, kind, ULS_CoverSurface.Ground, controller.ControllerGroupId, depthScratch))
            {
                continue;
            }

            bool anyPlate = plate && FieldVisible(depthScratch, inCell: true);
            bool anyStrips = FieldVisible(depthScratch, inCell: false);
            if (!anyPlate && !anyStrips)
            {
                continue;
            }

            if (!classified)
            {
                ULS_ControllerFrame.ClassifyForCover(map, cell, controller.ControllerGroupId, edges, corners,
                    outerStart, outerEnd);
                FillPollutionField(map, cell, pollutionScratch);
                classified = true;
            }

            var input = new ULS_ControllerCoverMesh.CellInput(cell, depthScratch, pollutionScratch,
                kind.heated ? ULS_ControllerCoverHeat.Resolve(map, controller, edges) : ULS_ControllerCoverHeat.None,
                edges, outerStart, outerEnd);
            var sink = ULS_ControllerCoverMesh.Sink.Of(layer.GetSubMesh(ULS_ControllerFrame.OverWater(kind.restMaterial,
                ULS_ControllerFrame.OverWaterLook(controller))));
            if (anyPlate)
            {
                ULS_ControllerCoverMesh.AppendPlate(sink, input,
                    restBase + ULS_ControllerFrame.CoverPlateLift + tops.plate + kind.lift);
            }

            if (anyStrips)
            {
                float stripLift = restBase + ULS_ControllerFrame.StaticCoverStripLift + kind.lift;
                if (!ULS_LiftPresenter.AppendCoverStrips(controller, cell, sink, input, corners, stripLift))
                {
                    ULS_ControllerCoverMesh.AppendStrips(sink, input, stripLift + tops.frame, corners,
                        ULS_ControllerFrame.IsAutoLook(map, controller) ? 2 : 1);
                }
            }
        }
    }
}

internal enum ULS_CoverSurface : byte
{
    Ground,

    Platform,

    Plate
}

internal sealed class ULS_CoverKind
{
    internal readonly Material material;

    internal readonly Material restMaterial;

    internal readonly Material[] materials;

    internal readonly CachedTexture pollutedTex;
    private readonly Func<bool> visible;
    internal readonly Func<Map, IntVec3, float> depthAt;

    internal readonly Func<Building_LiftController, float> carriedOf;

    internal readonly Func<Building_LiftController, float> plateOf;

    internal readonly float lift;

    internal readonly bool heated;

    internal readonly bool scatters;

    internal readonly float buryStart;
    internal readonly float buryEnd;

    internal readonly float glowUnder;
    internal readonly float lampUnder;

    internal ULS_CoverKind(Material material, CachedTexture pollutedTex, Func<bool> visible,
        Func<Map, IntVec3, float> depthAt, Func<Building_LiftController, float> carriedOf,
        Func<Building_LiftController, float> plateOf, float lift, bool heated, bool scatters, float buryStart, float buryEnd,
        float glowUnder, float lampUnder)
    {
        this.material = material;
        restMaterial = new Material(material) { renderQueue = ULS_Materials.RestCoverQueue };
        materials = new[] { material, restMaterial };
        this.pollutedTex = pollutedTex;
        this.visible = visible;
        this.depthAt = depthAt;
        this.carriedOf = carriedOf;
        this.plateOf = plateOf;
        this.lift = lift;
        this.heated = heated;
        this.scatters = scatters;
        this.buryStart = buryStart;
        this.buryEnd = buryEnd;
        this.glowUnder = glowUnder;
        this.lampUnder = lampUnder;
    }

    internal bool Visible => visible();
}
