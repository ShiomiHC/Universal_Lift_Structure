namespace Universal_Lift_Structure;

internal readonly struct ULS_ContentDrawPose
{
    internal readonly bool captured;
    internal readonly Vector3 centerOffset;
    internal readonly float scale;
    internal readonly float extraAngle;
    internal readonly int linkMask;

    internal ULS_ContentDrawPose(bool captured, Vector3 centerOffset, float scale, float extraAngle, int linkMask)
    {
        this.captured = captured;
        this.centerOffset = centerOffset;
        this.scale = scale;
        this.extraAngle = extraAngle;
        this.linkMask = linkMask;
    }

    internal void WriteTo(ULS_LoweredRecord record)
    {
        record.drawPoseCaptured = true;
        record.drawCenterOffset = centerOffset;
        record.drawScale = scale;
        record.drawExtraAngle = extraAngle;
        record.drawLinkMask = linkMask;
    }
}

internal static class ULS_PlatformContentDraw
{
    internal static readonly ULS_PresentationFallback DynamicRewrite = new ULS_PresentationFallback();

    internal static bool DynamicRewriteReady => !DynamicRewrite.Missing;

    private static readonly AccessTools.FieldRef<Graphic_RandomRotated, float> RandomRotatedMaxAngle =
        ULS_VisualBinding.FieldRef<Graphic_RandomRotated, float>("maxAngle",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformContentDraw_MaxAngleMissing",
                ULS_LogLocate.VanillaMember("Graphic_RandomRotated.maxAngle")));

    internal sealed class CapturedPrint
    {
        internal readonly Map map;
        internal readonly List<(Mesh mesh, Material material)> pieces = new List<(Mesh, Material)>();
        internal float? opaqueSouthRel;

        internal CapturedPrint(Map map)
        {
            this.map = map;
        }
    }

    private static readonly List<(Mesh mesh, int frame)> retiredPrintMeshes =
        new List<(Mesh, int)>();

    private const int RetiredDisposePerFrame = 32;

    internal static void RetireMesh(Mesh mesh)
    {
        retiredPrintMeshes.Add((mesh, RealTime.frameCount));
    }

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> partsScratch = new List<ULS_LiftPart>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LoweredRecord> recordsScratch = new List<ULS_LoweredRecord>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> positionsScratch = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector2> uvScratch = new List<Vector2>();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> colorsScratch = new List<Color32>();

    internal static void ForgetMapCaptures(ULS_MapForget forget)
    {
        Map map = forget.map;
        if (Find.Maps != null)
        {
            for (int i = 0; i < Find.Maps.Count; i++)
            {
                ULS_ControllerGroupMapComponent groupComp = Find.Maps[i].GetComponent<ULS_ControllerGroupMapComponent>();
                if (groupComp == null)
                {
                    continue;
                }

                foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
                {
                    RetireCapturedOfMap(run.capturedPrints, map);
                }
            }
        }

        foreach (ULS_GroupLiftRun run in forget.RunsOfMap)
        {
            RetireAll(run.capturedPrints);
        }

        if (ULS_ControllerContainerMapComponent.For(map) is { } containers)
        {
            ForgetContainerRecords(containers);
        }
    }

    private static void RetireAll(Dictionary<Thing, CapturedPrint> table)
    {
        foreach (CapturedPrint print in table.Values)
        {
            RetirePrint(print);
        }

        table.Clear();
    }

    private static void ForgetContainerRecords(ULS_ControllerContainerMapComponent containers)
    {
        IReadOnlyList<Thing_ULS_ControllerContainer> all = containers.AllContainers;
        for (int i = 0; i < all.Count; i++)
        {
            IReadOnlyList<ULS_LoweredRecord> records = all[i].Records;
            for (int j = 0; j < records.Count; j++)
            {
                RetireRecordCapture(records[j]);
            }
        }
    }

    internal static void ForgetThing(Thing thing, Map map, ULS_LoweredRecord record)
    {
        RetireRecordCapture(record);
        if (map == null || map.GetComponent<ULS_ControllerGroupMapComponent>() is not { } groupComp)
        {
            return;
        }

        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
        {
            if (run.capturedPrints.Remove(thing, out CapturedPrint print))
            {
                RetirePrint(print);
            }
        }
    }

    internal static void RetireRecordCapture(ULS_LoweredRecord record)
    {
        if (record?.capturedPrint == null)
        {
            return;
        }

        RetirePrint(record.capturedPrint);
        record.capturedPrint = null;
    }

    private static void RetireCapturedOfMap(Dictionary<Thing, CapturedPrint> table, Map map)
    {
        if (table.Count == 0)
        {
            return;
        }

        forgetScratch.Clear();
        foreach ((Thing thing, CapturedPrint print) in table)
        {
            if (print.map == map)
            {
                forgetScratch.Add(thing);
            }
        }

        for (int i = 0; i < forgetScratch.Count; i++)
        {
            if (table.Remove(forgetScratch[i], out CapturedPrint print))
            {
                RetirePrint(print);
            }
        }

        forgetScratch.Clear();
    }

    [ULS_ScratchBuffer]
    private static readonly List<Thing> forgetScratch = new List<Thing>();

    private static void RetirePrint(CapturedPrint print)
    {
        int frame = RealTime.frameCount;
        for (int i = 0; i < print.pieces.Count; i++)
        {
            retiredPrintMeshes.Add((print.pieces[i].mesh, frame));
        }

        print.pieces.Clear();
    }

    internal static void DisposeRetiredPrintMeshes()
    {
        int threshold = RealTime.frameCount - 2;
        int disposed = 0;
        int i = 0;
        while (i < retiredPrintMeshes.Count && disposed < RetiredDisposePerFrame)
        {
            if (retiredPrintMeshes[i].frame > threshold)
            {
                break;
            }

            retiredPrintMeshes[i].mesh.Dispose();
            disposed++;
            i++;
        }

        retiredPrintMeshes.RemoveRange(0, i);
    }

    internal static void DisposeAllRetiredPrintMeshes()
    {
        foreach ((Mesh mesh, int _) in retiredPrintMeshes)
        {
            mesh.Dispose();
        }

        retiredPrintMeshes.Clear();
    }

    internal static bool IsRetiredPrintMeshesEmpty => retiredPrintMeshes.Count == 0;

    internal static ULS_ContentDrawPose CapturePose(Thing thing)
    {
        Vector3 rectCenter = FootprintCenter(thing.Position, thing.Rotation, thing.def.Size);
        Vector3 center = thing.TrueCenter();
        Vector3 offset = new Vector3(center.x - rectCenter.x, center.y, center.z - rectCenter.z);
        float scale = thing.MultipleItemsPerCellDrawn() ? 0.8f : 1f;
        float extraAngle = thing.Graphic is Graphic_RandomRotated randomRotated
            ? RandomRotatedAngle(thing, randomRotated, readRack: true)
            : 0f;
        int linkMask = thing is Building building && thing.Graphic is Graphic_Linked &&
                       !ULS_LoweredContents.IsMultiCell(thing.def)
            ? ULS_LiftClipRenderer.ComputeLinkMask(building, thing.Position, thing.Map, thing.Position) & 0xF
            : 0;
        return new ULS_ContentDrawPose(true, offset, scale, extraAngle, linkMask);
    }

    internal static ULS_ContentDrawPose PoseOf(ULS_LoweredRecord record, Thing thing)
    {
        if (record is { drawPoseCaptured: true })
        {
            return new ULS_ContentDrawPose(true, record.drawCenterOffset, record.drawScale, record.drawExtraAngle,
                record.drawLinkMask);
        }

        float extraAngle = thing.Graphic is Graphic_RandomRotated randomRotated
            ? RandomRotatedAngle(thing, randomRotated, readRack: false)
            : 0f;
        return new ULS_ContentDrawPose(false, new Vector3(0f, thing.def.Altitude, 0f), 1f, extraAngle, 0);
    }

    private static float RandomRotatedAngle(Thing thing, Graphic_RandomRotated graphic, bool readRack)
    {
        ThingDef def = thing.def;
        if (readRack && def.IsWeapon && thing.Spawned && thing.Position.InBounds(thing.Map) &&
            thing.Position.GetEdifice(thing.Map) != null && thing.Position.GetItemCount(thing.Map) >= 2)
        {
            return def.rotateInShelves ? -90f : 0f;
        }

        if (RandomRotatedMaxAngle == null)
        {
            return 0f;
        }

        float maxAngle = RandomRotatedMaxAngle(graphic);
        return 0f - maxAngle + (float)(thing.thingIDNumber * 542) % (maxAngle * 2f);
    }

    internal static Vector3 FootprintCenter(IntVec3 rootCell, Rot4 rot, IntVec2 size)
    {
        return GenThing.TrueCenter(rootCell, rot, size, 0f);
    }

    internal static CellRect ClipRect(Thing thing, IntVec3 rootCell, Rot4 rot)
    {
        CellRect rect = GenAdj.OccupiedRect(rootCell, rot, thing.def.Size);
        if (GenConstruct.BuiltDefOf(thing.def) is ThingDef { building.isAttachment: true })
        {
            rect = rect.Encapsulate(rootCell + GenAdj.CardinalDirections[rot.AsInt]);
        }

        return rect;
    }

    [ULS_ScratchBuffer]
    private static SectionLayer_ThingsGeneral printingCaptureLayer;

    internal static SectionLayer_ThingsGeneral PrintIntoCaptureLayer(Thing thing)
    {
        Map map = thing.Map;
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        SectionLayer_ThingsGeneral layer = groupComp.RenderView.captureLayer ??=
            new SectionLayer_ThingsGeneral(map.mapDrawer.SectionAt(thing.Position));
        SectionLayer_ThingsGeneral outer = printingCaptureLayer;
        printingCaptureLayer = layer;
        try
        {
            ULS_PrintDraft.PrintInto(layer, thing);
        }
        finally
        {
            printingCaptureLayer = outer;
        }

        return layer;
    }

    internal static void CapturePrint(Thing thing, ULS_GroupLiftRun run, ULS_LoweredRecord record = null)
    {
        SectionLayer_ThingsGeneral layer;
        ULS_DrawCompatHooks.CaptureBegin?.Invoke(run, thing);
        try
        {
            layer = PrintIntoCaptureLayer(thing);
        }
        finally
        {
            ULS_DrawCompatHooks.CaptureEnd?.Invoke();
        }

        Vector3 center = FootprintCenter(thing.Position, thing.Rotation, thing.def.Size);
        CapturedPrint print = new CapturedPrint(thing.Map);
        for (int i = 0; i < layer.subMeshes.Count; i++)
        {
            LayerSubMesh sub = layer.subMeshes[i];
            if (sub.verts.Count == 0 || IsShadowMaterial(sub.material))
            {
                continue;
            }

            positionsScratch.Clear();
            for (int v = 0; v < sub.verts.Count; v++)
            {
                Vector3 vert = sub.verts[v];
                positionsScratch.Add(new Vector3(vert.x - center.x, vert.y, vert.z - center.z));
            }

            uvScratch.Clear();
            if (sub.uvs.Count == sub.verts.Count)
            {
                for (int v = 0; v < sub.uvs.Count; v++)
                {
                    uvScratch.Add(new Vector2(sub.uvs[v].x, sub.uvs[v].y));
                }
            }

            colorsScratch.Clear();
            if (sub.colors.Count == sub.verts.Count)
            {
                colorsScratch.AddRange(sub.colors);
            }

            Mesh mesh = ULS_EngineMeshWriter.NewMesh("uls_platform_content_print");
            ULS_EngineMeshWriter.Write(mesh, positionsScratch, sub.tris, null, recalculateNormals: true, null,
                colorsScratch.Count > 0 ? colorsScratch : null, uvScratch.Count > 0 ? uvScratch : null);
            print.pieces.Add((mesh, sub.material));
            sub.Clear(MeshParts.All);
        }

        if (record != null)
        {
            RetireRecordCapture(record);
            record.capturedPrint = print;
        }
        else
        {
            if (run.capturedPrints.Remove(thing, out CapturedPrint old))
            {
                RetirePrint(old);
            }

            run.capturedPrints[thing] = print;
        }

        run.drawContext.InvalidateEdgeStarts();
    }

    internal static bool TryGetCapture(Thing thing, ULS_GroupLiftRun run, ULS_LoweredRecord record,
        out CapturedPrint print)
    {
        print = record != null ? record.capturedPrint
            : thing != null && run != null && run.capturedPrints.TryGetValue(thing, out CapturedPrint found) ? found : null;
        return print != null && print.pieces.Count > 0;
    }

    internal static void MoveCaptureToRecord(ULS_GroupLiftRun run, Thing thing, ULS_LoweredRecord record)
    {
        if (run.capturedPrints.Remove(thing, out CapturedPrint print))
        {
            RetireRecordCapture(record);
            record.capturedPrint = print;
        }
    }

    internal static void MoveCaptureToRun(ULS_LoweredRecord record, ULS_GroupLiftRun run)
    {
        if (record.capturedPrint == null)
        {
            return;
        }

        if (run.capturedPrints.Remove(record.thing, out CapturedPrint old))
        {
            RetirePrint(old);
        }

        run.capturedPrints[record.thing] = record.capturedPrint;
        record.capturedPrint = null;
    }

    internal static void RetireRunCaptures(ULS_GroupLiftRun run)
    {
        foreach (CapturedPrint print in run.capturedPrints.Values)
        {
            RetirePrint(print);
        }

        run.capturedPrints.Clear();
    }

    internal static void PrintCaptured(SectionLayer into, Thing thing, Vector3 offset)
    {
        SectionLayer_ThingsGeneral layer = PrintIntoCaptureLayer(thing);
        for (int i = 0; i < layer.subMeshes.Count; i++)
        {
            LayerSubMesh sub = layer.subMeshes[i];
            if (sub.verts.Count > 0 && !IsShadowMaterial(sub.material))
            {
                AppendOffset(into.GetSubMesh(sub.material), sub, offset);
            }

            sub.Clear(MeshParts.All);
        }
    }

    private static void AppendOffset(LayerSubMesh target, LayerSubMesh source, Vector3 offset)
    {
        int start = target.verts.Count;
        int count = source.verts.Count;
        bool colors = source.colors.Count == count;
        if (colors || target.colors.Count > 0)
        {
            while (target.colors.Count < start)
            {
                target.colors.Add(new Color32(255, 255, 255, 255));
            }

            for (int v = 0; v < count; v++)
            {
                target.colors.Add(colors ? source.colors[v] : new Color32(255, 255, 255, 255));
            }
        }

        bool uvs = source.uvs.Count == count;
        if (uvs || target.uvs.Count > 0)
        {
            while (target.uvs.Count < start)
            {
                target.uvs.Add(Vector3.zero);
            }

            for (int v = 0; v < count; v++)
            {
                target.uvs.Add(uvs ? source.uvs[v] : Vector3.zero);
            }
        }

        for (int v = 0; v < count; v++)
        {
            target.verts.Add(source.verts[v] + offset);
        }

        for (int t = 0; t < source.tris.Count; t++)
        {
            target.tris.Add(start + source.tris[t]);
        }
    }

    internal static bool IsCaptureLayer(SectionLayer_ThingsGeneral layer)
    {
        return layer != null && ReferenceEquals(layer, printingCaptureLayer);
    }

    internal static bool HasCapturedPrint(Thing thing, ULS_GroupLiftRun run, ULS_LoweredRecord record = null)
    {
        return TryGetCapture(thing, run, record, out _);
    }

    internal static bool DrawCaptured(Thing thing, ULS_GroupLiftRun run)
    {
        if (!TryGetCapture(thing, run, null, out CapturedPrint print))
        {
            return false;
        }

        Vector3 center = FootprintCenter(thing.Position, thing.Rotation, thing.def.Size);
        Matrix4x4 matrix = Matrix4x4.Translate(new Vector3(center.x, 0f, center.z));
        for (int i = 0; i < print.pieces.Count; i++)
        {
            ULS_MeshDraw.Draw(print.pieces[i].mesh, matrix, print.pieces[i].material, ULS_ClipBuffer.None);
        }

        return true;
    }

    private static bool IsShadowMaterial(Material material)
    {
        return material == MatBases.SunShadowFade || material == MatBases.SunShadow;
    }

    internal static void Draw(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, CellRect viewRect)
    {
        IReadOnlyList<ULS_PlatformContentItem> items = context.PlatformContent();
        for (int i = 0; i < items.Count; i++)
        {
            ULS_PlatformContentItem item = items[i];
            if (!Drawable(context.map, item.thing, item.rootCell, item.rot, viewRect) ||
                context.presenter.TryDrawPlatformContent(context, item.thing, item.rootCell, item.rot))
            {
                continue;
            }

            if (item.record != null)
            {
                DrawLowered(context, bounds, item.thing, item.record, item.rootCell, item.rot);
            }
            else
            {
                DrawMapSide(context, bounds, item.thing);
            }
        }
    }

    [ULS_ScratchBuffer]
    private static readonly HashSet<IntVec3> collectCellsScratch = new HashSet<IntVec3>();

    [ULS_ScratchBuffer]
    private static readonly List<Building_LiftController> collectMembersScratch = new List<Building_LiftController>();

    internal static void CollectContent(ULS_GroupLiftRun run, List<ULS_PlatformContentItem> into)
    {
        into.Clear();
        run.CollectDrawMembers(collectMembersScratch);
        run.CollectMemberCells(collectCellsScratch);
        if (collectMembersScratch.Count > 0)
        {
            CollectContent(run, collectMembersScratch[0].Map, collectCellsScratch, collectMembersScratch, into);
        }

        collectMembersScratch.Clear();
        collectCellsScratch.Clear();
    }

    internal static void CollectContent(ULS_GroupLiftRun run, Map map, HashSet<IntVec3> memberCells,
        List<Building_LiftController> members, List<ULS_PlatformContentItem> into)
    {
        into.Clear();
        foreach (IntVec3 cell in memberCells)
        {
            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing.Position == cell && ULS_DrawSuppression.PlatformContentInFlight(thing))
                {
                    into.Add(new ULS_PlatformContentItem(thing, null, cell, thing.Rotation));
                }
            }
        }

        for (int m = 0; m < members.Count; m++)
        {
            CollectLoweredContent(members[m], map, into);
        }
    }

    internal static void CollectLoweredContent(Building_LiftController member, Map map, List<ULS_PlatformContentItem> into)
    {
        recordsScratch.Clear();
        ULS_ControllerContainers.RecordsAnchoredAt(map, member.Position, ULS_TrayScope.Current, recordsScratch);
        for (int i = 0; i < recordsScratch.Count; i++)
        {
            ULS_LoweredRecord record = recordsScratch[i];
            if (ULS_LoweredContents.IsContentKind(record.thing))
            {
                into.Add(new ULS_PlatformContentItem(record.thing, record, ULS_LoweredPlacement.Anchor(record),
                    ULS_LoweredPlacement.Rotation(record)));
            }
        }

        recordsScratch.Clear();
    }

    private static void DrawMapSide(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, Thing thing)
    {
        if (!DrawsStatic(thing, inContainer: false))
        {
            return;
        }

        ULS_ContentDrawPose pose = TryGetCapture(thing, context.run, null, out _) && thing.def.graphicData?.shadowData == null
            ? default
            : CapturePose(thing);
        DrawStatic(context, bounds, thing, thing.Position, thing.Rotation, null, pose);
    }

    private static void DrawLowered(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, Thing thing,
        ULS_LoweredRecord record, IntVec3 rootCell, Rot4 rot)
    {
        ULS_ContentDrawPose pose = PoseOf(record, thing);
        if (DrawsStatic(thing, inContainer: true))
        {
            DrawStatic(context, bounds, thing, rootCell, rot, record, pose);
        }

        if (DrawsDynamicInContainer(thing))
        {
            ULS_PlatformPawnDraw.Entry entry = ContentEntry(thing, rootCell, rot, pose, context, bounds, record);
            using (ULS_PlatformPawnDraw.PushContent(thing, entry))
            {
                Vector3 center = FootprintCenter(rootCell, rot, thing.def.Size) + pose.centerOffset;
                thing.DrawNowAt(center);
            }
        }
    }

    private static bool DrawsStatic(Thing thing, bool inContainer)
    {
        if (thing is Frame || !DynamicRewriteReady)
        {
            return true;
        }

        if (inContainer)
        {
            return !DrawsDynamicInContainer(thing);
        }

        return thing.def.drawerType is DrawerType.MapMeshOnly or DrawerType.MapMeshAndRealTime;
    }

    internal static bool DrawsDynamicOnMap(Thing thing)
    {
        return DynamicRewriteReady && thing is not Frame &&
               thing.def.drawerType is DrawerType.RealtimeOnly or DrawerType.MapMeshAndRealTime;
    }

    internal static bool DrawsDynamicInContainer(Thing thing)
    {
        return DynamicRewriteReady && thing is not Frame && ULS_LoweredContents.KindOf(thing) == ULS_LoweredKind.Item &&
               thing.def.drawerType is DrawerType.RealtimeOnly or DrawerType.MapMeshAndRealTime;
    }

    private static bool Drawable(Map map, Thing thing, IntVec3 rootCell, Rot4 rot, CellRect viewRect)
    {
        return ULS_GroupLiftDraw.ThingDrawable(map, thing.def, rootCell, ClipRect(thing, rootCell, rot).ExpandedBy(1),
            viewRect);
    }

    private static bool TrySharedSouthRel(Thing thing, IntVec3 rootCell, Rot4 rot, ULS_LoweredRecord record,
        ULS_ContentDrawPose? pose, ULS_GroupDrawContext context, ULS_ShaftBounds bounds, float centerZ,
        out CapturedPrint print, out float southRel)
    {
        print = null;
        southRel = default;
        if (!DrawsStatic(thing, record != null) || !TryGetCapture(thing, context.run, record, out print) ||
            record != null && thing is ThingWithComps withComps && (ULS_OwnDrawers.Of(withComps) & ULS_OwnDraw.Draw) != 0)
        {
            return false;
        }

        if (!print.opaqueSouthRel.HasValue)
        {
            ULS_ContentDrawPose current = pose ?? (record != null ? PoseOf(record, thing) : default);
            print.opaqueSouthRel = ReplicaSouthZ(thing, rootCell, rot,
                current.captured || !thing.Spawned ? current : CapturePose(thing), bounds) - centerZ;
        }

        southRel = print.opaqueSouthRel.Value;
        return true;
    }

    private static float ContentSouthZ(Thing thing, IntVec3 rootCell, Rot4 rot, ULS_LoweredRecord record,
        ULS_ContentDrawPose? pose, ULS_GroupDrawContext context, ULS_ShaftBounds bounds)
    {
        float centerZ = FootprintCenter(rootCell, rot, thing.def.Size).z;
        if (TrySharedSouthRel(thing, rootCell, rot, record, pose, context, bounds, centerZ, out _, out float southRel))
        {
            return centerZ + southRel;
        }

        return ReplicaSouthZ(thing, rootCell, rot, pose ?? (record != null ? PoseOf(record, thing) : CapturePose(thing)), bounds);
    }

    private static void DrawStatic(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, Thing thing,
        IntVec3 rootCell, Rot4 rot, ULS_LoweredRecord record, in ULS_ContentDrawPose pose)
    {
        CellRect clipRect = ClipRect(thing, rootCell, rot);
        Vector3 center = FootprintCenter(rootCell, rot, thing.def.Size);
        float southRel = ULS_LiftOverhang.SouthBoundary(clipRect, bounds) - center.z;
        if (TrySharedSouthRel(thing, rootCell, rot, record, pose, context, bounds, center.z,
                out CapturedPrint print, out float opaqueSouthRel))
        {
            partsScratch.Clear();
            for (int i = 0; i < print.pieces.Count; i++)
            {
                partsScratch.Add(new ULS_LiftPart(print.pieces[i].mesh, Matrix4x4.identity, print.pieces[i].material,
                    0, southRel, "uls_lift_clip_content"));
            }
        }
        else
        {
            ULS_LiftClipRenderer.CollectThingParts(thing, rootCell, rot, pose, bounds, southRel, partsScratch);
            opaqueSouthRel = ULS_LiftOverhang.TryOpaqueUnion(partsScratch, out Rect union, out _)
                ? union.yMin
                : float.PositiveInfinity;
        }

        float startOffset = context.EdgeStarts.StartOffset(clipRect, bounds,
            ULS_LiftClipRenderer.SouthStartOffset(southRel, opaqueSouthRel, pinned: false), ownPinned: false);
        if (IsFilthRetracted(thing, context))
        {
            ULS_LiftClipRenderer.DrawFilthParts(partsScratch, center, clipRect, context.visible01,
                context.effectiveSink, bounds, context.motion, out _);
        }
        else
        {
            ULS_LiftClipRenderer.DrawContentParts(partsScratch, center, clipRect, startOffset,
                context.visible01, context.effectiveSink, bounds, context.motion, out _);
        }

        if (thing is not Plant && thing.def.graphicData?.shadowData != null &&
            thing.def.drawerType != DrawerType.RealtimeOnly)
        {
            ULS_LiftClipRenderer.DrawLiftingLoweredBuildingShadow(context.map, thing, rot, rootCell, 0f,
                context.visible01, context.sinkPerHiddenUnit, bounds, context.motion, pose.centerOffset);
        }
    }

    internal static ULS_PlatformPawnDraw.Entry ContentEntry(Thing thing, IntVec3 rootCell, Rot4 rot,
        in ULS_ContentDrawPose pose, ULS_GroupDrawContext context, ULS_ShaftBounds bounds, ULS_LoweredRecord record = null)
    {
        CellRect clipRect = ClipRect(thing, rootCell, rot);
        ULS_PlatformPawnDraw.Entry entry = ULS_PlatformPawnDraw.EntryFor(clipRect, MapSideSink(context), bounds,
                MapSideVisible01(context))
            .Presented(context.motion);
        float ownOffset = ULS_LiftClipRenderer.SouthStartOffset(entry.lines.south,
            ContentSouthZ(thing, rootCell, rot, record, pose, context, bounds), pinned: false);
        return entry.WithSouthStartOffset(context.EdgeStarts.StartOffset(clipRect, bounds, ownOffset,
            ownPinned: false));
    }

    private static bool IsFilthRetracted(Thing thing, ULS_GroupDrawContext context)
    {
        return thing is Filth && context.motion.shaftClip;
    }

    internal static void AddEdgeSouths(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, ULS_ShaftEdgeStarts into)
    {
        IReadOnlyList<ULS_PlatformContentItem> items = context.PlatformContent();
        for (int i = 0; i < items.Count; i++)
        {
            ULS_PlatformContentItem item = items[i];
            if (IsFilthRetracted(item.thing, context))
            {
                continue;
            }

            float south = ContentSouthZ(item.thing, item.rootCell, item.rot, item.record, null, context, bounds);
            into.Add(ClipRect(item.thing, item.rootCell, item.rot), bounds, south, pinned: false);
        }
    }

    private static float ReplicaSouthZ(Thing thing, IntVec3 rootCell, Rot4 rot, in ULS_ContentDrawPose pose,
        ULS_ShaftBounds bounds)
    {
        ULS_LiftClipRenderer.CollectThingParts(thing, rootCell, rot, pose, bounds, 0f, southPartsScratch);
        bool any = ULS_LiftOverhang.TryOpaqueUnion(southPartsScratch, out Rect union, out _);
        southPartsScratch.Clear();
        return any ? FootprintCenter(rootCell, rot, thing.def.Size).z + union.yMin : float.PositiveInfinity;
    }

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> southPartsScratch = new List<ULS_LiftPart>();

    internal static ULS_PlatformPawnDraw.ScopeToken PushMapSideScope(Thing thing, ULS_GroupLiftRun run)
    {
        ULS_GroupDrawContext context = ULS_GroupDrawContext.For(thing.Map, run);
        if (context.run == null)
        {
            return default;
        }

        ULS_ShaftBounds bounds = ULS_ShaftBounds.ForMemberCells(thing.Map, context.memberCells, context.rowRuns);
        ULS_PlatformPawnDraw.Entry entry = ContentEntry(thing, thing.Position, thing.Rotation, CapturePose(thing),
            context, bounds);
        return ULS_PlatformPawnDraw.PushContent(thing, entry);
    }

    internal static ULS_PlatformPawnDraw.Entry HostedEntry(Building structure, IntVec3 rootCell, Rot4 rot,
        in ULS_ContentDrawPose pose, ULS_GroupDrawContext context, ULS_ShaftBounds bounds)
    {
        ULS_PlatformPawnDraw.Entry entry = ContentEntry(structure, rootCell, rot, pose, context, bounds);
        if (entry.viewCarried)
        {
            return entry;
        }

        float shift = ULS_LiftClipRenderer.LiftingBodyAltitudeShift(structure, rootCell, rot, context.map);
        return entry.Blended(entry.sink, entry.Displacement + new Vector3(0f, shift, 0f));
    }

    internal static ULS_PlatformPawnDraw.ScopeToken PushHostedScope(Building structure, ULS_GroupLiftRun run)
    {
        ULS_GroupDrawContext context = ULS_GroupDrawContext.For(structure.Map, run);
        if (context.run == null)
        {
            return default;
        }

        ULS_ShaftBounds bounds = ULS_ShaftBounds.ForMemberCells(structure.Map, context.memberCells, context.rowRuns);
        return ULS_PlatformPawnDraw.PushContent(structure, HostedEntry(structure, structure.Position,
            structure.Rotation, CapturePose(structure), context, bounds));
    }

    internal static bool DrawsMapSideFlames(Building structure)
    {
        return structure is { Spawned: true } && structure.GetComp<CompFireOverlayBase>() != null;
    }

    internal static void DrawStructureFlames(Building structure, in ULS_PlatformPawnDraw.Entry entry)
    {
        using (ULS_PlatformPawnDraw.PushContent(structure, entry))
        {
            foreach (ThingComp comp in structure.AllComps)
            {
                if (comp is CompFireOverlayBase)
                {
                    comp.PostDraw();
                }
            }
        }
    }

    internal static bool DrawsHeldHosted(Building structure)
    {
        return structure is { Spawned: false } && ULS_DrawCompatHooks.HeldHostedDraws?.Invoke(structure) == true;
    }

    internal static void DrawHeldHosted(Building structure, in ULS_PlatformPawnDraw.Entry entry)
    {
        using (ULS_PlatformPawnDraw.PushContent(structure, entry))
        {
            ULS_DrawCompatHooks.DrawHeldHosted(structure);
        }
    }

    internal static bool TryGetMapSideDisplacement(Map map, ULS_GroupLiftRun run, out float sink, out Vector3 offset)
    {
        if (ULS_DrawCapture.Active)
        {
            sink = 0f;
            offset = Vector3.zero;
            return false;
        }

        ULS_GroupDrawContext context = ULS_GroupDrawContext.For(map, run);
        bool flight = context.run != null;
        sink = flight ? MapSideSink(context) : 0f;
        offset = flight && !context.inPillarSegment ? context.motion.offset : Vector3.zero;
        return flight;
    }

    private static float MapSideVisible01(ULS_GroupDrawContext context)
    {
        return context.inPillarSegment ? 1f : context.visible01;
    }

    private static float MapSideSink(ULS_GroupDrawContext context)
    {
        return context.inPillarSegment ? 0f : context.effectiveSink;
    }
}

internal readonly record struct ULS_PlatformContentItem(Thing thing, ULS_LoweredRecord record, IntVec3 rootCell, Rot4 rot);
