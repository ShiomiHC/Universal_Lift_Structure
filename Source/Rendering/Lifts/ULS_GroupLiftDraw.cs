namespace Universal_Lift_Structure;

internal static class ULS_GroupLiftDraw
{
    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> platformPartsScratch = new List<ULS_LiftPart>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_PlatformPawnDraw.LoweredDraw> loweredDrawsScratch = new List<ULS_PlatformPawnDraw.LoweredDraw>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_GroupLiftRun> visibleRunsScratch = new List<ULS_GroupLiftRun>();

    internal const int RunViewMargin = 2;

    internal static void DrawMapFrame(Map map, CellRect viewRect)
    {
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (ULS_LiftPresentation.AnimationActive(map))
        {
            DrawRuns(map, groupComp.LiftRuns.InFlightLiftRuns, viewRect);
        }
        else if (ULS_LiftPresentation.IndicatorActive(map) && !WorldComponent_GravshipController.CutsceneInProgress)
        {
            ULS_OverlayDraw.DrawLiftIndicators(map, groupComp.LiftRuns.InFlightLiftRuns, viewRect);
        }

        ULS_LiftPresenter.ForView(map).DrawSettled(map, groupComp, viewRect);
    }

    internal static void DrawRuns(Map map, IEnumerable<ULS_GroupLiftRun> runs, CellRect viewRect)
    {
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        List<ULS_GroupLiftRun> visible = visibleRunsScratch;
        visible.Clear();
        foreach (ULS_GroupLiftRun run in runs)
        {
            if (run.settled)
            {
                continue;
            }

            if (groupComp == null || IsRunInView(groupComp, run, viewRect, RunViewMargin))
            {
                visible.Add(run);
            }
            else
            {
                ULS_GroupDrawContext.PrepareOffView(map, run);
            }
        }

        BeginBatches();
        try
        {
            for (int i = 0; i < visible.Count; i++)
            {
                Draw(ULS_GroupDrawContext.For(map, visible[i]), viewRect);
            }

            FlushBatches();
        }
        finally
        {
            EndBatches();
            visible.Clear();
        }
    }

    internal static bool IsRunInView(ULS_ControllerGroupMapComponent groupComp, ULS_GroupLiftRun run,
        CellRect viewRect, int margin)
    {
        if (!ULS_LiftPresenter.For(run).CullsByView ||
            !groupComp.RenderView.TryGetDrawCullRect(run, out CellRect rect, out float sunShadowHeight, out bool always) ||
            always)
        {
            return true;
        }

        int rowShift = ULS_LiftPresenter.For(run).ViewRowShift(run);
        if (rowShift != 0)
        {
            rect = rect.MovedBy(0, rowShift);
        }

        rect = rect.ExpandedBy(margin);
        if (rect.Overlaps(viewRect))
        {
            return true;
        }

        Vector3 cast = ULS_LiftClipRenderer.QuantizedShadowCast() * sunShadowHeight;
        int dx = cast.x >= 0f ? (int)MathF.Ceiling(cast.x) : (int)MathF.Floor(cast.x);
        int dz = cast.z >= 0f ? (int)MathF.Ceiling(cast.z) : (int)MathF.Floor(cast.z);
        CellRect reach = new CellRect(rect.minX + Math.Min(0, dx), rect.minZ + Math.Min(0, dz),
            rect.Width + Math.Abs(dx), rect.Height + Math.Abs(dz));
        return reach.Overlaps(viewRect);
    }

    internal static void Draw(ULS_GroupDrawContext context, CellRect viewRect)
    {
        if (context == null || context.run == null || context.map == null)
        {
            return;
        }

        PassSerial++;
        try
        {
            if (ULS_LiftShadowBatch.IsOpen)
            {
                if (!ULS_LiftPartBatch.IsOpen)
                {
                    throw new InvalidOperationException(
                        ULS_LogText.ThrowText("ULS_Log_Throw_Visual_PartBatch_WindowReentry"));
                }

                DrawCore(context, viewRect);
                return;
            }

            BeginBatches();
            try
            {
                DrawCore(context, viewRect);
                FlushBatches();
            }
            finally
            {
                EndBatches();
            }
        }
        finally
        {
            PassSerial++;
        }
    }

    private static void BeginBatches()
    {
        ULS_LiftShadowBatch.Begin();
        try
        {
            ULS_LiftPartBatch.Begin();
        }
        catch
        {
            ULS_LiftShadowBatch.End();
            throw;
        }
    }

    private static void FlushBatches()
    {
        ULS_LiftPartBatch.Flush();
        ULS_LiftShadowBatch.Flush();
    }

    private static void EndBatches()
    {
        ULS_LiftPartBatch.End();
        ULS_LiftShadowBatch.End();
    }

    internal static int PassSerial;

    private static void DrawCore(ULS_GroupDrawContext context, CellRect viewRect)
    {

        using var anchor = new ULS_DrawAnchorScope(context.members.Count > 0
            ? context.members[0].Position
            : IntVec3.Invalid);
        ULS_LiftPresenter presenter = context.presenter;
        bool aboveView = context.members.Count > 0 && presenter.DrawsAboveView(context);
        using var above = new ULS_AnchorAboveViewScope(aboveView);
        if (aboveView)
        {
            viewRect = CellRect.WholeMap(context.map);
        }

        ULS_ShaftBounds bounds = ULS_ShaftBounds.FromContext(context);
        if (context.inPillarSegment)
        {
            presenter.DrawPillarSegment(context, viewRect);
            presenter.DrawPillarRiders(context, viewRect);
            return;
        }

        _ = context.EdgeStarts;
        presenter.DrawPlatformPlates(context, viewRect);
        foreach (Building_LiftController member in context.members)
        {
            presenter.DrawMember(context, member, bounds, viewRect);
        }

        bool compress = context.inCoverSegment && presenter.CompressesCoverDepth;
        if (compress)
        {
            ULS_CoverDepth.Begin(ULS_ControllerFrame.CoverCloseBottom);
        }

        try
        {
            presenter.DrawPlatformContents(context, bounds, viewRect);
            presenter.DrawStructureBatch(context, viewRect);

            for (int i = 0; i < context.StructureCount; i++)
            {
                ULS_GroupDrawStructure item = context.StructureAt(i);
                if (ThingDrawable(context.map, item.structure.def, item.drawCell, item.drawBounds, viewRect))
                {
                    presenter.DrawStructure(context, item, bounds);
                }

                presenter.DrawStructureBatchAfter(context, i);
            }

            presenter.DrawContactShadowBatch(context, viewRect);
            using (new ULS_AnchorAboveViewScope(false))
            {
                ULS_LiftSunShadowDraw.Draw(context);
            }

            presenter.DrawCracks(context, bounds, viewRect);
            presenter.DrawLoweredPawns(context, viewRect);
            if (aboveView)
            {
                presenter.DrawMapSideRidersAboveView(context);
            }
        }
        finally
        {
            if (compress)
            {
                ULS_CoverDepth.End();
            }
        }

        if (context.inCoverSegment)
        {
            using (new ULS_AnchorAboveViewScope(false))
            {
                presenter.DrawCoverClose(context, viewRect);
            }
        }

        presenter.DrawNeighborSoftShadow(context, viewRect);
    }

    internal static void DrawMemberPillarCells(ULS_GroupDrawContext context, Building_LiftController member,
        CellRect viewRect, float pillarSink01)
    {
        foreach (IntVec3 cell in member.OccupiedRect())
        {
            if (CellDrawable(context.map, member.def, cell, viewRect))
            {
                ULS_ControllerFrame.DrawPillarCell(context.map, cell, context.groupId, pillarSink01);
            }
        }
    }

    internal static void DrawLoweredPawns(ULS_GroupDrawContext context, CellRect viewRect)
    {
        loweredDrawsScratch.Clear();
        ULS_PlatformPawnDraw.LoweredDrawsOf(context.run, loweredDrawsScratch);
        for (int i = 0; i < loweredDrawsScratch.Count; i++)
        {
            ULS_PlatformPawnDraw.LoweredDraw lowered = loweredDrawsScratch[i];
            if (ThingDrawable(context.map, lowered.thing.def, lowered.cell, lowered.footprint, viewRect))
            {
                context.presenter.DrawLoweredPawn(lowered);
            }
        }

        loweredDrawsScratch.Clear();
    }

    internal static bool ThingDrawable(Map map, ThingDef def, IntVec3 anchorCell, CellRect drawBounds,
        CellRect viewRect)
    {
        if (!anchorCell.InBounds(map) || !def.seeThroughFog && map.fogGrid.IsFogged(anchorCell))
        {
            return false;
        }

        float hideAtSnowOrSandDepth = def.hideAtSnowOrSandDepth;
        if (hideAtSnowOrSandDepth < 1f &&
            Math.Max(ULS_PlatformCover.PlatformSnowAt(map, anchorCell), ULS_PlatformCover.PlatformSandAt(map, anchorCell)) >
            hideAtSnowOrSandDepth)
        {
            return false;
        }

        return def.drawOffscreen || viewRect.Overlaps(drawBounds);
    }

    internal static bool CellDrawable(Map map, ThingDef def, IntVec3 cell, CellRect viewRect)
    {
        return ThingDrawable(map, def, cell, CellRect.SingleCell(cell), viewRect);
    }

    internal static void DrawPlatform(ULS_GroupDrawContext context, Building_LiftController member,
        ULS_ShaftBounds bounds, CellRect viewRect, bool plate = true, bool wallShade = true)
    {
        IntVec2 platformSize = member.def.Size;
        Rot4 platformRotation = platformSize == IntVec2.One ? Rot4.North : member.Rotation;
        ULS_LiftClipRenderer.CollectPlatformParts(member.Position, platformRotation, platformSize, bounds, platformPartsScratch,
            viewRect, member.def);
        if (platformPartsScratch.Count == 0)
        {
            return;
        }

        float southLineRel = platformPartsScratch[0].southLineRel;
        if (!plate)
        {
            platformPartsScratch.Clear();
        }

        Vector3 center = GenThing.TrueCenter(member.Position, platformRotation, platformSize, 0f);
        float sinkDepth = context.platformWellDepth;
        int coverCount = ULS_TransitCoverDraw.Collect(context.map, member, member.Position,
            ULS_TransitCoverDraw.Part.PlatformPlate, ULS_TransitCoverDraw.PlatformHeatKeep(sinkDepth));
        for (int i = 0; i < coverCount; i++)
        {
            (Mesh mesh, Material material) cover = ULS_TransitCoverDraw.Results[i];
            platformPartsScratch.Add(new ULS_LiftPart(cover.mesh, Matrix4x4.identity, cover.material, 0,
                southLineRel, "uls_lift_clip_platform_cover"));
        }

        float brightness = ULS_LiftClipRenderer.PlatformBrightness(sinkDepth, context.shaftSpan);
        for (int i = 0; i < platformPartsScratch.Count; i++)
        {
            ULS_LiftPart part = platformPartsScratch[i];
            Material submitted = context.presenter.PlatformMaterial(
                ULS_LiftClipRenderer.PlatformShadeMaterial(part.material, brightness));
            platformPartsScratch[i] = part with
            {
                material = submitted,
                companion = context.presenter.PlatformLightMark(submitted)
            };
        }

        Mesh shade = wallShade ? ULS_TransitCoverDraw.WallShade(context.map, member, member.Position, sinkDepth) : null;
        if (shade != null)
        {
            platformPartsScratch.Add(new ULS_LiftPart(shade, Matrix4x4.identity, MatBases.EdgeShadow, 0,
                southLineRel, "uls_lift_clip_platform_wall_shade"));
        }

        ULS_LiftClipRenderer.DrawKernelParts(platformPartsScratch, center,
            ULS_ControllerFrame.WellBandAltitude + ULS_LiftClipRenderer.LiftPlatformLift, 0f,
            context.visible01, context.effectiveSink, member.Position, platformRotation, platformSize, bounds, 0f,
            context.motion);
    }

    internal const float ShaftWallShadeLift = 0.002f;

    internal static void DrawShaftWallShade(ULS_GroupDrawContext context, Building_LiftController member,
        ULS_ShaftBounds bounds, CellRect viewRect)
    {
        float sink = context.effectiveSink;
        if (!(sink > 0f) || !context.motion.shaftClip)
        {
            return;
        }

        foreach (IntVec3 cell in member.OccupiedRect())
        {
            if (bounds.IsSupport(cell + IntVec3.North) || !CellDrawable(context.map, member.def, cell, viewRect))
            {
                continue;
            }

            int clipCells = cell.z + 1 - bounds.SouthZ(cell.x, cell.z);
            Mesh mesh = ULS_TransitCoverDraw.ShaftWallShade(context.map, sink, context.platformWellDepth, clipCells,
                context.shaftSpan);
            if (mesh == null)
            {
                continue;
            }

            var position = new Vector3(cell.x + 0.5f, ULS_ControllerFrame.WellBandAltitude + ShaftWallShadeLift,
                cell.z + 0.5f);
            ULS_MeshDraw.Draw(mesh, position, Quaternion.identity, MatBases.EdgeShadow, ULS_ClipBuffer.None);
        }
    }

    internal static CellRect CurrentViewRect(Map map)
    {
        if (map != Find.CurrentMap || map == ULS_MapDrawing.projectedMap)
        {
            return CellRect.WholeMap(map);
        }

        CellRect viewRect = Find.CameraDriver.CurrentViewRect.ExpandedBy(1);
        if (WorldComponent_GravshipController.GravshipRenderInProgess)
        {
            viewRect = viewRect.Encapsulate(WorldComponent_GravshipController.GravshipRenderBounds);
        }

        viewRect.ClipInsideMap(map);
        return viewRect;
    }
}
