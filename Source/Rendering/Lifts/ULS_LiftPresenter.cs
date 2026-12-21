namespace Universal_Lift_Structure;

[Flags]
internal enum ULS_LiftShadowParts
{
    None = 0,

    Inside = 1,

    Outside = 2,

    TallerNeighborStrips = 4,

    ShaftWall = 8,

    NeighborShift = 16,

    All = Inside | Outside | TallerNeighborStrips | ShaftWall | NeighborShift
}

internal class ULS_LiftPresenter
{
    internal static readonly ULS_LiftPresenter Default = new();

    private static readonly List<ULS_LiftPresenter> registered = new();

    internal static void Register(ULS_LiftPresenter presenter)
    {
        if (registered.Contains(presenter))
        {
            ULS_LogText.Report("ULS_Log_Warning_Internal_LiftPresenter_DuplicateRegistration", presenter.GetType().FullName);
            return;
        }

        registered.Add(presenter);
    }

    internal static bool IsRegistered(ULS_LiftPresenter presenter)
    {
        return registered.Contains(presenter);
    }

    internal static ULS_LiftPresenter For(ULS_GroupLiftRun run)
    {
        if (run == null)
        {
            return Default;
        }

        for (int i = 0; i < registered.Count; i++)
        {
            if (registered[i].Accepts(run))
            {
                return registered[i];
            }
        }

        return Default;
    }

    internal static ULS_LiftPresenter ForView(Map map)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            if (registered[i].AcceptsView(map))
            {
                return registered[i];
            }
        }

        return Default;
    }

    internal static bool IsDefaultView(Map map) => ForView(map) == Default;

    internal static void ClearAllCaches()
    {
        for (int i = 0; i < registered.Count; i++)
        {
            registered[i].ClearCaches();
        }
    }

    internal static bool AllCachesEmpty => registered.TrueForAll(presenter => presenter.CachesEmpty);

    internal static void ClearAllPersistentCaches()
    {
        for (int i = 0; i < registered.Count; i++)
        {
            registered[i].ClearPersistentCaches();
        }
    }

    internal static bool AllPersistentCachesEmpty => registered.TrueForAll(presenter => presenter.PersistentCachesEmpty);

    internal static void ForgetMapAllCaches(ULS_MapForget forget)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            registered[i].ForgetMapCaches(forget);
        }
    }

    internal static void ForgetMapAllPersistentCaches(ULS_MapForget forget)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            registered[i].ForgetMapPersistentCaches(forget);
        }
    }

    internal virtual bool Accepts(ULS_GroupLiftRun run)
    {
        return true;
    }

    internal virtual bool AcceptsView(Map map)
    {
        return true;
    }

    internal virtual bool OwnsGround(ULS_GroupLiftRun run)
    {
        return false;
    }

    internal virtual bool PillarCellSinks(ULS_GroupLiftRun run, Building_LiftController controller)
    {
        return Comp_ULS_ControllerDeck.IsWaterVariant(controller);
    }

    internal virtual void DrawPillarSegment(ULS_GroupDrawContext context, CellRect viewRect)
    {
        foreach (Building_LiftController member in context.members)
        {
            if (PillarCellSinks(context.run, member))
            {
                ULS_GroupLiftDraw.DrawMemberPillarCells(context, member, viewRect, context.pillarSink01);
            }
        }
    }

    internal virtual bool PillarRiderCell(ULS_GroupLiftRun run, Building_LiftController controller)
    {
        return false;
    }

    internal virtual bool ExcludesPillarRider(Thing thing)
    {
        return false;
    }

    internal virtual bool BakesPillarRider(Thing thing)
    {
        return false;
    }

    internal virtual void DrawPillarRiders(ULS_GroupDrawContext context, CellRect viewRect)
    {
    }

    internal virtual void DrawPlatformPlates(ULS_GroupDrawContext context, CellRect viewRect)
    {
        context.run.drawPlan.DrawPlatform(context, viewRect);
    }

    internal virtual void DrawMember(ULS_GroupDrawContext context, Building_LiftController member,
        ULS_ShaftBounds bounds, CellRect viewRect)
    {
        if (context.run.drawPlan.TakesMember(member))
        {
            return;
        }

        ULS_GroupLiftDraw.DrawPlatform(context, member, bounds, viewRect);
        ULS_GroupLiftDraw.DrawShaftWallShade(context, member, bounds, viewRect);
    }

    internal virtual void DrawPlatformContents(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, CellRect viewRect)
    {
        ULS_PlatformContentDraw.Draw(context, bounds, viewRect);
    }

    internal virtual void DrawStructureBatch(ULS_GroupDrawContext context, CellRect viewRect)
    {
        context.run.drawPlan.DrawStructures(context, viewRect);
    }

    internal virtual void DrawStructureBatchAfter(ULS_GroupDrawContext context, int structureIndex)
    {
        context.run.drawPlan.DrawStructuresAfter(context, structureIndex);
    }

    internal virtual bool TryDrawPlatformContent(ULS_GroupDrawContext context, Thing thing, IntVec3 rootCell, Rot4 rot)
    {
        return false;
    }

    internal virtual Material PlatformMaterial(Material material)
    {
        return material;
    }

    internal virtual Material PlatformLightMark(Material submitted)
    {
        return null;
    }

    internal void DrawStructure(ULS_GroupDrawContext context, ULS_GroupDrawStructure item, ULS_ShaftBounds bounds)
    {
        bool shadows = item.structure is not Frame;
        if (shadows)
        {
            DrawStructureSoftShadow(context, item, bounds);
        }

        DrawStructureBody(context, item, bounds);
        if (shadows)
        {
            DrawContactShadow(context, item, bounds);
        }
    }

    internal virtual void DrawStructureSoftShadow(ULS_GroupDrawContext context, ULS_GroupDrawStructure item,
        ULS_ShaftBounds bounds)
    {
        ULS_LiftClipRenderer.DrawLiftingLoweredBuildingShadow(context.map, item.structure, item.drawRot, item.drawCell,
            1f - item.sunShadow01, context.visible01, context.sinkPerHiddenUnit, bounds, context.motion);
    }

    internal virtual void DrawStructureBody(ULS_GroupDrawContext context, ULS_GroupDrawStructure item,
        ULS_ShaftBounds bounds)
    {
        if (!context.run.drawPlan.TakesStructure(item.structure))
        {
            ULS_LiftClipRenderer.DrawStructureBody(item.structure, item.drawRot, item.drawCell, context.visible01,
                context.sinkPerHiddenUnit, item.doorOpen01, bounds, item.holder, context.motion, context.EdgeStarts);
        }

        if (ULS_PlatformContentDraw.DrawsMapSideFlames(item.structure))
        {
            ULS_PlatformContentDraw.DrawStructureFlames(item.structure, ULS_PlatformContentDraw.ContentEntry(item.structure,
                item.drawCell, item.drawRot, ULS_PlatformContentDraw.CapturePose(item.structure), context, bounds));
        }
        else if (ULS_PlatformContentDraw.DrawsHeldHosted(item.structure))
        {
            ULS_PlatformContentDraw.DrawHeldHosted(item.structure, ULS_PlatformContentDraw.HostedEntry(item.structure,
                item.drawCell, item.drawRot, ULS_PlatformContentDraw.PoseOf(null, item.structure), context, bounds));
        }
    }

    internal virtual void DrawContactShadow(ULS_GroupDrawContext context, ULS_GroupDrawStructure item,
        ULS_ShaftBounds bounds)
    {
        if (context.run.drawPlan.TakesStructure(item.structure))
        {
            return;
        }

        ULS_LiftClipRenderer.DrawLiftingContactShadow(item.structure, item.drawRot, item.drawCell,
            context.visible01, context.sinkPerHiddenUnit, item.sunShadow01, bounds, context.motion);
    }

    internal virtual void DrawContactShadowBatch(ULS_GroupDrawContext context, CellRect viewRect)
    {
        context.run.drawPlan.DrawContactShadows(context, viewRect);
    }

    internal virtual void DrawCracks(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, CellRect viewRect)
    {
        if (ULS_LiftPresentation.AnimationActive(context.map) && ULS_DrawCompatHooks.View3DActive?.Invoke() != true)
        {
            context.run.cracks.Draw(context, bounds, viewRect);
        }
    }

    internal virtual void DrawLoweredPawns(ULS_GroupDrawContext context, CellRect viewRect)
    {
        ULS_GroupLiftDraw.DrawLoweredPawns(context, viewRect);
    }

    internal virtual void DrawCoverClose(ULS_GroupDrawContext context, CellRect viewRect)
    {
        if (!context.run.drawPlan.DrawCoverClose(context, viewRect))
        {
            ULS_ControllerFrame.DrawCoverClose(context, viewRect);
        }
    }

    internal virtual void DrawNeighborSoftShadow(ULS_GroupDrawContext context, CellRect viewRect)
    {
        ULS_LiftClipRenderer.DrawNeighborSoftShadow(context, viewRect);
    }

    internal virtual bool CompressesCoverDepth => true;

    internal virtual void DrawLoweredPawn(in ULS_PlatformPawnDraw.LoweredDraw lowered)
    {
        ULS_PlatformPawnPose.Draw(lowered);
    }

    internal virtual float SettledPlatformDepth(ULS_GroupLiftRun run)
    {
        return -1f;
    }

    internal virtual bool CullsByView => true;

    internal virtual bool PreparesOffView => false;

    internal virtual int ViewRowShift(ULS_GroupLiftRun run)
    {
        return 0;
    }

    internal virtual bool DrawsAboveView(ULS_GroupDrawContext context)
    {
        return false;
    }

    internal virtual void DrawMapSideRidersAboveView(ULS_GroupDrawContext context)
    {
    }

    internal virtual void DrawSettled(Map map, ULS_ControllerGroupMapComponent groupComp, CellRect viewRect)
    {
    }

    internal virtual void EmitDust(Map map, ULS_GroupLiftRun run, List<CellRect> units, ULS_LiftDustKind kind,
        float? sinkFraction)
    {
        ULS_LiftDust.EmitFlat(map, run, units, kind, sinkFraction);
    }

    internal virtual void Prepare(ULS_GroupLiftRun run, float visible01)
    {
    }

    internal virtual float DrawVisible01(ULS_GroupLiftRun run, float raw)
    {
        return ULS_LiftClipRenderer.SnapVisible01ToPixel(run, raw);
    }

    internal virtual ULS_PlatformMotion Motion(ULS_GroupLiftRun run, float visible01)
    {
        return ULS_PlatformMotion.Flat;
    }

    internal virtual float PlatformWellDepth(ULS_GroupLiftRun run, float visible01)
    {
        float drop = (1f - visible01) * ULS_LiftClipRenderer.GroupSinkCurve(run).EquivalentPerHiddenUnit(visible01);
        return drop * ULS_LiftClipRenderer.DepthPerSinkCell;
    }

    internal virtual float SunShadow01(ULS_GroupLiftRun run, Building_LiftController member, float visible01)
    {
        return member.GetLiftSunShadow01();
    }

    internal virtual ULS_LiftShadowParts ShadowParts(ULS_GroupLiftRun run)
    {
        return ULS_LiftShadowParts.All;
    }

    internal virtual Material ShaftFloorAtlas => ULS_Materials.LiftShaftBase;

    internal virtual bool RestPrintAtZero => false;

    internal static float RestPrintBase => AnyRestPrintAtZero ? 0f : AltitudeLayer.Floor.AltitudeFor();

    internal static float RestPrintBaseFor(Map map) => RestPrintBase + ULS_MapDrawing.RestLiftFor(map);

    internal static bool AnyRestPrintAtZero
    {
        get
        {
            for (int i = 0; i < registered.Count; i++)
            {
                if (registered[i].RestPrintAtZero)
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal virtual bool TryBeginThingPrint(SectionLayer layer, Thing thing)
    {
        return false;
    }

    internal virtual void EndThingPrint()
    {
    }

    internal virtual void DirtyShaftFixtures(ULS_GroupLiftRun run)
    {
    }

    internal static void NotifyShaftFixturesChanged(ULS_GroupLiftRun run)
    {
        run.drawPlan.Invalidate();
        for (int i = 0; i < registered.Count; i++)
        {
            registered[i].DirtyShaftFixtures(run);
        }
    }

    internal virtual void LoweredChanged(Building_LiftController controller)
    {
    }

    internal static void NotifyLoweredChanged(Building_LiftController controller)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            registered[i].LoweredChanged(controller);
        }
    }

    internal virtual void ControllerLinksChanged(Map map, IntVec3 cell)
    {
    }

    internal static void NotifyControllerLinksChanged(Map map, IntVec3 cell)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            registered[i].ControllerLinksChanged(map, cell);
        }
    }

    internal virtual bool TakesRuinCell(Map map, IntVec3 cell)
    {
        return false;
    }

    internal static bool RuinCellTaken(Map map, IntVec3 cell)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            if (registered[i].TakesRuinCell(map, cell))
            {
                return true;
            }
        }

        return false;
    }

    internal virtual void RuinCellsChanged(Map map, CellRect rect)
    {
    }

    internal static void NotifyRuinCellsChanged(Map map, CellRect rect)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            registered[i].RuinCellsChanged(map, rect);
        }
    }

    internal static ULS_LiftPresenter BeginThingPrint(SectionLayer layer, Thing thing)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            if (registered[i].TryBeginThingPrint(layer, thing))
            {
                return registered[i];
            }
        }

        return null;
    }

    internal virtual bool TryPrintControllerModel(SectionLayer layer, Building_LiftController controller, IntVec3 cell,
        in ULS_ControllerFrame.CellPrint print)
    {
        return false;
    }

    internal static bool PrintControllerModel(SectionLayer layer, Building_LiftController controller, IntVec3 cell,
        in ULS_ControllerFrame.CellPrint print)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            if (registered[i].TryPrintControllerModel(layer, controller, cell, print))
            {
                return true;
            }
        }

        return false;
    }

    internal virtual bool TryPrintControllerModelGlow(SectionLayer layer, Building_LiftController controller,
        IntVec3 cell, in ULS_ControllerFrame.CellPrint print)
    {
        return false;
    }

    internal static bool PrintControllerModelGlow(SectionLayer layer, Building_LiftController controller, IntVec3 cell,
        in ULS_ControllerFrame.CellPrint print)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            if (registered[i].TryPrintControllerModelGlow(layer, controller, cell, print))
            {
                return true;
            }
        }

        return false;
    }

    internal virtual bool TryAppendCoverStrips(Building_LiftController controller, IntVec3 cell,
        in ULS_ControllerCoverMesh.Sink sink, in ULS_ControllerCoverMesh.CellInput input,
        ReadOnlySpan<ULS_ControllerFrame.CornerKind> corners, float lift)
    {
        return false;
    }

    internal static bool AppendCoverStrips(Building_LiftController controller, IntVec3 cell,
        in ULS_ControllerCoverMesh.Sink sink, in ULS_ControllerCoverMesh.CellInput input,
        ReadOnlySpan<ULS_ControllerFrame.CornerKind> corners, float lift)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            if (registered[i].TryAppendCoverStrips(controller, cell, sink, input, corners, lift))
            {
                return true;
            }
        }

        return false;
    }

    internal virtual bool TryGetControllerModelTops(Building_LiftController controller, out ControllerModelTops tops)
    {
        tops = default;
        return false;
    }

    internal static bool ControllerModelTopsFor(Building_LiftController controller, out ControllerModelTops tops)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            if (registered[i].TryGetControllerModelTops(controller, out tops))
            {
                return true;
            }
        }

        tops = default;
        return false;
    }

    internal virtual bool PrefersSoftBandGlow => false;

    internal static bool SoftBandGlow => registered.Exists(presenter => presenter.PrefersSoftBandGlow);

    internal virtual bool DrawsFlatDeckSides => true;

    internal static bool FlatDeckSides => registered.TrueForAll(presenter => presenter.DrawsFlatDeckSides);

    internal virtual Material OverWaterMaterial(Material material)
    {
        return material;
    }

    internal static Material ForOverWater(Material material)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            material = registered[i].OverWaterMaterial(material);
        }

        return material;
    }

    internal virtual void DrawLoweredBuildingGhost(Building_LiftController controller, Building lowered, IntVec3 cell,
        Rot4 rot)
    {
        if (lowered is Frame frame)
        {
            ULS_GhostRenderer.DrawLoweredFrameGhost(frame, cell, rot);
            return;
        }

        ULS_GhostRenderer.DrawLoweredBuildingGhost(controller, lowered, cell, rot, Matrix4x4.identity);
    }

    internal virtual void DrawLoweredContentGhost(Building_LiftController controller, Thing thing, IntVec3 rootCell,
        Rot4 rot, in ULS_ContentDrawPose pose)
    {
        ULS_GhostRenderer.DrawLoweredContentGhost(thing, rootCell, rot, pose);
    }

    internal virtual void DrawLoweredPawnGhost(Building_LiftController controller, Thing thing, ULS_LoweredRecord record,
        IntVec3 cell)
    {
        ULS_GhostRenderer.DrawLoweredPawnGhost(thing, record, cell);
    }

    internal virtual void ClearCaches()
    {
    }

    internal virtual bool CachesEmpty => true;

    internal virtual void ClearPersistentCaches()
    {
    }

    internal virtual bool PersistentCachesEmpty => true;

    internal virtual void ForgetMapCaches(ULS_MapForget forget)
    {
    }

    internal virtual void ForgetMapPersistentCaches(ULS_MapForget forget)
    {
    }
}

internal readonly record struct ControllerModelTops(float plate, float frame, float panel);
