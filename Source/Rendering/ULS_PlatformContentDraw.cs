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

    private static AccessTools.FieldRef<Graphic_RandomRotated, float> randomRotatedMaxAngle;
    private static Action<SectionLayer_ThingsGeneral, Thing> takePrintFrom;

    private static AccessTools.FieldRef<Graphic_RandomRotated, float> RandomRotatedMaxAngle =>
        randomRotatedMaxAngle ??= AccessTools.FieldRefAccess<Graphic_RandomRotated, float>("maxAngle");

    private static Action<SectionLayer_ThingsGeneral, Thing> TakePrintFrom =>
        takePrintFrom ??= AccessTools.MethodDelegate<Action<SectionLayer_ThingsGeneral, Thing>>(
            AccessTools.Method(typeof(SectionLayer_ThingsGeneral), "TakePrintFrom")
            ?? throw new MissingMethodException(nameof(SectionLayer_ThingsGeneral), "TakePrintFrom"));

    private sealed class CapturedPrint
    {
        internal readonly Map map;
        internal readonly List<(Mesh mesh, Material material)> pieces = new List<(Mesh, Material)>();
        internal float? opaqueSouthRel;

        internal CapturedPrint(Map map)
        {
            this.map = map;
        }
    }

    private static readonly Dictionary<Thing, CapturedPrint> capturedPrints = new Dictionary<Thing, CapturedPrint>();

    private static readonly List<(Mesh mesh, int frame, bool print)> retiredPrintMeshes =
        new List<(Mesh, int, bool)>();

    private const int RetiredDisposePerFrame = 32;

    internal static int PrintMeshesCreated { get; private set; }
    internal static int PrintMeshesDisposed { get; private set; }

    internal static int RetiredPrintMeshCount
    {
        get
        {
            int count = 0;
            foreach ((Mesh _, int _, bool print) in retiredPrintMeshes)
            {
                if (print)
                {
                    count++;
                }
            }

            return count;
        }
    }

    internal static void RetireMesh(Mesh mesh)
    {
        retiredPrintMeshes.Add((mesh, RealTime.frameCount, false));
    }

    private static readonly Dictionary<Map, SectionLayer_ThingsGeneral> captureLayers =
        new Dictionary<Map, SectionLayer_ThingsGeneral>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> partsScratch = new List<ULS_LiftPart>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> probePartsScratch = new List<ULS_LiftPart>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LoweredRecord> recordsScratch = new List<ULS_LoweredRecord>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> positionsScratch = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Mesh> meshesScratch = new List<Mesh>();

    [ULS_ScratchBuffer]
    private static readonly List<Mesh> innerMeshesScratch = new List<Mesh>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> probePositionsScratch = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector2> uvScratch = new List<Vector2>();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> colorsScratch = new List<Color32>();

    internal static bool IsEmpty =>
        capturedPrints.Count == 0 && captureLayers.Count == 0 && probeRecords.Count == 0 &&
        probeShadowOffsets.Count == 0;

    internal static void ClearStaticCaches()
    {
        foreach (CapturedPrint print in capturedPrints.Values)
        {
            RetirePrint(print);
        }

        capturedPrints.Clear();
        captureLayers.Clear();
        probeRecords.Clear();
        probeShadowOffsets.Clear();
    }

    internal static void ForgetMap(Map map)
    {
        captureLayers.Remove(map);
        foreach ((Thing thing, CapturedPrint print) in capturedPrints)
        {
            if (print.map == map)
            {
                forgetScratch.Add(thing);
            }
        }

        for (int i = 0; i < forgetScratch.Count; i++)
        {
            ForgetThing(forgetScratch[i]);
        }

        forgetScratch.Clear();
    }

    internal static void ForgetThing(Thing thing)
    {
        if (capturedPrints.Remove(thing, out CapturedPrint print))
        {
            RetirePrint(print);
        }
    }

    [ULS_ScratchBuffer]
    private static readonly List<Thing> forgetScratch = new List<Thing>();

    internal static bool HasCaptureLayer(Map map)
    {
        return map != null && captureLayers.ContainsKey(map);
    }

    private static void RetirePrint(CapturedPrint print)
    {
        int frame = RealTime.frameCount;
        for (int i = 0; i < print.pieces.Count; i++)
        {
            retiredPrintMeshes.Add((print.pieces[i].mesh, frame, true));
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
            if (retiredPrintMeshes[i].print)
            {
                PrintMeshesDisposed++;
            }

            disposed++;
            i++;
        }

        retiredPrintMeshes.RemoveRange(0, i);
    }

    internal static void DisposeAllRetiredPrintMeshes()
    {
        foreach ((Mesh mesh, int _, bool print) in retiredPrintMeshes)
        {
            mesh.Dispose();
            if (print)
            {
                PrintMeshesDisposed++;
            }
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
                       thing.def.Size == IntVec2.One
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

    internal static SectionLayer_ThingsGeneral PrintIntoCaptureLayer(Thing thing)
    {
        Map map = thing.Map;
        if (!captureLayers.TryGetValue(map, out SectionLayer_ThingsGeneral layer))
        {
            layer = new SectionLayer_ThingsGeneral(map.mapDrawer.SectionAt(thing.Position));
            captureLayers.Add(map, layer);
        }

        PrintInto(layer, thing);
        return layer;
    }

    internal static void PrintInto(SectionLayer_ThingsGeneral layer, Thing thing)
    {
        for (int i = 0; i < layer.subMeshes.Count; i++)
        {
            layer.subMeshes[i].Clear(MeshParts.All);
        }

        TakePrintFrom(layer, thing);
    }

    internal static void CapturePrint(Thing thing)
    {
        SectionLayer_ThingsGeneral layer = PrintIntoCaptureLayer(thing);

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
            PrintMeshesCreated++;
            ULS_EngineMeshWriter.Write(mesh, positionsScratch, sub.tris, null, recalculateNormals: true, null,
                colorsScratch.Count > 0 ? colorsScratch : null, uvScratch.Count > 0 ? uvScratch : null);
            print.pieces.Add((mesh, sub.material));
            sub.Clear(MeshParts.All);
        }

        if (capturedPrints.TryGetValue(thing, out CapturedPrint old))
        {
            RetirePrint(old);
        }

        capturedPrints[thing] = print;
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
        if (layer == null || captureLayers.Count == 0)
        {
            return false;
        }

        foreach (SectionLayer_ThingsGeneral own in captureLayers.Values)
        {
            if (ReferenceEquals(own, layer))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool HasCapturedPrint(Thing thing)
    {
        return thing != null && capturedPrints.ContainsKey(thing);
    }

    internal static bool DrawCaptured(Thing thing)
    {
        if (thing == null || !capturedPrints.TryGetValue(thing, out CapturedPrint print) || print.pieces.Count == 0)
        {
            return false;
        }

        Vector3 center = FootprintCenter(thing.Position, thing.Rotation, thing.def.Size);
        Matrix4x4 matrix = Matrix4x4.Translate(new Vector3(center.x, 0f, center.z));
        for (int i = 0; i < print.pieces.Count; i++)
        {
            ULS_MeshDraw.Draw(print.pieces[i].mesh, matrix, print.pieces[i].material);
        }

        return true;
    }

    private static bool IsShadowMaterial(Material material)
    {
        return material == MatBases.SunShadowFade || material == MatBases.SunShadow;
    }

    internal static void Draw(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, CellRect viewRect)
    {
        bool inContainer = context.run.contentInContainer;
        IReadOnlyList<ULS_PlatformContentItem> items = context.PlatformContent();
        for (int i = 0; i < items.Count; i++)
        {
            ULS_PlatformContentItem item = items[i];
            if (!Drawable(context.map, item.thing, item.rootCell, item.rot, viewRect) ||
                context.presenter.TryDrawPlatformContent(context, item.thing, item.rootCell, item.rot))
            {
                continue;
            }

            if (inContainer)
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
        if (!run.contentInContainer)
        {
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

            return;
        }

        for (int m = 0; m < members.Count; m++)
        {
            CollectLoweredContent(members[m], map, into);
        }
    }

    internal static void CollectLoweredContent(Building_LiftController member, Map map, List<ULS_PlatformContentItem> into)
    {
        recordsScratch.Clear();
        ULS_ControllerContainers.RecordsAnchoredAt(map, member.Position, recordsScratch);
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

        ULS_ContentDrawPose pose = capturedPrints.ContainsKey(thing) && thing.def.graphicData?.shadowData == null
            ? default
            : CapturePose(thing);
        DrawStatic(context, bounds, thing, thing.Position, thing.Rotation, pose);
    }

    private static void DrawLowered(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, Thing thing,
        ULS_LoweredRecord record, IntVec3 rootCell, Rot4 rot)
    {
        ULS_ContentDrawPose pose = PoseOf(record, thing);
        if (DrawsStatic(thing, inContainer: true))
        {
            DrawStatic(context, bounds, thing, rootCell, rot, pose);
        }

        if (DrawsDynamicInContainer(thing))
        {
            ULS_PlatformPawnDraw.Entry entry = ContentEntry(thing, rootCell, rot, pose, context, bounds);
            ULS_PlatformPawnDraw.PushContent(thing, entry);
            ProbeRecord(thing, ULS_PlatformContentSource.Dynamic, null, Vector3.zero, entry.lines);
            Vector3 center = FootprintCenter(rootCell, rot, thing.def.Size) + pose.centerOffset;
            thing.DrawNowAt(center);
            ULS_PlatformPawnDraw.Pop();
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
        return DynamicRewriteReady && thing is not Frame && thing.def.category == ThingCategory.Item &&
               thing.def.drawerType is DrawerType.RealtimeOnly or DrawerType.MapMeshAndRealTime;
    }

    private static bool Drawable(Map map, Thing thing, IntVec3 rootCell, Rot4 rot, CellRect viewRect)
    {
        return ULS_GroupLiftDraw.ThingDrawable(map, thing.def, rootCell, ClipRect(thing, rootCell, rot).ExpandedBy(1),
            viewRect);
    }

    private static void DrawStatic(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, Thing thing,
        IntVec3 rootCell, Rot4 rot, in ULS_ContentDrawPose pose)
    {
        CellRect clipRect = ClipRect(thing, rootCell, rot);
        Vector3 center = FootprintCenter(rootCell, rot, thing.def.Size);
        float southRel = ULS_LiftOverhang.SouthBoundary(clipRect, bounds) - center.z;
        ULS_PlatformContentSource source;
        float opaqueSouthRel;
        if (capturedPrints.TryGetValue(thing, out CapturedPrint print) && print.pieces.Count > 0)
        {
            print.opaqueSouthRel ??= ReplicaSouthZ(thing, rootCell, rot, pose.captured || !thing.Spawned ? pose : CapturePose(thing),
                bounds) - center.z;
            opaqueSouthRel = print.opaqueSouthRel.Value;
            partsScratch.Clear();
            for (int i = 0; i < print.pieces.Count; i++)
            {
                partsScratch.Add(new ULS_LiftPart(print.pieces[i].mesh, Matrix4x4.identity, print.pieces[i].material,
                    0, southRel, "uls_lift_clip_content"));
            }

            source = ULS_PlatformContentSource.Captured;
        }
        else
        {
            ULS_LiftClipRenderer.CollectThingParts(thing, rootCell, rot, pose, bounds, southRel, partsScratch);
            opaqueSouthRel = partsScratch.Count == 0
                ? float.PositiveInfinity
                : ULS_LiftOverhang.OpaqueUnion(partsScratch, out _).yMin;
            source = ULS_PlatformContentSource.Replica;
        }

        float startOffset = context.EdgeStarts.StartOffset(clipRect, bounds,
            ULS_LiftClipRenderer.SouthStartOffset(southRel, opaqueSouthRel, 0f), ownPinned: false);
        meshesScratch.Clear();
        bool hasLines = IsFilthRetracted(thing, context)
            ? ULS_LiftClipRenderer.DrawFilthParts(partsScratch, center, clipRect, context.visible01,
                context.effectiveSink, bounds, context.motion, out ULS_LiftClipLines lines,
                ProbeEnabled ? meshesScratch : null, ProbeEnabled ? innerMeshesScratch : null)
            : ULS_LiftClipRenderer.DrawContentParts(partsScratch, center, clipRect, startOffset,
                context.visible01, context.effectiveSink, bounds, context.motion, out lines,
                ProbeEnabled ? meshesScratch : null);
        ProbeRecord(thing, source, meshesScratch, new Vector3(center.x, 0f, center.z), hasLines ? lines : null,
            innerMeshesScratch);
        meshesScratch.Clear();
        innerMeshesScratch.Clear();

        if (thing is not Plant && thing.def.graphicData?.shadowData != null &&
            thing.def.drawerType != DrawerType.RealtimeOnly)
        {
            ULS_LiftClipRenderer.DrawLiftingLoweredBuildingShadow(context.map, thing, rot, rootCell, 0f,
                context.visible01, context.sinkPerHiddenUnit, bounds, context.motion, pose.centerOffset);
            if (ProbeEnabled)
            {
                probeShadowOffsets[thing] = pose.centerOffset;
            }
        }
    }

    internal static ULS_PlatformPawnDraw.Entry ContentEntry(Thing thing, IntVec3 rootCell, Rot4 rot,
        in ULS_ContentDrawPose pose, ULS_GroupDrawContext context, ULS_ShaftBounds bounds)
    {
        CellRect clipRect = ClipRect(thing, rootCell, rot);
        ULS_PlatformPawnDraw.Entry entry = ULS_PlatformPawnDraw.EntryFor(clipRect, MapSideSink(context), bounds,
                MapSideVisible01(context))
            .Presented(context.motion);
        float ownOffset = ULS_LiftClipRenderer.SouthStartOffset(entry.lines.south,
            ReplicaSouthZ(thing, rootCell, rot, pose, bounds), 0f);
        return entry.WithSouthStartOffset(context.EdgeStarts.StartOffset(clipRect, bounds, ownOffset,
            ownPinned: false));
    }

    private static bool IsFilthRetracted(Thing thing, ULS_GroupDrawContext context)
    {
        return thing is Filth && context.motion.shaftClip;
    }

    internal static void AddEdgeSouths(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, ULS_ShaftEdgeStarts into)
    {
        bool inContainer = context.run.contentInContainer;
        IReadOnlyList<ULS_PlatformContentItem> items = context.PlatformContent();
        for (int i = 0; i < items.Count; i++)
        {
            ULS_PlatformContentItem item = items[i];
            if (IsFilthRetracted(item.thing, context))
            {
                continue;
            }

            if (!into.TryGetSouth(item.thing, out float south))
            {
                ULS_ContentDrawPose pose = inContainer ? PoseOf(item.record, item.thing) : CapturePose(item.thing);
                south = ReplicaSouthZ(item.thing, item.rootCell, item.rot, pose, bounds);
                into.SetSouth(item.thing, south);
            }

            into.Add(ClipRect(item.thing, item.rootCell, item.rot), bounds, south, structure: false);
        }
    }

    private static float ReplicaSouthZ(Thing thing, IntVec3 rootCell, Rot4 rot, in ULS_ContentDrawPose pose,
        ULS_ShaftBounds bounds)
    {
        ULS_LiftClipRenderer.CollectThingParts(thing, rootCell, rot, pose, bounds, 0f, southPartsScratch);
        if (southPartsScratch.Count == 0)
        {
            return float.PositiveInfinity;
        }

        float south = FootprintCenter(rootCell, rot, thing.def.Size).z +
                      ULS_LiftOverhang.OpaqueUnion(southPartsScratch, out _).yMin;
        southPartsScratch.Clear();
        return south;
    }

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> southPartsScratch = new List<ULS_LiftPart>();

    internal static bool PushMapSideScope(Thing thing, ULS_GroupLiftRun run)
    {
        ULS_GroupDrawContext context = ULS_GroupDrawContext.For(thing.Map, run);
        if (context.run == null)
        {
            return false;
        }

        ULS_ShaftBounds bounds = ULS_ShaftBounds.ForMemberCells(thing.Map, context.memberCells, context.rowRuns);
        ULS_PlatformPawnDraw.Entry entry = ContentEntry(thing, thing.Position, thing.Rotation, CapturePose(thing),
            context, bounds);
        ULS_PlatformPawnDraw.PushContent(thing, entry);
        ProbeRecord(thing, ULS_PlatformContentSource.Dynamic, null, Vector3.zero, entry.lines);
        return true;
    }

    internal static bool DrawsMapSideFlames(Building structure)
    {
        return structure is { Spawned: true } && structure.GetComp<CompFireOverlayBase>() != null;
    }

    internal static void DrawStructureFlames(Building structure, in ULS_PlatformPawnDraw.Entry entry)
    {
        ULS_PlatformPawnDraw.PushContent(structure, entry);
        try
        {
            foreach (ThingComp comp in structure.AllComps)
            {
                if (comp is CompFireOverlayBase)
                {
                    comp.PostDraw();
                }
            }
        }
        finally
        {
            ULS_PlatformPawnDraw.Pop();
        }
    }

    internal static bool TryGetMapSideDisplacement(Map map, ULS_GroupLiftRun run, out float sink, out Vector3 offset)
    {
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

    internal static bool ProbeEnabled;

    private static readonly Dictionary<Thing, List<ULS_PlatformContentShot>> probeRecords =
        new Dictionary<Thing, List<ULS_PlatformContentShot>>();

    private const float ProbeBandEpsilon = 1e-3f;

    private static void ProbeRecord(Thing thing, ULS_PlatformContentSource source, List<Mesh> meshes, Vector3 offset,
        ULS_LiftClipLines? lines, List<Mesh> innerMeshes = null)
    {
        if (!ProbeEnabled)
        {
            return;
        }

        if (!probeRecords.TryGetValue(thing, out List<ULS_PlatformContentShot> list))
        {
            list = new List<ULS_PlatformContentShot>();
            probeRecords.Add(thing, list);
        }

        bool any = false;
        Bounds union = default;
        bool anyBand = false;
        float bandMinX = float.PositiveInfinity;
        float bandMaxX = float.NegativeInfinity;
        for (int i = 0; meshes != null && i < meshes.Count; i++)
        {
            Bounds local = meshes[i].bounds;
            Bounds world = new Bounds(local.center + offset, local.size);
            if (any)
            {
                union.Encapsulate(world);
            }
            else
            {
                union = world;
                any = true;
            }

            if (lines is not { } used)
            {
                continue;
            }

            probePositionsScratch.Clear();
            ULS_EngineMeshReader.Positions(meshes[i], probePositionsScratch);
            for (int v = 0; v < probePositionsScratch.Count; v++)
            {
                Vector3 point = probePositionsScratch[v] + offset;
                if (point.z < used.bandTop - ProbeBandEpsilon)
                {
                    anyBand = true;
                    bandMinX = Math.Min(bandMinX, point.x);
                    bandMaxX = Math.Max(bandMaxX, point.x);
                }
            }

            probePositionsScratch.Clear();
        }

        bool anyInner = false;
        Bounds inner = default;
        for (int i = 0; innerMeshes != null && i < innerMeshes.Count; i++)
        {
            Bounds world = new Bounds(innerMeshes[i].bounds.center + offset, innerMeshes[i].bounds.size);
            if (anyInner)
            {
                inner.Encapsulate(world);
            }
            else
            {
                inner = world;
                anyInner = true;
            }
        }

        list.Add(new ULS_PlatformContentShot(source, any, union, lines.HasValue, lines ?? default, anyBand, bandMinX,
            bandMaxX, anyInner, inner));
    }

    internal static void ResetProbe()
    {
        probeRecords.Clear();
        probeShadowOffsets.Clear();
    }

    private static readonly Dictionary<Thing, Vector3> probeShadowOffsets = new Dictionary<Thing, Vector3>();

    internal static bool ProbeShadowOffset(Thing thing, out Vector3 offset)
    {
        offset = default;
        return thing != null && probeShadowOffsets.TryGetValue(thing, out offset);
    }

    internal static IReadOnlyList<ULS_PlatformContentShot> ProbeShots(Thing thing)
    {
        return thing != null && probeRecords.TryGetValue(thing, out List<ULS_PlatformContentShot> list) ? list : null;
    }

    internal static int ProbeCapturedVertexCount(Thing thing)
    {
        if (thing == null || !capturedPrints.TryGetValue(thing, out CapturedPrint print))
        {
            return -1;
        }

        int vertices = 0;
        for (int i = 0; i < print.pieces.Count; i++)
        {
            vertices += ULS_EngineMeshReader.VertexCount(print.pieces[i].mesh);
        }

        return vertices;
    }

    internal static bool ProbeCapturedBounds(Thing thing, out Bounds world)
    {
        world = default;
        if (thing == null || !capturedPrints.TryGetValue(thing, out CapturedPrint print) || print.pieces.Count == 0)
        {
            return false;
        }

        Vector3 center = FootprintCenter(thing.Position, thing.Rotation, thing.def.Size);
        for (int i = 0; i < print.pieces.Count; i++)
        {
            Bounds local = print.pieces[i].mesh.bounds;
            Bounds piece = new Bounds(local.center + center, local.size);
            if (i == 0)
            {
                world = piece;
            }
            else
            {
                world.Encapsulate(piece);
            }
        }

        return true;
    }

    internal static bool ProbeReplicaBounds(Thing thing, out Bounds world)
    {
        world = default;
        Vector3 center = FootprintCenter(thing.Position, thing.Rotation, thing.def.Size);
        ULS_LiftClipRenderer.CollectThingParts(thing, thing.Position, thing.Rotation, CapturePose(thing),
            ULS_ShaftBounds.Standalone(thing.Map), 0f, probePartsScratch);
        bool any = false;
        for (int i = 0; i < probePartsScratch.Count; i++)
        {
            ULS_LiftPart part = probePartsScratch[i];
            Bounds local = part.mesh.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = new Vector3((corner & 1) == 0 ? local.min.x : local.max.x,
                    (corner & 2) == 0 ? local.min.y : local.max.y, (corner & 4) == 0 ? local.min.z : local.max.z);
                Vector3 placed = part.localToCenter.MultiplyPoint3x4(point) + center;
                if (!any)
                {
                    world = new Bounds(placed, Vector3.zero);
                    any = true;
                }
                else
                {
                    world.Encapsulate(placed);
                }
            }
        }

        return any;
    }
}

internal readonly record struct ULS_PlatformContentItem(Thing thing, ULS_LoweredRecord record, IntVec3 rootCell, Rot4 rot);

internal enum ULS_PlatformContentSource
{
    Captured,
    Replica,
    Dynamic
}

internal readonly record struct ULS_PlatformContentShot(ULS_PlatformContentSource source, bool hasBounds, Bounds bounds,
    bool hasLines, ULS_LiftClipLines lines, bool hasBand, float bandMinX, float bandMaxX, bool hasInner = false,
    Bounds innerBounds = default);
