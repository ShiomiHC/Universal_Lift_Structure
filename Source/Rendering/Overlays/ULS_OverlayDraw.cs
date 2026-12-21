using System.Runtime.InteropServices;

namespace Universal_Lift_Structure;

[StaticConstructorOnStartup]
internal static class ULS_OverlayDraw
{
    internal const float AltCellMarkShadow = 0.0017f;
    internal const float AltCellMark = 0.0020f;
    internal const float AltScan = 0.0023f;
    internal const float AltPowerRange = 0.0026f;
    internal const float AltGroupOutline = 0.0032f;
    internal const float AltProblemCell = 0.0035f;
    internal const float AltOverhangBand = 0.00365f;
    internal const float AltPlacementGlow = 0.0038f;
    internal const float AltPlacementGlowInner = 0.0040f;
    internal const float AltLiftIndicator = AltPlacementGlowInner + 0.001f;

    private const float IndicatorSize = 0.6f;
    private const float IndicatorTravel = 0.35f;
    private const float IndicatorPeriod = 1f;
    private const float IndicatorAlpha = 0.85f;
    private const float StoppedAlpha = 0.35f;
    private static readonly Texture2D IndicatorTex = ContentFinder<Texture2D>.Get("UI/Overlays/ULS/LiftIndicator");

    internal const float SelectedOutlineAlpha = 0.9f;
    internal const float CellMarkAlpha = 0.6f;
    internal static readonly Color OverhangColor = ULS_Palette.OverhangUncovered.ToTransparent(0.45f);
    private static readonly Color PlacementGlowColor = ULS_Palette.WaterUnsupported.ToTransparent(0.95f);
    private const float CellMarkWidth = 0.06f;
    private const float CellMarkInset = 0.08f;

    private const float CellMarkShadowPad = 0.025f;


    private const int InstanceBatchLimit = 1023;

    private static readonly Texture2D EdgeTex = ContentFinder<Texture2D>.Get("UI/Overlays/ULS/Edge");
    private static readonly Texture2D CornerTex = ContentFinder<Texture2D>.Get("UI/Overlays/ULS/Corner");

    static ULS_OverlayDraw()
    {
        EdgeTex.wrapMode = TextureWrapMode.Clamp;
        CornerTex.wrapMode = TextureWrapMode.Clamp;
    }

    [ULS_ScratchBuffer]
    private static readonly HashSet<IntVec3> TmpCellSet = new();
    [ULS_ScratchBuffer]
    private static readonly List<Matrix4x4> TmpMatrices = new();
    [ULS_ScratchBuffer]
    private static readonly List<Matrix4x4> TmpShadowMatrices = new();

    private static readonly Dictionary<Material, Material> OverhangFlashMaterials = new();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> TmpFlashParts = new();

    internal static void DrawLiftIndicators(Map map, IEnumerable<ULS_GroupLiftRun> runs, CellRect viewRect)
    {
        using var lease = new PooledList<Building_LiftController>(out var members);
        float phase = Find.TickManager.Paused ? 0.5f : RealTime.LastRealTime / IndicatorPeriod % 1f;
        float offset = (phase - 0.5f) * IndicatorTravel;
        float alpha = IndicatorAlpha * MathF.Sin(MathF.PI * phase);
        float y = OverlayY(AltLiftIndicator);
        Vector3 size = new Vector3(IndicatorSize, 1f, IndicatorSize);
        ULS_LiftRenderView renderView = map.GetComponent<ULS_ControllerGroupMapComponent>().RenderView;
        TmpMatrices.Clear();
        TmpShadowMatrices.Clear();
        foreach (ULS_GroupLiftRun run in runs)
        {
            if (run.settled ||
                renderView.TryGetDrawCullRect(run, out CellRect bounds, out _, out _) && !bounds.Overlaps(viewRect))
            {
                continue;
            }

            bool stopped = run.frozen || run.held;
            bool lowering = run.direction == ULS_LiftDirection.Lowering;
            Quaternion rotation = lowering ? Rot4.South.AsQuat : Quaternion.identity;
            List<Matrix4x4> batch = stopped ? TmpShadowMatrices : TmpMatrices;
            run.CollectDrawMembers(members);
            foreach (Building_LiftController member in members)
            {
                if (member.Map != map ||
                    !viewRect.Contains(member.Position) || member.Position.Fogged(map))
                {
                    continue;
                }

                Vector3 center = member.Position.ToVector3Shifted();
                center.y = y;
                center = ULS_MapDrawing.Point(center);
                center.z += stopped ? 0f : lowering ? -offset : offset;
                Matrix4x4 matrix = Matrix4x4.TRS(center, rotation, size);
                ULS_DrawCompatHooks.PlaceLiftIndicator?.Invoke(member.Position, ref matrix);
                batch.Add(matrix);
            }
        }

        Flush(TmpMatrices, IndicatorTex, new Color(1f, 1f, 1f, alpha), ShaderDatabase.MetaOverlay);
        Flush(TmpShadowMatrices, IndicatorTex, new Color(1f, 1f, 1f, StoppedAlpha), ShaderDatabase.MetaOverlay);
    }

    internal static float OverlayY(float altOffset)
    {
        return ULS_DrawCompatHooks.OverlayAltitude?.Invoke(altOffset) ?? AltitudeLayer.MetaOverlays.AltitudeFor() + altOffset;
    }

    internal static void DrawOutline(ULS_ReadOnlyListView<IntVec3> cells, Color color, float altOffset, bool outside = false,
        float outset = 0f, Shader shader = null)
    {
        TmpCellSet.Clear();
        AddToCellSet(cells);

        CellRect view = ULS_MapDrawing.View;
        float y = OverlayY(altOffset);
        CollectOutlineEdges(view, y, outside, outset, TmpMatrices);
        Flush(TmpMatrices, EdgeTex, color, shader);

        if (outside)
        {
            CollectOutsideCorners(view, y, outset, TmpMatrices);
            Flush(TmpMatrices, CornerTex, color, shader);
        }

        TmpCellSet.Clear();
    }

    internal sealed class OutlineCache
    {
        internal readonly List<Matrix4x4> edges = new();
        internal readonly List<Matrix4x4> corners = new();
        private bool valid;
        private float y;

        internal void Invalidate()
        {
            valid = false;
        }

        internal bool IsValidFor(float worldY) => valid && y == worldY;

        internal void MarkBuilt(float worldY)
        {
            valid = true;
            y = worldY;
        }
    }

    internal static void DrawOutlineCached(List<IntVec3> cells, OutlineCache cache, Color color, float altOffset,
        bool outside = false, float outset = 0f, Shader shader = null)
    {
        float y = OverlayY(altOffset);
        if (!cache.IsValidFor(y))
        {
            cache.edges.Clear();
            cache.corners.Clear();
            TmpCellSet.Clear();
            AddToCellSet(cells);
            CollectOutlineEdges(null, y, outside, outset, cache.edges);
            if (outside)
            {
                CollectOutsideCorners(null, y, outset, cache.corners);
            }

            TmpCellSet.Clear();
            cache.MarkBuilt(y);
        }

        Submit(cache.edges, EdgeTex, color, shader);
        if (outside)
        {
            Submit(cache.corners, CornerTex, color, shader);
        }
    }

    private static void CollectOutlineEdges(CellRect? view, float y, bool outside, float outset,
        List<Matrix4x4> into)
    {
        foreach (IntVec3 cell in TmpCellSet)
        {
            if (view.HasValue && !view.Value.Contains(cell))
            {
                continue;
            }

            for (int i = 0; i < 4; i++)
            {
                IntVec3 neighbor = cell + GenAdj.CardinalDirections[i];
                if (TmpCellSet.Contains(neighbor))
                {
                    continue;
                }

                Vector3 center = (outside ? neighbor : cell).ToVector3Shifted();
                float length = 1f;
                if (outset > 0f)
                {
                    IntVec3 normalCell = GenAdj.CardinalDirections[i];
                    IntVec3 alongCell = new IntVec3(-normalCell.z, 0, normalCell.x);
                    float extPlus = OutsetEndExtension(cell, alongCell, normalCell, outset);
                    float extMinus = OutsetEndExtension(cell, new IntVec3(-alongCell.x, 0, -alongCell.z), normalCell, outset);
                    length += extPlus + extMinus;
                    center += normalCell.ToVector3() * outset + alongCell.ToVector3() * ((extPlus - extMinus) / 2f);
                }

                center.y = y;
                Quaternion rot = new Rot4(outside ? (i + 2) % 4 : i).AsQuat;
                into.Add(Matrix4x4.TRS(center, rot, new Vector3(length, 1f, 1f)));
            }
        }
    }

    internal static void DrawGroupOutline(ULS_ReadOnlyListView<IntVec3> cells, Color color)
    {
        float curtainHeight = ULS_DrawCompatHooks.GroupOutlineCurtainHeight?.Invoke() ?? 0f;
        if (curtainHeight <= 0f)
        {
            DrawOutline(cells, color, AltGroupOutline, outside: true, outset: ULS_ControllerFrame.FrameWidth);
            return;
        }

        TmpCellSet.Clear();
        AddToCellSet(cells);
        CellRect view = ULS_MapDrawing.View;
        Map map = ULS_MapDrawing.projectedMap ?? Find.CurrentMap;
        float groundY = OverlayY(AltGroupOutline);
        const float frameWidth = ULS_ControllerFrame.FrameWidth;
        foreach (IntVec3 cell in TmpCellSet)
        {
            if (!view.Contains(cell))
            {
                continue;
            }

            float baseY = groundY + FrameTopAt(map, cell);
            for (int i = 0; i < 4; i++)
            {
                IntVec3 normalCell = GenAdj.CardinalDirections[i];
                if (TmpCellSet.Contains(cell + normalCell))
                {
                    continue;
                }

                IntVec3 alongCell = new IntVec3(-normalCell.z, 0, normalCell.x);
                float extPlus = OutsetEndExtension(cell, alongCell, normalCell, frameWidth);
                float extMinus = OutsetEndExtension(cell, new IntVec3(-alongCell.x, 0, -alongCell.z), normalCell, frameWidth);
                Vector3 normal = normalCell.ToVector3();
                Vector3 along = alongCell.ToVector3();
                Vector3 center = cell.ToVector3Shifted() + normal * (0.5f + frameWidth) +
                                 along * ((extPlus - extMinus) / 2f);
                center.y = baseY + curtainHeight / 2f;
                AddCurtain(center, normal, 1f + extPlus + extMinus, curtainHeight);
            }
        }

        Flush(TmpMatrices, EdgeTex, color);
        TmpCellSet.Clear();
    }

    private static float FrameTopAt(Map map, IntVec3 cell)
    {
        Building_LiftController controller = map.thingGrid.ThingAt<Building_LiftController>(cell);
        return controller != null && ULS_ControllerPaint.Of(controller).Drawn &&
               ULS_LiftPresenter.ControllerModelTopsFor(controller, out ControllerModelTops tops)
            ? tops.frame
            : 0f;
    }

    private static float OutsetEndExtension(IntVec3 cell, IntVec3 alongDir, IntVec3 normalDir, float outset)
    {
        IntVec3 next = cell + alongDir;
        if (TmpCellSet.Contains(next + normalDir))
        {
            return -outset;
        }

        return TmpCellSet.Contains(next) ? 0f : outset;
    }

    private static void AddCurtain(Vector3 center, Vector3 normal, float length, float height)
    {
        float yaw = MathF.Atan2(normal.x, normal.z) * (180f / MathF.PI);
        Quaternion stand = Quaternion.AngleAxis(90f, Vector3.right);
        var scale = new Vector3(length, 1f, height);
        TmpMatrices.Add(Matrix4x4.TRS(center, Quaternion.AngleAxis(yaw, Vector3.up) * stand, scale));
        TmpMatrices.Add(Matrix4x4.TRS(center, Quaternion.AngleAxis(yaw + 180f, Vector3.up) * stand, scale));
    }

    internal static void DrawPlacementGlow(List<IntVec3> cells)
    {
        DrawOutline(cells, PlacementGlowColor, AltPlacementGlow, outside: true, shader: ShaderDatabase.MetaOverlay);
        DrawOutline(cells, PlacementGlowColor, AltPlacementGlowInner, shader: ShaderDatabase.MetaOverlay);
    }

    private static void CollectOutsideCorners(CellRect? view, float y, float outset, List<Matrix4x4> into)
    {
        foreach (IntVec3 cell in TmpCellSet)
        {
            if (view.HasValue && !view.Value.Contains(cell))
            {
                continue;
            }

            for (int dx = -1; dx <= 1; dx += 2)
            {
                for (int dz = -1; dz <= 1; dz += 2)
                {
                    IntVec3 diagonal = new IntVec3(cell.x + dx, 0, cell.z + dz);
                    if (TmpCellSet.Contains(diagonal) || TmpCellSet.Contains(new IntVec3(cell.x + dx, 0, cell.z)) ||
                        TmpCellSet.Contains(new IntVec3(cell.x, 0, cell.z + dz)))
                    {
                        continue;
                    }

                    int rot = dx == 1 ? (dz == -1 ? 0 : 3) : (dz == -1 ? 1 : 2);
                    Vector3 center = diagonal.ToVector3Shifted() + new Vector3(dx * outset, 0f, dz * outset);
                    center.y = y;
                    into.Add(Matrix4x4.TRS(center, new Rot4(rot).AsQuat, Vector3.one));
                }
            }
        }
    }

    internal static Material InsetFrameMaterial(Color color, bool ghostCell)
    {
        return MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.MetaOverlay, color,
            renderQueue: ghostCell ? InsetFrameGhostCellQueue : InsetFrameQueue);
    }

    internal const int InsetFrameQueue = 2900;
    internal const int InsetFrameGhostCellQueue = 2901;

    internal static void PrintInsetFrame(SectionLayer layer, IntVec3 cell, Material frame, Material shadow)
    {
        float y = OverlayY(AltCellMark);
        float shadowY = OverlayY(AltCellMarkShadow);
        const float half = 0.5f - CellMarkInset - CellMarkWidth / 2f;
        const float length = 1f - 2f * CellMarkInset;
        const float shadowWidth = CellMarkWidth + 2f * CellMarkShadowPad;
        Vector3 center = cell.ToVector3Shifted();
        for (int i = 0; i < 4; i++)
        {
            IntVec3 dir = GenAdj.CardinalDirections[i];
            bool northSouth = dir.x == 0;
            float barLength = northSouth ? length : length - 2f * CellMarkWidth;
            float shadowLength = northSouth
                ? length + 2f * CellMarkShadowPad
                : length - 2f * CellMarkWidth - 2f * CellMarkShadowPad;
            Vector3 barCenter = center + new Vector3(dir.x, 0f, dir.z) * half;
            barCenter.y = shadowY;
            PrintBar(layer, shadow, barCenter, northSouth, shadowLength, shadowWidth);
            barCenter.y = y;
            PrintBar(layer, frame, barCenter, northSouth, barLength, CellMarkWidth);
        }
    }

    private static void PrintBar(SectionLayer layer, Material material, Vector3 center, bool northSouth,
        float length, float width)
    {
        Vector2 size = northSouth ? new Vector2(length, width) : new Vector2(width, length);
        Printer_Plane.PrintPlane(layer, center, size, material, topVerticesAltitudeBias: 0f);
    }

    internal static void DrawOverhangFlashes(Map map, List<ULS_OverhangBand> bands)
    {
        if (bands.Count == 0 || ULS_MapDrawing.Print != Rot4.North)
        {
            return;
        }

        CellRect view = ULS_MapDrawing.View;
        foreach (ULS_OverhangBand band in bands)
        {
            Building owner = band.owner;
            if (owner is not { Spawned: true } || owner.Map != map || band.band.width <= 0f || band.band.height <= 0f ||
                !view.Overlaps(owner.OccupiedRect()))
            {
                continue;
            }

            bool drawn;
            using (new ULS_DrawAnchorScope(owner.Position))
            {
                drawn = ULS_DrawCompatHooks.DrawOverhangFlash3D?.Invoke(owner, band.band) == true;
            }

            if (drawn)
            {
                continue;
            }

            DrawOverhangFlash2D(map, owner, band.band);
        }
    }

    private static void DrawOverhangFlash2D(Map map, Building owner, Rect band)
    {
        if (!ULS_Utility.TryGetControllerAt(map, owner.Position, out Building_LiftController controller))
        {
            return;
        }

        IntVec3 root = owner.Position;
        Rot4 rot = Building_LiftController.StandingRotation(owner, map);
        ULS_LiftClipRenderer.CollectParts(owner, rot, root, ULS_ShaftBounds.ForVerdict(map, controller.ControllerGroupId),
            TmpFlashParts, ULS_LiftClipRenderer.StandingDoorOpen01(owner));
        Vector3 center = ULS_LiftOverhang.RectCenter(GenAdj.OccupiedRect(root, rot, owner.def.Size));
        Rect keep = new Rect(band.xMin - center.x, band.yMin - center.z, band.width, band.height);
        center.y = OverlayY(AltOverhangBand);
        Matrix4x4 matrix = Matrix4x4.Translate(center);
        foreach (ULS_LiftPart part in TmpFlashParts)
        {
            if (part.material == null)
            {
                continue;
            }

            Mesh mesh = ULS_LiftMeshKernel.BuildRect(part, keep, "uls_overhang_flash");
            if (mesh == null || ULS_EngineMeshReader.VertexCount(mesh) == 0)
            {
                continue;
            }

            ULS_MeshDraw.Draw(mesh, matrix, OverhangFlashMaterial(part.material), ULS_ClipBuffer.None);
        }

        TmpFlashParts.Clear();
    }

    internal static Material OverhangFlashMaterial(Material source)
    {
        if (!OverhangFlashMaterials.TryGetValue(source, out Material flash))
        {
            flash = NewOverhangFlashMaterial(source);
            OverhangFlashMaterials[source] = flash;
        }

        SyncOverhangFlashTexture(flash, source);
        return flash;
    }

    internal static Material NewOverhangFlashMaterial(Material source)
    {
        var flash = new Material(ULS_ShaderDefOf.ULS_OverhangFlash.Shader)
        {
            name = source.name + "_ULSOverhangFlash",
            color = ULS_Palette.OverhangUncovered
        };
        SyncOverhangFlashTexture(flash, source);
        return flash;
    }

    internal static void SyncOverhangFlashTexture(Material flash, Material source)
    {
        if (flash.mainTexture != source.mainTexture || flash.mainTextureScale != source.mainTextureScale ||
            flash.mainTextureOffset != source.mainTextureOffset)
        {
            flash.mainTexture = source.mainTexture ?? BaseContent.WhiteTex;
            flash.mainTextureScale = source.mainTextureScale;
            flash.mainTextureOffset = source.mainTextureOffset;
        }
    }

    internal static void ClearOverhangFlashMaterials()
    {
        foreach (Material material in OverhangFlashMaterials.Values)
        {
            UnityEngine.Object.Destroy(material);
        }

        OverhangFlashMaterials.Clear();
    }

    internal static bool IsOverhangFlashCacheEmpty => OverhangFlashMaterials.Count == 0;

    private static void AddToCellSet(ULS_ReadOnlyListView<IntVec3> cells)
    {
        for (int i = 0; i < cells.Count; i++)
        {
            TmpCellSet.Add(cells[i]);
        }
    }

    private static void Flush(List<Matrix4x4> matrices, Texture2D tex, Color color, Shader shader = null)
    {
        Submit(matrices, tex, color, shader);
        matrices.Clear();
    }

    private static void Submit(List<Matrix4x4> matrices, Texture2D tex, Color color, Shader shader = null)
    {
        if (matrices.Count == 0)
        {
            return;
        }

        Material mat = MaterialPool.MatFrom(tex, shader ?? ShaderDatabase.Transparent, color, renderQueue: 2900);
        mat.enableInstancing = true;

        if (ULS_MapDrawing.ProjectPoint != null && tex == IndicatorTex)
        {
            foreach (Matrix4x4 matrix in matrices)
                ULS_MeshDraw.DrawSubmitted(MeshPool.plane10, matrix, mat, 0, 0, null, 0, ULS_ClipBuffer.None);
            return;
        }

        if (matrices.Count <= InstanceBatchLimit)
        {
            ULS_MeshDraw.DrawInstanced(MeshPool.plane10, mat, matrices, ULS_ClipBuffer.None);
        }
        else
        {
            for (int start = 0; start < matrices.Count; start += InstanceBatchLimit)
            {
                int count = Math.Min(InstanceBatchLimit, matrices.Count - start);
                ULS_MeshDraw.DrawInstanced(MeshPool.plane10, mat,
                    CollectionsMarshal.AsSpan(matrices).Slice(start, count), ULS_ClipBuffer.None);
            }
        }
    }

    private const float ScanStripeAlpha = 0.35f;

    private const float ScanBandWidth = 0.2f;

    private const float ScanStripesPerCell = 6f;
    private const float ScanStripeDuty = 0.4f;

    private static readonly int StripeId = Shader.PropertyToID("_Stripe");

    internal sealed class ScanBandCache
    {
        internal readonly List<Matrix4x4> quads = new();
        private bool valid;
        private float y;

        internal void Invalidate()
        {
            valid = false;
        }

        internal bool IsValidFor(float worldY) => valid && y == worldY;

        internal void MarkBuilt(float worldY)
        {
            valid = true;
            y = worldY;
        }
    }

    internal static void DrawScanBand(List<IntVec3> cells, Color color)
    {
        CellRect view = ULS_MapDrawing.View;
        float y = OverlayY(AltScan);
        TmpCellSet.Clear();
        AddToCellSet(cells);
        TmpMatrices.Clear();
        foreach (IntVec3 cell in cells)
        {
            if (view.Contains(cell))
            {
                CollectBandQuads(cell, y, TmpMatrices);
            }
        }

        TmpCellSet.Clear();
        SubmitScanBand(TmpMatrices, color);
        TmpMatrices.Clear();
    }

    internal static void DrawScanBandCached(List<IntVec3> cells, ScanBandCache cache, Color color)
    {
        float y = OverlayY(AltScan);
        if (!cache.IsValidFor(y))
        {
            cache.quads.Clear();
            TmpCellSet.Clear();
            AddToCellSet(cells);
            foreach (IntVec3 cell in cells)
            {
                CollectBandQuads(cell, y, cache.quads);
            }

            TmpCellSet.Clear();
            cache.MarkBuilt(y);
        }

        SubmitScanBand(cache.quads, color);
    }

    private static void SubmitScanBand(List<Matrix4x4> quads, Color color)
    {
        if (quads.Count == 0)
        {
            return;
        }

        Color tint = color.ToTransparent(ScanStripeAlpha);
        MaterialPool.MatFrom(BaseContent.WhiteTex, ULS_ShaderDefOf.ULS_ScanStripe.Shader, tint, renderQueue: 2900)
            .SetVector(StripeId, new Vector4(ScanStripesPerCell, ScanStripeDuty, 0f, 0f));
        Submit(quads, BaseContent.WhiteTex, tint, ULS_ShaderDefOf.ULS_ScanStripe.Shader);
    }

    private static void CollectBandQuads(IntVec3 cell, float y, List<Matrix4x4> into)
    {
        bool north = !TmpCellSet.Contains(cell + IntVec3.North);
        bool south = !TmpCellSet.Contains(cell + IntVec3.South);
        bool east = !TmpCellSet.Contains(cell + IntVec3.East);
        bool west = !TmpCellSet.Contains(cell + IntVec3.West);
        float x0 = cell.x;
        float z0 = cell.z;
        float w = ScanBandWidth;

        if (north)
        {
            into.Add(QuadMatrix(x0, z0 + 1f - w, x0 + 1f, z0 + 1f, y));
        }

        if (south)
        {
            into.Add(QuadMatrix(x0, z0, x0 + 1f, z0 + w, y));
        }

        float zLow = south ? z0 + w : z0;
        float zHigh = north ? z0 + 1f - w : z0 + 1f;
        if (west)
        {
            into.Add(QuadMatrix(x0, zLow, x0 + w, zHigh, y));
        }

        if (east)
        {
            into.Add(QuadMatrix(x0 + 1f - w, zLow, x0 + 1f, zHigh, y));
        }

        if (!north && !east && !TmpCellSet.Contains(cell + IntVec3.NorthEast))
        {
            into.Add(QuadMatrix(x0 + 1f - w, z0 + 1f - w, x0 + 1f, z0 + 1f, y));
        }

        if (!north && !west && !TmpCellSet.Contains(cell + IntVec3.NorthWest))
        {
            into.Add(QuadMatrix(x0, z0 + 1f - w, x0 + w, z0 + 1f, y));
        }

        if (!south && !east && !TmpCellSet.Contains(cell + IntVec3.SouthEast))
        {
            into.Add(QuadMatrix(x0 + 1f - w, z0, x0 + 1f, z0 + w, y));
        }

        if (!south && !west && !TmpCellSet.Contains(cell + IntVec3.SouthWest))
        {
            into.Add(QuadMatrix(x0, z0, x0 + w, z0 + w, y));
        }
    }

    private static Matrix4x4 QuadMatrix(float x0, float z0, float x1, float z1, float y)
    {
        return Matrix4x4.TRS(new Vector3((x0 + x1) / 2f, y, (z0 + z1) / 2f), Quaternion.identity,
            new Vector3(x1 - x0, 1f, z1 - z0));
    }
}
