namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    public const int VisibleSteps = ULS_LiftDuration.MaxTicks;

    internal const float LoweredLevel = 0.4f;

    internal const float DefaultSinkPerHiddenUnit = LoweredLevel / (1f - LoweredLevel);

    internal const float DepthPerSinkCell = 1f / (DefaultSinkPerHiddenUnit * (1f - LoweredLevel));

    public static int StepFor(float visible01)
    {
        return Math.Clamp((int)MathF.Round(Math.Clamp(visible01, 0f, 1f) * VisibleSteps), 0, VisibleSteps);
    }

    public static float Visible01ForStep(int visibleStep)
    {
        return Math.Clamp(visibleStep / (float)VisibleSteps, 0f, 1f);
    }

    internal static void GetSinkGeometry(Building loweredBuilding, Rot4 rot, float doorOpen01, out float anchorZ,
        out float sinkPerHiddenUnit)
    {
        anchorZ = -0.5f;
        sinkPerHiddenUnit = DefaultSinkPerHiddenUnit;
        if (loweredBuilding?.def == null)
        {
            return;
        }

        int sizeAlongZ = rot.IsHorizontal ? loweredBuilding.def.Size.x : loweredBuilding.def.Size.z;
        if (sizeAlongZ < 1)
        {
            sizeAlongZ = 1;
        }

        anchorZ = -sizeAlongZ * 0.5f;

        Graphic graphic = loweredBuilding.Graphic;
        if (graphic == null || graphic is Graphic_Linked)
        {
            return;
        }

        CollectParts(loweredBuilding, rot, IntVec3.Zero, ULS_ShaftBounds.Standalone(null), sinkPartsScratch,
            doorOpen01);
        float opaqueTop = float.MinValue;
        foreach (ULS_LiftPart part in sinkPartsScratch)
        {
            if (ULS_LiftMeshKernel.IsInvisible(part))
            {
                continue;
            }

            ULS_LiftMeshKernel.MeasureOpaqueRect(part, out Rect rect);
            opaqueTop = Math.Max(opaqueTop, rect.yMax);
        }

        if (TryGetTurretTopEnvelopeNorth(loweredBuilding, out float turretTopNorth))
        {
            opaqueTop = Math.Max(opaqueTop, turretTopNorth);
        }

        if (opaqueTop > float.MinValue)
        {
            sinkPerHiddenUnit = SinkPerHiddenUnitFor(opaqueTop - anchorZ, sizeAlongZ);
        }
    }

    internal static float SinkPerHiddenUnitFor(float opaqueHeight, int sizeAlongZ)
    {
        if (!(opaqueHeight > 0f))
        {
            return DefaultSinkPerHiddenUnit;
        }

        float sinkTotal = opaqueHeight >= sizeAlongZ
            ? opaqueHeight - sizeAlongZ + LoweredLevel
            : LoweredLevel * opaqueHeight / sizeAlongZ;
        return sinkTotal / (1f - LoweredLevel);
    }

    internal static int NorthExtensionCells(Building lowered, Rot4 rot, float sinkPerHiddenUnit)
    {
        if (lowered?.def == null)
        {
            return 0;
        }

        int sizeAlongZ = rot.IsHorizontal ? lowered.def.Size.x : lowered.def.Size.z;
        sizeAlongZ = Math.Max(1, sizeAlongZ);
        float height = sinkPerHiddenUnit >= DefaultSinkPerHiddenUnit
            ? (1f - LoweredLevel) * sinkPerHiddenUnit + sizeAlongZ - LoweredLevel
            : (1f - LoweredLevel) / LoweredLevel * sizeAlongZ * sinkPerHiddenUnit;
        return Math.Max(0, (int)MathF.Ceiling(height - sizeAlongZ));
    }

    internal static int ShadowSpreadCells(Map map, Building lowered, Rot4 rot, bool includeCast = true)
    {
        ShadowData shadowInfo = lowered?.def?.graphicData?.shadowData;
        if (shadowInfo == null)
        {
            return 0;
        }

        if (includeCast && !ULS_VanillaShadowGates.ShadowsVisible(map))
        {
            return 0;
        }

        Vector3 offset = shadowInfo.offset.RotatedBy(rot);
        float stretch = Math.Min(1f, shadowInfo.volume.y);
        Vector3 cast = includeCast ? CurrentShadowCastVector() : Vector3.zero;
        float reach = Math.Max(Math.Abs(offset.x), Math.Abs(offset.z))
                      + Math.Max(shadowInfo.volume.x, shadowInfo.volume.z) * 0.5f
                      + new Vector2(cast.x, cast.z).magnitude * stretch;
        return Math.Max(0, (int)MathF.Ceiling(reach));
    }

    internal static ULS_GroupSinkCurve GroupSinkCurve(ULS_GroupLiftRun run)
    {
        EnsureGroupSink(run);
        return run.sinkCurve;
    }

    internal static float SnapVisible01ToPixel(ULS_GroupLiftRun run, float visible01)
    {
        float depthRate = EnsureGroupSink(run);
        ULS_GroupSinkCurve curve = run.sinkCurve;
        float step = SnapPixels / Find.CameraDriver.CellSizePixels / Math.Max(curve.MaxSlope, depthRate);
        float hiddenMax = 1f - LoweredLevel;
        float hidden = Math.Clamp(1f - visible01, 0f, hiddenMax);
        if (hidden >= hiddenMax - step * 0.5f)
        {
            return LoweredLevel;
        }

        return 1f - MathF.Round(hidden / step) * step;
    }

    private static float EnsureGroupSink(ULS_GroupLiftRun run)
    {
        if (!run.SinkEvaluated)
        {
            float sink = Math.Max(
                ULS_GroupSinkSources.MaxStructureSinkPerHiddenUnit(run, DefaultSinkPerHiddenUnit, out int depthCells),
                ULS_GroupSinkSources.MaxContentSinkPerHiddenUnit(run, out int contentDepthCells));
            float visible01 = run.TryGetStructureVisible01(out float raw) ? raw : LoweredLevel;
            ULS_LiftRunDriver.RaiseGroupSink(run, sink, visible01);
            ULS_LiftRunDriver.MarkGroupSinkEvaluated(run,
                Math.Max(depthCells, contentDepthCells) / (1f - LoweredLevel));
        }

        return run.sinkDepthRate;
    }

    internal static void RaiseGroupSinkFor(ULS_GroupLiftRun run, Pawn pawn)
    {
        float sink = ULS_GroupSinkSources.PawnSinkEnvelope(pawn, out int depthCells);
        float visible01 = run.TryGetStructureVisible01(out float raw) ? raw : LoweredLevel;
        ULS_LiftRunDriver.RaiseGroupSink(run, sink, visible01);
        if (sink > 0f)
        {
            ULS_LiftRunDriver.RaiseGroupSinkDepthRate(run, depthCells / (1f - LoweredLevel));
        }
    }

    internal static void RaiseGroupSinkForContent(ULS_GroupLiftRun run, Map map, Thing thing,
        HashSet<IntVec3> memberCells)
    {
        float sink = ULS_GroupSinkSources.MapSideSink(map, run, thing, memberCells, out int depthCells);
        float visible01 = run.TryGetStructureVisible01(out float raw) ? raw : LoweredLevel;
        ULS_LiftRunDriver.RaiseGroupSink(run, sink, visible01);
        if (sink > 0f)
        {
            ULS_LiftRunDriver.RaiseGroupSinkDepthRate(run, depthCells / (1f - LoweredLevel));
        }
    }

    internal const float LiftPlatformLift = 0.005f;

    private const float SnapPixels = 0.25f;

    public static bool HasSettledScopeCaches => !ULS_StaticCaches.AllEmpty(ULS_StaticCacheScope.LiftsSettled);

    internal static bool IsContactShadowCacheEmpty => contactShadowCache.IsEmpty;

    public static void ClearContactShadowCache()
    {
        contactShadowCache.Clear();
    }

    internal static float SideClipTopZ(float south, float visible01, int bandDepth)
    {
        return south + HiddenFraction(visible01) * Math.Max(1, bandDepth);
    }

    internal static float HiddenFraction(float visible01)
    {
        return Math.Clamp((1f - visible01) / (1f - LoweredLevel), 0f, 1f);
    }

    internal static ULS_SideClipFrame FootprintSideClip(IntVec3 rootCell, Rot4 rot, IntVec2 size,
        ULS_ShaftBounds bounds)
    {
        CellRect rect = GenAdj.OccupiedRect(rootCell, rot, size);
        return ULS_SideClipFrame.For(rect, bounds, ULS_LiftOverhang.RectCenter(rect).x);
    }

    internal static void DrawStructureBody(Building lowered, Rot4 rot, IntVec3 rootCell, float visible01,
        float sinkPerHiddenUnit, float doorOpen01, ULS_ShaftBounds bounds,
        Building_LiftController cachedLinkMaskOwner, in ULS_PlatformMotion motion, ULS_ShaftEdgeStarts edgeStarts)
    {
        if (lowered?.def == null)
        {
            return;
        }

        float visible = Visible01ForStep(StepFor(visible01));
        float sink = (1f - visible) * sinkPerHiddenUnit;
        CollectParts(lowered, rot, rootCell, bounds, bodyPartsScratch, doorOpen01, cachedLinkMaskOwner);
        if (bodyPartsScratch.Count == 0)
        {
            return;
        }

        CellRect rect = GenAdj.OccupiedRect(rootCell, rot, lowered.def.Size);
        Vector3 center = GenThing.TrueCenter(rootCell, rot, lowered.def.Size, 0f);
        float altitudeStep = lowered is Building_Door ? DoorPartAltitudeStep(bounds.Map) : 0f;
        float startOffset = StructureStartOffset(lowered, rot, rootCell, bounds, bodyPartsScratch, edgeStarts);
        DrawKernelParts(bodyPartsScratch, center, LiftingBodyAltitude(bounds.Map, rect.minZ), altitudeStep,
            visible, sink, rootCell, rot, lowered.def.Size, bounds, startOffset, motion);
    }

    internal static (float opaqueSouthRel, float pinSouthRel) StructureSouthRel(Building structure,
        List<ULS_LiftPart> parts)
    {
        if (parts.Count == 0)
        {
            return (float.PositiveInfinity, float.PositiveInfinity);
        }

        float all = ULS_LiftOverhang.TryOpaqueUnion(parts, out Rect allUnion, out _)
            ? allUnion.yMin
            : float.PositiveInfinity;
        if (!TryGetTurretTopEnvelopeSouth(structure, out float envelope))
        {
            return (all, all);
        }

        bodyPartsScratch2.Clear();
        foreach (ULS_LiftPart part in parts)
        {
            if (part.meshName != TurretTopMeshName)
            {
                bodyPartsScratch2.Add(part);
            }
        }

        float body = ULS_LiftOverhang.TryOpaqueUnion(bodyPartsScratch2, out Rect bodyUnion, out _)
            ? bodyUnion.yMin
            : float.PositiveInfinity;
        bodyPartsScratch2.Clear();
        return (Math.Min(body, envelope), body);
    }

    internal static float StructureStartOffset(Building lowered, Rot4 rot, IntVec3 rootCell, ULS_ShaftBounds bounds,
        List<ULS_LiftPart> parts, ULS_ShaftEdgeStarts edgeStarts)
    {
        CellRect rect = GenAdj.OccupiedRect(rootCell, rot, lowered.def.Size);
        (float opaqueSouthRel, float pinSouthRel) = StructureSouthRel(lowered, parts);
        float southLineRel = ULS_LiftOverhang.SouthBoundary(rect, bounds) - ULS_LiftOverhang.RectCenter(rect).z;
        float textureOverhang = southLineRel - pinSouthRel;
        bool pinned = edgeStarts?.StructurePinned(lowered, rect, bounds, textureOverhang) ??
                      ULS_LiftOverhang.SouthPinnedBy(null, rect, bounds, textureOverhang);
        float ownOffset = SouthStartOffset(southLineRel, opaqueSouthRel, pinned);
        return edgeStarts?.StartOffset(rect, bounds, ownOffset, pinned) ?? ownOffset;
    }

    internal static void DrawLiftingLoweredBuildingShadow(Map map, Thing loweredBuilding, Rot4 rot, IntVec3 rootCell,
        float openness01, float visible01, float sinkPerHiddenUnit, ULS_ShaftBounds bounds, in ULS_PlatformMotion motion,
        Vector3 centerOffset = default)
    {
        if (loweredBuilding?.def == null || !ULS_VanillaShadowGates.ShadowsVisible(map))
        {
            return;
        }

        LiftingShadowPieces pieces = GetLiftingShadowPieces(loweredBuilding, rot, rootCell, openness01, visible01,
            motion.SinkOf(sinkPerHiddenUnit), bounds, centerOffset);
        DrawLiftingShadowPieces(pieces, GenThing.TrueCenter(rootCell, rot, loweredBuilding.def.Size, 0f),
            motion.offset, motion.shaftClip);
    }

    internal static LiftingShadowPieces DrawPlatformPawnShadow(Map map, ShadowData shadowInfo, Vector3 loc,
        float openness01, float sink, Vector3 displacement, ULS_ShaftBounds bounds, bool shaftClip)
    {
        if (!ULS_VanillaShadowGates.ShadowsVisible(map))
        {
            return default;
        }

        IntVec3 cell = loc.ToIntVec3();
        Vector3 footprint = new Vector3(loc.x, 0f, loc.z);
        LiftingShadowPieces pieces = GetLiftingShadowPieces(shadowInfo, Rot4.North,
            new CellRect(cell.x, cell.z, 1, 1), footprint, cell, shadowInfo.offset, openness01, sink, bounds);
        DrawLiftingShadowPieces(pieces, footprint, displacement, shaftClip);
        return pieces;
    }

    private static void DrawLiftingShadowPieces(in LiftingShadowPieces pieces, Vector3 footprintCenter,
        Vector3 displacement, bool shaftClip)
    {
        Vector3 center = footprintCenter + displacement;
        if (pieces.Outside != null)
        {
            center.y = (shaftClip ? ULS_ControllerFrame.SoftShadowAltitude
                : ULS_ControllerFrame.WellBandAltitude + LiftingShadowLift) + displacement.y;
            ULS_MeshDraw.Draw(pieces.Outside, center, Quaternion.identity, MatBases.SunShadowFade, ULS_ClipBuffer.None);
        }

        if (pieces.Inside != null)
        {
            center.y = ULS_ControllerFrame.WellBandAltitude + LiftingShadowLift + displacement.y;
            ULS_MeshDraw.Draw(pieces.Inside, center, Quaternion.identity, MatBases.SunShadowFade, ULS_ClipBuffer.None);
        }
    }

    internal const float LiftingShadowLift = LiftPlatformLift + ULS_ControllerFrame.CoverPlateLift + 0.004f;

    private const float ShadowCastQuantization = 64f;

    private const float ShadowSinkQuantization = 4096f;

    private static readonly int ShadowCastVectorId = Shader.PropertyToID("_CastVect");

    internal readonly struct LiftingShadowPieces
    {
        internal readonly Mesh Inside;
        internal readonly Mesh Outside;

        internal LiftingShadowPieces(Mesh inside, Mesh outside)
        {
            Inside = inside;
            Outside = outside;
        }
    }

    private readonly record struct LiftingShadowKey(
        short castXQ,
        short castZQ,
        byte fullAlpha,
        byte shadowAlpha,
        ulong layout,
        int sinkQ,
        int width,
        int depth,
        int rot,
        float volumeX,
        float volumeZ,
        float offsetX,
        float offsetZ,
        float centerX,
        float centerZ);

    private readonly record struct LiftingShadowPieceKey(LiftingShadowKey Pieces, bool Inside);

    private static readonly ULS_FrameMeshCache<LiftingShadowPieceKey> liftingShadowCache =
        new ULS_FrameMeshCache<LiftingShadowPieceKey>();

    internal static void ClearLiftingShadowCache()
    {
        liftingShadowCache.Clear();
    }

    internal static bool IsLiftingShadowCacheEmpty => liftingShadowCache.IsEmpty;

    internal static Vector3 CurrentShadowCastVector()
    {
        Vector4 cast = Shader.GetGlobalVector(ShadowCastVectorId);
        return new Vector3(cast.x, cast.y, cast.z);
    }

    internal static int ShadowCastBand()
    {
        Vector3 cast = CurrentShadowCastVector();
        int x = QuantizeShadowCast(cast.x);
        int z = QuantizeShadowCast(cast.z);
        return (x & 0xFFFF) | (z << 16);
    }

    private static short QuantizeShadowCast(float value)
    {
        return (short)Math.Clamp((int)MathF.Round(value * ShadowCastQuantization), short.MinValue,
            short.MaxValue);
    }

    internal static Vector3 QuantizedShadowCast()
    {
        Vector3 cast = CurrentShadowCastVector();
        return new Vector3(QuantizeShadowCast(cast.x) / ShadowCastQuantization, 0f,
            QuantizeShadowCast(cast.z) / ShadowCastQuantization);
    }

    internal static LiftingShadowPieces GetLiftingShadowPieces(Thing loweredBuilding, Rot4 rot,
        IntVec3 rootCell, float openness01, float visible01, float sinkPerHiddenUnit, ULS_ShaftBounds bounds,
        Vector3 centerOffset = default)
    {
        ShadowData shadowInfo = loweredBuilding?.def?.graphicData?.shadowData;
        if (shadowInfo == null)
        {
            return default;
        }

        float sink = (1f - Visible01ForStep(StepFor(visible01))) * sinkPerHiddenUnit;
        return GetLiftingShadowPieces(shadowInfo, rot, GenAdj.OccupiedRect(rootCell, rot, loweredBuilding.def.Size),
            GenThing.TrueCenter(rootCell, rot, loweredBuilding.def.Size, 0f), rootCell,
            shadowInfo.offset.RotatedBy(rot) + new Vector3(centerOffset.x, 0f, centerOffset.z), openness01, sink,
            bounds);
    }

    private static LiftingShadowPieces GetLiftingShadowPieces(ShadowData shadowInfo, Rot4 rot, CellRect rect,
        Vector3 footprintCenter, IntVec3 anchor, Vector3 offset, float openness01, float sink, ULS_ShaftBounds bounds)
    {
        Mesh fullMesh = LiftingShadowMesh(shadowInfo, 0f, out int fullAlpha);
        if (fullMesh == null)
        {
            return default;
        }

        Mesh exposedMesh = LiftingShadowMesh(shadowInfo, openness01, out int shadowAlpha);
        Vector3 cast = CurrentShadowCastVector();
        short castXQ = QuantizeShadowCast(cast.x);
        short castZQ = QuantizeShadowCast(cast.z);
        Vector3 castQ = new Vector3(castXQ / ShadowCastQuantization, 0f, castZQ / ShadowCastQuantization);
        footprintCenter.y = 0f;
        Vector3 shadowCenter = footprintCenter + new Vector3(offset.x, 0f, offset.z);

        Vector3 reach = castQ * (fullAlpha / 255f);
        float halfX = (rot.IsHorizontal ? shadowInfo.volume.z : shadowInfo.volume.x) * 0.5f;
        float halfZ = (rot.IsHorizontal ? shadowInfo.volume.x : shadowInfo.volume.z) * 0.5f;
        int x0 = (int)MathF.Floor(shadowCenter.x - halfX + Math.Min(0f, reach.x));
        int x1 = (int)MathF.Ceiling(shadowCenter.x + halfX + Math.Max(0f, reach.x)) - 1;
        int z0 = (int)MathF.Floor(shadowCenter.z - halfZ + Math.Min(0f, reach.z));
        int z1 = (int)MathF.Ceiling(shadowCenter.z + halfZ + Math.Max(0f, reach.z)) - 1;
        ulong layout = CollectShadowSegments(rect, bounds.MemberCells, anchor, x0, x1, z0, z1,
            shadowSegmentsScratch);

        int sinkQ = (int)MathF.Round(sink * ShadowSinkQuantization);
        LiftingShadowKey key = new LiftingShadowKey(castXQ, castZQ, (byte)fullAlpha, (byte)shadowAlpha, layout,
            sinkQ, rect.Width, rect.Height, rot.AsInt, shadowInfo.volume.x, shadowInfo.volume.z, offset.x,
            offset.z, footprintCenter.x - anchor.x, footprintCenter.z - anchor.z);
        var insideKey = new LiftingShadowPieceKey(key, true);
        var outsideKey = new LiftingShadowPieceKey(key, false);
        if (liftingShadowCache.TryGet(insideKey, out Mesh cachedInside) &&
            liftingShadowCache.TryGet(outsideKey, out Mesh cachedOutside))
        {
            return new LiftingShadowPieces(cachedInside, cachedOutside);
        }

        LiftingShadowPieces pieces = BuildLiftingShadowPieces(fullMesh, exposedMesh, rot.AsQuat, castQ,
            sinkQ / ShadowSinkQuantization, shadowCenter, footprintCenter, shadowSegmentsScratch, x0, x1);
        liftingShadowCache.Add(insideKey, pieces.Inside);
        liftingShadowCache.Add(outsideKey, pieces.Outside);
        return pieces;
    }

    private readonly record struct ShadowSegment(int X, int South, int North);

    [ULS_ScratchBuffer]
    private static readonly List<ShadowSegment> shadowSegmentsScratch = new List<ShadowSegment>();

    private static ulong CollectShadowSegments(CellRect rect, HashSet<IntVec3> memberCells, IntVec3 anchor,
        int x0, int x1, int z0, int z1, List<ShadowSegment> segments)
    {
        segments.Clear();
        ulong hash = 14695981039346656037UL;
        for (int x = x0; x <= x1; x++)
        {
            int z = z0;
            while (z <= z1)
            {
                if (!IsShadowInsideCell(rect, memberCells, x, z))
                {
                    z++;
                    continue;
                }

                int south = z;
                while (IsShadowInsideCell(rect, memberCells, x, south - 1))
                {
                    south--;
                }

                int north = z;
                while (IsShadowInsideCell(rect, memberCells, x, north + 1))
                {
                    north++;
                }

                segments.Add(new ShadowSegment(x, south, north + 1));
                hash = MixShadowLayout(hash, x - anchor.x);
                hash = MixShadowLayout(hash, south - anchor.z);
                hash = MixShadowLayout(hash, north + 1 - anchor.z);
                z = north + 1;
            }
        }

        return MixShadowLayout(hash, segments.Count);
    }

    private static bool IsShadowInsideCell(CellRect rect, HashSet<IntVec3> memberCells, int x, int z)
    {
        IntVec3 cell = new IntVec3(x, 0, z);
        return rect.Contains(cell) || memberCells != null && memberCells.Contains(cell);
    }

    private static ulong MixShadowLayout(ulong hash, int value)
    {
        unchecked
        {
            uint bits = (uint)value;
            for (int i = 0; i < 4; i++)
            {
                hash ^= (byte)(bits >> (i * 8));
                hash *= 1099511628211UL;
            }
        }

        return hash;
    }

    private static LiftingShadowPieces BuildLiftingShadowPieces(Mesh fullMesh, Mesh exposedMesh,
        Quaternion rotation, Vector3 cast, float sink, Vector3 shadowCenter, Vector3 footprintCenter,
        List<ShadowSegment> segments, int x0, int x1)
    {
        List<Vector3> insidePositions = insidePositionsScratch;
        List<Color32> insideColors = insideColorsScratch;
        List<int> insideTriangles = insideTrianglesScratch;
        List<Vector3> outsidePositions = outsidePositionsScratch;
        List<Color32> outsideColors = outsideColorsScratch;
        List<int> outsideTriangles = outsideTrianglesScratch;

        List<ShadowVertex> source = sourceScratch;
        List<ShadowVertex> first = firstScratch;
        List<ShadowVertex> second = secondScratch;
        List<ShadowVertex> result = resultScratch;

        insidePositions.Clear();
        insideColors.Clear();
        insideTriangles.Clear();
        outsidePositions.Clear();
        outsideColors.Clear();
        outsideTriangles.Clear();
        source.Clear();
        first.Clear();
        second.Clear();
        result.Clear();

        BuildShadowTriangleSoup(fullMesh, shadowCenter, rotation, cast);
        for (int i = 0; i < soupWorldPositions.Count; i += 3)
        {
            LoadSoupTriangle(i, source);
            foreach (ShadowSegment segment in segments)
            {
                if (sink >= segment.North - segment.South)
                {
                    continue;
                }

                ClipShadowToRect(source, first, second, result, segment.X, segment.X + 1f,
                    segment.South + sink, segment.North);
                AppendShadowFan(result, footprintCenter, -sink, insidePositions, insideColors, insideTriangles);
            }
        }

        if (exposedMesh != null)
        {
            List<ShadowVertex> column = columnScratch;
            BuildShadowTriangleSoup(exposedMesh, shadowCenter, rotation, cast);
            for (int i = 0; i < soupWorldPositions.Count; i += 3)
            {
                LoadSoupTriangle(i, source);
                int next = 0;
                for (int x = x0; x <= x1; x++)
                {
                    ULS_HalfPlaneClip.Clip(source, first, x == x0 ? float.NegativeInfinity : x, alongX: true,
                        keepGreater: true);
                    ULS_HalfPlaneClip.Clip(first, column, x == x1 ? float.PositiveInfinity : x + 1f, alongX: true,
                        keepGreater: false);
                    float lower = float.NegativeInfinity;
                    for (; next < segments.Count && segments[next].X == x; next++)
                    {
                        ClipShadowBand(column, first, result, lower, segments[next].South);
                        AppendShadowFan(result, footprintCenter, 0f, outsidePositions, outsideColors,
                            outsideTriangles);
                        lower = segments[next].North;
                    }

                    ClipShadowBand(column, first, result, lower, float.PositiveInfinity);
                    AppendShadowFan(result, footprintCenter, 0f, outsidePositions, outsideColors, outsideTriangles);
                }
            }
        }

        Mesh inside = insidePositions.Count > 0
            ? FillLiftingShadowMesh(liftingShadowCache.Rent("uls_lift_shadow_inside"), "uls_lift_shadow_inside", insidePositions,
                insideColors, insideTriangles)
            : null;
        Mesh outside = outsidePositions.Count > 0
            ? FillLiftingShadowMesh(liftingShadowCache.Rent("uls_lift_shadow_outside"), "uls_lift_shadow_outside", outsidePositions,
                outsideColors, outsideTriangles)
            : null;
        return new LiftingShadowPieces(inside, outside);
    }

    private static void BuildShadowTriangleSoup(Mesh shadowMesh, Vector3 center, Quaternion rotation,
        Vector3 cast)
    {
        List<Vector3> meshVertices = soupVertices;
        List<Color32> meshColors = soupColors;
        List<int> meshTriangles = soupTriangles;
        ULS_EngineMeshReader.Positions(shadowMesh, meshVertices);
        ULS_EngineMeshReader.Colors(shadowMesh, meshColors);
        ULS_EngineMeshReader.Triangles(shadowMesh, meshTriangles);
        soupWorldPositions.Clear();
        soupReds.Clear();
        for (int i = 0; i < meshTriangles.Count; i++)
        {
            int index = meshTriangles[i];
            Vector3 world = center + rotation * meshVertices[index];
            world.y = 0f;
            world += cast * (meshColors[index].a / 255f);
            soupWorldPositions.Add(world);
            soupReds.Add(meshColors[index].r);
        }
    }

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> soupVertices = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> soupColors = new List<Color32>();

    [ULS_ScratchBuffer]
    private static readonly List<int> soupTriangles = new List<int>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> soupWorldPositions = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<byte> soupReds = new List<byte>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> insidePositionsScratch = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> insideColorsScratch = new List<Color32>();

    [ULS_ScratchBuffer]
    private static readonly List<int> insideTrianglesScratch = new List<int>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> outsidePositionsScratch = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> outsideColorsScratch = new List<Color32>();

    [ULS_ScratchBuffer]
    private static readonly List<int> outsideTrianglesScratch = new List<int>();

    [ULS_ScratchBuffer]
    private static readonly List<ShadowVertex> sourceScratch = new List<ShadowVertex>(8);

    [ULS_ScratchBuffer]
    private static readonly List<ShadowVertex> firstScratch = new List<ShadowVertex>(8);

    [ULS_ScratchBuffer]
    private static readonly List<ShadowVertex> secondScratch = new List<ShadowVertex>(8);

    [ULS_ScratchBuffer]
    private static readonly List<ShadowVertex> resultScratch = new List<ShadowVertex>(8);

    [ULS_ScratchBuffer]
    private static readonly List<ShadowVertex> columnScratch = new List<ShadowVertex>(8);

    private static void LoadSoupTriangle(int start, List<ShadowVertex> into)
    {
        into.Clear();
        for (int k = 0; k < 3; k++)
        {
            into.Add(new ShadowVertex(soupWorldPositions[start + k], soupReds[start + k]));
        }
    }

    private static void ClipShadowBand(List<ShadowVertex> source, List<ShadowVertex> scratch,
        List<ShadowVertex> result, float minZ, float maxZ)
    {
        ULS_HalfPlaneClip.Clip(source, scratch, minZ, alongX: false, keepGreater: true);
        ULS_HalfPlaneClip.Clip(scratch, result, maxZ, alongX: false, keepGreater: false);
    }

    private static void ClipShadowToRect(List<ShadowVertex> source, List<ShadowVertex> first,
        List<ShadowVertex> second, List<ShadowVertex> result, float minX, float maxX, float minZ, float maxZ)
    {
        ULS_HalfPlaneClip.Clip(source, first, minX, alongX: true, keepGreater: true);
        ULS_HalfPlaneClip.Clip(first, second, maxX, alongX: true, keepGreater: false);
        ULS_HalfPlaneClip.Clip(second, first, minZ, alongX: false, keepGreater: true);
        ULS_HalfPlaneClip.Clip(first, result, maxZ, alongX: false, keepGreater: false);
    }

    private static ShadowVertex LerpShadowVertex(in ShadowVertex from, in ShadowVertex to, float t)
    {
        return new ShadowVertex(Vector3.Lerp(from.Position, to.Position, t),
            (byte)Math.Clamp(MathF.Round(float.Lerp(from.Red, to.Red, Math.Clamp(t, 0f, 1f))), 0f, 255f));
    }

    private static void AppendShadowFan(List<ShadowVertex> polygon, Vector3 footprintCenter, float zOffset,
        List<Vector3> positions, List<Color32> colors, List<int> triangles)
    {
        if (polygon.Count < 3)
        {
            return;
        }

        int start = positions.Count;
        for (int i = 0; i < polygon.Count; i++)
        {
            Vector3 local = polygon[i].Position - footprintCenter;
            local.y = 0f;
            local.z += zOffset;
            positions.Add(local);
            colors.Add(new Color32(polygon[i].Red, 0, 0, 0));
        }

        ULS_HalfPlaneClip.AppendFanTriangles(triangles, start, polygon.Count);
    }

    private static Mesh FillLiftingShadowMesh(Mesh mesh, string name, List<Vector3> positions,
        List<Color32> colors, List<int> triangles)
    {
        ULS_EngineMeshWriter.Rename(mesh, name);
        ULS_EngineMeshWriter.Write(mesh, positions, triangles, colors: colors);
        return mesh;
    }

    private readonly struct ShadowVertex : IULS_ClipVertex<ShadowVertex>
    {
        internal readonly Vector3 Position;
        internal readonly byte Red;

        internal ShadowVertex(Vector3 position, byte red)
        {
            Position = position;
            Red = red;
        }

        public float Along(bool alongX) => alongX ? Position.x : Position.z;

        public static ShadowVertex Lerp(in ShadowVertex from, in ShadowVertex to, float t) =>
            LerpShadowVertex(from, to, t);
    }

    private static Mesh LiftingShadowMesh(ShadowData shadowInfo, float openness01, out int alpha)
    {
        alpha = 0;
        if (shadowInfo == null)
        {
            return null;
        }

        float height01 = Math.Min(1f, shadowInfo.volume.y) * Math.Clamp(1f - openness01, 0f, 1f);
        alpha = Math.Clamp((int)(255f * height01), 0, 255);
        if (alpha <= 0)
        {
            return null;
        }

        float tallness = alpha >= 255 ? 1f : (alpha + 0.5f) / 255f;
        return ShadowMeshPool.GetShadowMesh(shadowInfo.volume.x, shadowInfo.volume.z, tallness);
    }

    internal static void CollectPlatformParts(IntVec3 rootCell, Rot4 rot, IntVec2 footprintSize,
        ULS_ShaftBounds bounds, List<ULS_LiftPart> parts, CellRect? viewRect = null, ThingDef cullDef = null)
    {
        parts.Clear();
        CellRect rect = GenAdj.OccupiedRect(rootCell, rot, footprintSize);
        Vector3 rectCenter = ULS_LiftOverhang.RectCenter(rect);
        float centerX = rectCenter.x;
        float centerZ = rectCenter.z;
        foreach (IntVec3 cell in rect)
        {
            if (viewRect is CellRect view &&
                !ULS_GroupLiftDraw.CellDrawable(bounds.Map, cullDef, cell, view))
            {
                continue;
            }

            int linkMask = bounds.SeamEdgeMask(cell);
            for (int i = 0; i < 4; i++)
            {
                IntVec3 neighbor = cell + GenAdj.CardinalDirections[i];
                if (rect.Contains(neighbor) || bounds.IsSupport(neighbor))
                {
                    linkMask |= 1 << i;
                }
            }

            Vector3 offset = new Vector3(cell.x + 0.5f - centerX, 0f, cell.z + 0.5f - centerZ);
            Material material = MaterialAtlasPool.SubMaterialFromAtlas(ULS_Materials.ControllerPlatformAtlas,
                (LinkDirections)linkMask);
            parts.Add(new ULS_LiftPart(MeshPool.plane10,
                Matrix4x4.TRS(offset, Quaternion.identity, Vector3.one), material, 0,
                bounds.SouthZ(cell.x, rect.minZ) - centerZ, "uls_lift_clip_platform"));
        }
    }

    internal static float LiftingBodyAltitude(Map map, int z)
    {
        return AltitudeLayer.Building.AltitudeFor() - (z + 1) * LiftingRowAltitudeStep(map);
    }

    internal static float LiftingBodyAltitudeShift(Building structure, IntVec3 rootCell, Rot4 rot, Map map)
    {
        return LiftingBodyAltitude(map, GenAdj.OccupiedRect(rootCell, rot, structure.def.Size).minZ) -
               structure.def.Altitude;
    }

    private static float LiftingRowAltitudeStep(Map map)
    {
        return Altitudes.AltInc * 0.5f / Math.Max(1, map.Size.z);
    }

    internal static void CollectParts(Building loweredBuilding, Rot4 rot, IntVec3 rootCell,
        ULS_ShaftBounds bounds, List<ULS_LiftPart> parts, float doorOpen01,
        Building_LiftController cachedLinkMaskOwner = null, int printTurns = 0)
    {
        parts.Clear();
        if (loweredBuilding?.def == null)
        {
            return;
        }

        CellRect rect = GenAdj.OccupiedRect(rootCell, rot, loweredBuilding.def.Size);
        float centerZ = ULS_LiftOverhang.RectCenter(rect).z;
        if (loweredBuilding is Frame frame)
        {
            CollectFrameParts(frame, rot, rootCell, bounds, LiftingFrameMaterials,
                FramePieceAltitudeStep(bounds.Map), parts);
            return;
        }

        Graphic graphic = loweredBuilding.Graphic;
        if (graphic == null)
        {
            return;
        }

        Rot4 imageRot = loweredBuilding.def.rotatable && printTurns != 0 ? new Rot4((rot.AsInt + printTurns) % 4) : rot;
        if (loweredBuilding is Building_Door door)
        {
            CollectDoorParts(door, imageRot, doorOpen01, parts);
            float south = ULS_LiftOverhang.SouthBoundary(rect, bounds) - centerZ;
            for (int i = 0; i < parts.Count; i++)
            {
                parts[i] = parts[i] with { southLineRel = south };
            }

            AppendCompDrawParts(loweredBuilding, rot, south, 0f, parts);
            return;
        }

        float southLine = ULS_LiftOverhang.SouthBoundary(rect, bounds) - centerZ;
        if (graphic is Graphic_Linked linkedGraphic)
        {
            if (ULS_DrawCompatHooks.LinkedPrintsItself?.Invoke(linkedGraphic) == true &&
                TryCollectLinkedOwnPrint(loweredBuilding, rot, rootCell, bounds.Map, southLine, parts,
                    cachedLinkMaskOwner))
            {
                return;
            }

            CollectLinkedParts(linkedGraphic, loweredBuilding, rot, rootCell, bounds, parts,
                cachedLinkMaskOwner, printTurns);
            AppendCompDrawParts(loweredBuilding, rot, southLine, 0f, parts);
            return;
        }

        bool body = CaptureOwnDraw(loweredBuilding, rot);
        AppendOwnDrawn(below: true, southLine, 0f, parts);
        if (body)
        {
            parts.Add(BodyPart(loweredBuilding, imageRot, southLine));
        }

        AppendOwnDrawn(below: false, southLine, 0f, parts);

        CollectTurretTopParts(loweredBuilding, parts, southLine);
    }

    private static ULS_LiftPart BodyPart(Building building, Rot4 rot, float southLineRel)
    {
        if (building.Graphic is Graphic_RandomRotated rotated)
        {
            return RandomRotatedBodyPart(building, rotated, rot, southLineRel);
        }

        Graphic graphic = building.Graphic is Graphic_Random random ? random.SubGraphicFor(building) : building.Graphic;
        return new ULS_LiftPart(graphic.MeshAt(rot),
            Matrix4x4.TRS(graphic.DrawOffset(rot), graphic.QuatFromRot(rot), Vector3.one),
            graphic.MatAt(rot, building), 0, southLineRel, "uls_lift_clip_body");
    }

    private static ULS_LiftPart RandomRotatedBodyPart(Building building, Graphic_RandomRotated rotated, Rot4 rot,
        float southLineRel)
    {
        float maxAngle = building.def.graphicData.onGroundRandomRotateAngle;
        float angle = maxAngle > 0f ? -maxAngle + building.thingIDNumber * 542 % (maxAngle * 2f) : 0f;
        if (building.def.drawerType == DrawerType.RealtimeOnly)
        {
            return new ULS_LiftPart(rotated.MeshAt(rot),
                Matrix4x4.TRS(Vector3.zero, Quaternion.AngleAxis(angle, Vector3.up), Vector3.one),
                rotated.MatSingleFor(building), 0, southLineRel, "uls_lift_clip_body");
        }

        Graphic sub = rotated.SubGraphic;
        return new ULS_LiftPart(sub.MeshAt(rot),
            Matrix4x4.TRS(sub.DrawOffset(rot), sub.QuatFromRot(rot) * Quaternion.Euler(Vector3.up * angle), Vector3.one),
            sub.MatAt(rot, building), 0, southLineRel, "uls_lift_clip_body");
    }

    internal static float StandingDoorOpen01(Building loweredBuilding)
    {
        return loweredBuilding is Building_Door door && door.Open ? 1f : 0f;
    }

    private static void CollectLinkedParts(Graphic_Linked linkedGraphic, Building loweredBuilding, Rot4 rot,
        IntVec3 rootCell, ULS_ShaftBounds bounds, List<ULS_LiftPart> parts,
        Building_LiftController cachedLinkMaskOwner, int printTurns)
    {
        CellRect rect = GenAdj.OccupiedRect(rootCell, rot, loweredBuilding.def.Size);
        Vector3 rectCenter = ULS_LiftOverhang.RectCenter(rect);
        float centerX = rectCenter.x;
        float centerZ = rectCenter.z;
        float rowStep = LiftingRowAltitudeStep(bounds.Map);
        foreach (IntVec3 cell in rect)
        {
            int fullMask = ResolveLinkMask(cachedLinkMaskOwner, loweredBuilding, cell, bounds.Map, rootCell);
            if (printTurns != 0)
            {
                int keep = (0x11 << printTurns) - 0x11;
                fullMask = ((fullMask << printTurns) & ~keep & 255) | ((fullMask >> (4 - printTurns)) & keep);
            }
            Vector3 offset = new Vector3(cell.x + 0.5f - centerX, -(cell.z - rect.minZ) * rowStep,
                cell.z + 0.5f - centerZ);
            if (printTurns != 0) offset = new Rot4(printTurns).AsQuat * offset;
            float south = bounds.SouthZ(cell.x, cell.z) - centerZ;
            int start = parts.Count;
            AppendLinkedCellParts(linkedGraphic, loweredBuilding, loweredBuilding.def, rot, bounds.Map, cell,
                fullMask, offset, linkedGraphic.SubGraphic.MatSingleFor(loweredBuilding), parts);
            for (int i = start; i < parts.Count; i++)
            {
                parts[i] = parts[i] with { southLineRel = south };
            }
        }
    }

    internal static void AppendLinkedCellParts(Graphic_Linked graphic, Thing thing, ThingDef def, Rot4 rot,
        Map map, IntVec3 cell, int fullMask, Vector3 cellOffset, Material subMaterialSource,
        List<ULS_LiftPart> parts)
    {
        LinkDirections linkSet = (LinkDirections)(fullMask & 0xF);
        Material material = MaterialAtlasPool.SubMaterialFromAtlas(subMaterialSource, linkSet);
        parts.Add(new ULS_LiftPart(graphic.SubGraphic.MeshAt(rot),
            Matrix4x4.TRS(cellOffset, Quaternion.identity, Vector3.one), material, 0, 0f,
            "uls_lift_clip_body"));

        if (graphic is Graphic_LinkedAsymmetric)
        {
            AddAsymmetricDoorBorders(cell, map, cellOffset, 0f,
                (thing != null ? thing.def : def)?.graphicData?.asymmetricLink, parts);
        }

        if (graphic.LinkerType != LinkDrawerType.CornerFiller)
        {
            return;
        }

        float halfRowStep = LiftingRowAltitudeStep(map) * 0.5f;
        for (int i = 0; i < 4; i++)
        {
            if ((fullMask & (1 << (4 + i))) == 0 || (fullMask & DiagonalSidePairs[i]) != DiagonalSidePairs[i])
            {
                continue;
            }

            IntVec3 diagonal = GenAdj.DiagonalDirectionsAround[i];
            Vector3 cornerOffset = new Vector3(diagonal.x * CornerFillerOffset,
                halfRowStep, diagonal.z * CornerFillerOffset + 0.09f);
            parts.Add(new ULS_LiftPart(CornerFillerMesh,
                Matrix4x4.TRS(cellOffset + cornerOffset, Quaternion.identity, Vector3.one), material, 0, 0f,
                "uls_lift_clip_corner"));
        }
    }

    private static void AddAsymmetricDoorBorders(IntVec3 cell, Map map, Vector3 cellOffset, float south,
        AsymmetricLinkData asymmetric, List<ULS_LiftPart> parts)
    {
        if (asymmetric == null || !asymmetric.linkToDoors)
        {
            return;
        }

        AddBorder(IntVec3.East, asymmetric.drawDoorBorderEast);
        AddBorder(IntVec3.West, asymmetric.drawDoorBorderWest);

        void AddBorder(IntVec3 dir, AsymmetricLinkData.BorderData border)
        {
            if (border == null)
            {
                return;
            }

            IntVec3 neighbor = cell + dir;
            if (!neighbor.InBounds(map) || neighbor.GetDoor(map) == null)
            {
                return;
            }

            Vector3 position = cellOffset + border.offset + Altitudes.AltIncVect;
            Vector3 size = new Vector3(border.size.x, 1f, border.size.y);
            parts.Add(new ULS_LiftPart(MeshPool.plane10,
                Matrix4x4.TRS(position, Quaternion.identity, size), border.Mat, 0, south,
                "uls_lift_clip_door_border"));
        }
    }

    internal static void DrawKernelParts(List<ULS_LiftPart> parts, Vector3 center, float baseAltitude,
        float altitudeStep, float visible01, float sink, IntVec3 rootCell, Rot4 rot, IntVec2 size,
        ULS_ShaftBounds bounds, float southStartOffset, in ULS_PlatformMotion motion)
    {
        DrawClippedParts(parts, FootprintSideClip(rootCell, rot, size, bounds), center, baseAltitude, altitudeStep,
            visible01, sink, southStartOffset, motion);
    }

    private static void DrawClippedParts(List<ULS_LiftPart> parts, in ULS_SideClipFrame side, Vector3 center,
        float baseAltitude, float altitudeStep, float visible01, float sink, float southStartOffset,
        in ULS_PlatformMotion motion)
    {
        float partSink = motion.SinkOf(sink);
        for (int i = 0; i < parts.Count; i++)
        {
            ULS_LiftPart part = parts[i];
            float south = SouthClipLineRel(part.southLineRel, southStartOffset, partSink);
            ULS_LiftClipLines lines = motion.shaftClip ? side.Lines(south, visible01) : ULS_LiftClipLines.Unbounded;
            Mesh placed = ULS_LiftMeshKernel.Build(part, 0f, ULS_LiftClipLines.Unbounded);
            if (placed == null || ULS_EngineMeshReader.VertexCount(placed) == 0)
            {
                continue;
            }

            Bounds box = placed.bounds;
            box.center -= new Vector3(0f, 0f, partSink);
            if (ULS_WellClip.Outside(box, lines))
            {
                continue;
            }

            Vector3 position = center + motion.offset;
            position.y = baseAltitude + altitudeStep * part.altitudeLevel + motion.offset.y;
            Matrix4x4 matrix = Matrix4x4.TRS(position, Quaternion.identity, Vector3.one);
            bool inside = ULS_WellClip.Inside(box, lines);
            SubmitPart(part, placed, matrix, partSink, lines, inside, companion: false);
            if (part.companion != null)
            {
                SubmitPart(part, placed, matrix, partSink, lines, inside, companion: true);
            }
        }
    }

    private static void SubmitPart(in ULS_LiftPart part, Mesh mesh, Matrix4x4 matrix, float sink,
        in ULS_LiftClipLines lines, bool inside, bool companion)
    {
        Material material = companion ? part.companion : part.material;
        ULS_ClipBuffer clip = ULS_ClipBuffer.None;
        if (!inside)
        {
            Material copy = ULS_InstancedShaders.ClipMaterial(material, ULS_InstancedShaders.Fetch.Single);
            if (copy != null)
            {
                material = copy;
                clip = new ULS_ClipBuffer(new ULS_LiftClipLines(lines.south + matrix.m23, lines.west + matrix.m03,
                    lines.east + matrix.m03, lines.bandTop + matrix.m23));
            }
            else
            {
                mesh = ULS_LiftMeshKernel.Build(part, sink, lines);
                if (mesh == null || ULS_EngineMeshReader.VertexCount(mesh) == 0)
                {
                    return;
                }

                sink = 0f;
            }
        }

        if (companion)
        {
            DrawLiftPartCompanion(mesh, matrix, material, sink, clip);
        }
        else
        {
            DrawLiftPart(mesh, matrix, material, sink, clip);
        }
    }

    internal static bool SouthPinned(float southOverhang)
    {
        return !(southOverhang <= ULS_LiftOverhang.Threshold) &&
               UniversalLiftStructureMod.Settings.requireOverhangSupport;
    }

    internal static float SouthStartOffset(float southLineRel, float opaqueSouthRel, bool pinned)
    {
        return pinned ? 0f : Math.Min(opaqueSouthRel - southLineRel, 0f);
    }

    internal static float SouthClipLineRel(float southLineRel, float startOffset, float sink)
    {
        return southLineRel + Math.Min(0f, startOffset + sink);
    }

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> bodyPartsScratch = new List<ULS_LiftPart>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> bodyPartsScratch2 = new List<ULS_LiftPart>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> sinkPartsScratch = new List<ULS_LiftPart>();

    private const float CornerFillerOffset = 0.25f;

    private static readonly int[] DiagonalSidePairs = { 8 | 4, 8 | 1, 2 | 1, 2 | 4 };

    private static Mesh cornerFillerMesh;

    private static Mesh CornerFillerMesh => cornerFillerMesh ??= BuildCornerFillerMesh();

    private static Mesh BuildCornerFillerMesh()
    {
        ReadOnlySpan<Vector3> positions =
        [
            new Vector3(-0.25f, 0f, -0.25f), new Vector3(-0.25f, 0f, 0.25f),
            new Vector3(0.25f, 0f, 0.25f), new Vector3(0.25f, 0f, -0.25f)
        ];
        ReadOnlySpan<Vector2> uv =
            [new Vector2(0.5f, 0.6f), new Vector2(0.5f, 0.6f), new Vector2(0.5f, 0.6f), new Vector2(0.5f, 0.6f)];
        Mesh mesh = ULS_EngineMeshWriter.NewMesh("uls_lift_corner_filler");
        ULS_EngineMeshWriter.Write(mesh, positions, [0, 1, 2, 0, 2, 3], uv: uv);
        return mesh;
    }

    internal static int ComputeLinkMask(Building loweredBuilding, IntVec3 cell, Map map, IntVec3 parentPos,
        IReadOnlyDictionary<IntVec3, LinkFlags> placedLinks = null, IReadOnlySet<IntVec3> placedDoors = null)
    {
        if (map == null)
        {
            return 0;
        }

        LinkFlags linkFlags = loweredBuilding.def.graphicData?.linkFlags ?? LinkFlags.None;
        Graphic graphic = loweredBuilding.Graphic;
        bool transmitter = graphic is Graphic_LinkedTransmitter;
        AsymmetricLinkData asymmetric = graphic is Graphic_LinkedAsymmetric
            ? loweredBuilding.def.graphicData?.asymmetricLink
            : null;
        int mask = 0;
        for (int i = 0; i < 4; i++)
        {
            IntVec3 side = cell + GenAdj.CardinalDirections[i];
            if (ShouldLinkWith(map, side, linkFlags, parentPos, placedLinks) ||
                (transmitter && TransmitsAt(map, side)) ||
                (asymmetric != null && LinksAsymmetricAt(map, side, asymmetric, placedLinks, placedDoors)))
            {
                mask |= 1 << i;
            }

            if (ShouldLinkWith(map, cell + GenAdj.DiagonalDirectionsAround[i], linkFlags, parentPos, placedLinks))
            {
                mask |= 1 << (4 + i);
            }
        }

        return mask;
    }

    private static bool TransmitsAt(Map map, IntVec3 cell)
    {
        return cell.InBounds(map) && map.powerNetGrid.TransmittedPowerNetAt(cell) != null;
    }

    private static bool LinksAsymmetricAt(Map map, IntVec3 cell, AsymmetricLinkData asymmetric,
        IReadOnlyDictionary<IntVec3, LinkFlags> placedLinks, IReadOnlySet<IntVec3> placedDoors)
    {
        if (!cell.InBounds(map))
        {
            return false;
        }

        LinkFlags present = map.linkGrid.LinkFlagsAt(cell);
        if (placedLinks != null && placedLinks.TryGetValue(cell, out LinkFlags placed))
        {
            present |= placed;
        }

        if ((present & asymmetric.linkFlags) != 0)
        {
            return true;
        }

        return asymmetric.linkToDoors &&
               (cell.GetDoor(map) != null || (placedDoors != null && placedDoors.Contains(cell)));
    }

    internal static int ResolveLinkMask(Building_LiftController cachedLinkMaskOwner, Building loweredBuilding,
        IntVec3 cell, Map map, IntVec3 rootCell)
    {
        return cachedLinkMaskOwner != null && cachedLinkMaskOwner.TryGetLoweredLinkMask(cell, out int cachedMask)
            ? cachedMask
            : ComputeLinkMask(loweredBuilding, cell, map, rootCell);
    }

    private static bool ShouldLinkWith(Map map, IntVec3 cell, LinkFlags linkFlags, IntVec3 parentPos,
        IReadOnlyDictionary<IntVec3, LinkFlags> placedLinks)
    {
        if (!cell.InBounds(map))
        {
            return (linkFlags & LinkFlags.MapEdge) != 0;
        }

        if (ModsConfig.OdysseyActive &&
            ((map.terrainGrid.FoundationAt(cell)?.IsSubstructure ?? false) !=
             (map.terrainGrid.FoundationAt(parentPos)?.IsSubstructure ?? false)))
        {
            return false;
        }

        LinkFlags present = map.linkGrid.LinkFlagsAt(cell);
        if (placedLinks != null && placedLinks.TryGetValue(cell, out LinkFlags placed))
        {
            present |= placed;
        }

        return (present & linkFlags) != 0;
    }
}
