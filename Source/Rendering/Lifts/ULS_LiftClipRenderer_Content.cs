namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    private static readonly Func<MinifiedThing, Graphic> MinifiedCrateFront =
        ULS_VisualBinding.Delegate<Func<MinifiedThing, Graphic>>(
            AccessTools.PropertyGetter(typeof(MinifiedThing), "CrateFrontGraphic"),
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_LiftContent_CrateFrontMissing",
                ULS_LogLocate.VanillaMember("MinifiedThing.CrateFrontGraphic")));

    private static readonly Func<Graphic_Cluster, float> ClusterPositionVariance =
        ClusterAccessor<Func<Graphic_Cluster, float>>(
            AccessTools.PropertyGetter(typeof(Graphic_Cluster), "PositionVariance"), "PositionVariance");

    private static readonly Func<Graphic_Cluster, float> ClusterSizeVariance =
        ClusterAccessor<Func<Graphic_Cluster, float>>(
            AccessTools.PropertyGetter(typeof(Graphic_Cluster), "SizeVariance"), "SizeVariance");

    private static readonly Func<Graphic_Cluster, Thing, int> ClusterScatterCount =
        ClusterAccessor<Func<Graphic_Cluster, Thing, int>>(
            AccessTools.Method(typeof(Graphic_Cluster), "ScatterCount"), "ScatterCount");

    private static readonly Func<Graphic_Cluster, Thing, int, Vector3> ClusterCenter =
        ClusterAccessor<Func<Graphic_Cluster, Thing, int, Vector3>>(
            AccessTools.Method(typeof(Graphic_Cluster), "GetCenter"), "GetCenter");

    private static T ClusterAccessor<T>(System.Reflection.MethodInfo method, string name) where T : Delegate =>
        ULS_VisualBinding.Delegate<T>(method, () => ULS_LogText.Report("ULS_Log_Warning_Visual_LiftContent_ClusterMissing",
                ULS_LogLocate.VanillaMember("Graphic_Cluster." + name)));

    internal static void CollectThingParts(Thing thing, IntVec3 rootCell, Rot4 rot, in ULS_ContentDrawPose pose,
        ULS_ShaftBounds bounds, float southRel, List<ULS_LiftPart> parts, int printTurns = 0)
    {
        parts.Clear();
        if (thing?.def == null)
        {
            return;
        }

        if (thing is Frame frame)
        {
            CollectFrameParts(frame, rot, rootCell, bounds, LiftingFrameMaterials,
                FramePieceAltitudeStep(bounds.Map), parts);
            Vector3 shift = new Vector3(0f, thing.def.Altitude, 0f);
            Matrix4x4 translate = Matrix4x4.Translate(shift);
            for (int i = 0; i < parts.Count; i++)
            {
                parts[i] = parts[i] with { localToCenter = translate * parts[i].localToCenter, southLineRel = southRel };
            }

            return;
        }

        if (thing is Plant plant)
        {
            CollectPlantParts(plant, rootCell, bounds.Map, southRel, parts);
            AppendCompDrawParts(plant, rot, southRel, plant.def.Altitude, parts);
            return;
        }

        Rot4 imageRot = thing is Building && thing.def.rotatable && printTurns != 0
            ? new Rot4((rot.AsInt + printTurns) % 4) : rot;
        if (thing is not ThingWithComps withComps)
        {
            CollectPlainParts(thing, imageRot, pose, southRel, parts, printTurns);
            return;
        }

        bool body = CaptureOwnDraw(withComps, rot);
        AppendOwnDrawn(below: true, southRel, thing.def.Altitude, parts);
        if (body)
        {
            CollectPlainParts(thing, imageRot, pose, southRel, parts, printTurns);
        }

        AppendOwnDrawn(below: false, southRel, thing.def.Altitude, parts);
    }

    private static void CollectPlainParts(Thing thing, Rot4 rot, in ULS_ContentDrawPose pose, float southRel,
        List<ULS_LiftPart> parts, int printTurns)
    {
        Graphic graphic = thing.Graphic;
        if (graphic == null)
        {
            return;
        }

        if (thing is MinifiedThing minified)
        {
            CollectMinifiedParts(minified, graphic, pose, southRel, parts);
            return;
        }

        if (graphic is Graphic_Cluster cluster)
        {
            CollectClusterParts(cluster, thing, southRel, parts);
            return;
        }

        if (graphic is Graphic_Linked linked && thing.def.Size == IntVec2.One)
        {
            Material material = MaterialAtlasPool.SubMaterialFromAtlas(linked.SubGraphic.MatSingleFor(thing),
                (LinkDirections)(((pose.linkMask << printTurns) | ((pose.linkMask & 15) >> (4 - printTurns))) & 15));
            parts.Add(new ULS_LiftPart(MeshPool.plane10, Matrix4x4.TRS(pose.centerOffset, Quaternion.identity,
                Vector3.one), material, 0, southRel, "uls_lift_clip_content"));
            return;
        }

        float extraAngle = 0f;
        if (graphic is Graphic_RandomRotated randomRotated)
        {
            graphic = randomRotated.SubGraphic;
            extraAngle = pose.extraAngle;
        }
        else if (graphic is Graphic_Random random)
        {
            graphic = random.SubGraphicFor(thing);
        }

        AddPrintPart(graphic, thing, rot, pose.centerOffset, pose.scale, extraAngle, southRel, parts);
    }

    private static bool CompsPreventDrawing(ThingWithComps thing)
    {
        List<ThingComp> comps = thing.AllComps;
        for (int i = 0; i < comps.Count; i++)
        {
            if (comps[i].DontDrawParent())
            {
                return true;
            }
        }

        return false;
    }

    private static void AddPrintPart(Graphic graphic, Thing thing, Rot4 rot, Vector3 center, float scale,
        float extraAngle, float southRel, List<ULS_LiftPart> parts)
    {
        Vector2 size;
        bool flip;
        if (graphic.ShouldDrawRotated)
        {
            size = graphic.drawSize;
            flip = false;
        }
        else
        {
            size = rot.IsHorizontal ? graphic.drawSize.Rotated() : graphic.drawSize;
            flip = rot == Rot4.West && graphic.WestFlipped || rot == Rot4.East && graphic.EastFlipped;
        }

        size *= scale;
        float angle = PrintAngle(graphic, rot) + extraAngle;
        if (flip && graphic.data != null)
        {
            angle += graphic.data.flipExtraRotation;
        }

        Vector3 position = center + graphic.DrawOffset(rot);
        Mesh mesh = flip ? MeshPool.GridPlaneFlip(size) : MeshPool.GridPlane(size);
        parts.Add(new ULS_LiftPart(mesh,
            Matrix4x4.TRS(position, angle == 0f ? Quaternion.identity : Quaternion.AngleAxis(angle, Vector3.up),
                Vector3.one), graphic.MatAt(rot, thing), 0, southRel, "uls_lift_clip_content"));
    }

    private static float PrintAngle(Graphic graphic, Rot4 rot)
    {
        if (!graphic.ShouldDrawRotated)
        {
            return 0f;
        }

        float angle = rot.AsAngle + graphic.DrawRotatedExtraAngleOffset;
        if (rot == Rot4.West && graphic.WestFlipped || rot == Rot4.East && graphic.EastFlipped)
        {
            angle += 180f;
        }

        return angle;
    }

    private static void CollectMinifiedParts(MinifiedThing minified, Graphic graphic, in ULS_ContentDrawPose pose,
        float southRel, List<ULS_LiftPart> parts)
    {
        Vector3 center = pose.centerOffset;
        if (MinifiedCrateFront?.Invoke(minified) is { } crate)
        {
            parts.Add(new ULS_LiftPart(MeshPool.GridPlane(crate.drawSize),
                Matrix4x4.TRS(center + Altitudes.AltIncVect * 0.1f, Quaternion.identity, Vector3.one), crate.MatSingle,
                0, southRel, "uls_lift_clip_content"));
        }

        Thing inner = minified.InnerThing;
        if (inner == null)
        {
            return;
        }

        Rot4 innerRot = graphic is Graphic_Single ? Rot4.North : Rot4.South;
        if (inner.def.overrideMinifiedRot != Rot4.Invalid)
        {
            innerRot = inner.def.overrideMinifiedRot;
        }

        parts.Add(new ULS_LiftPart(MeshPool.GridPlane(graphic.drawSize),
            Matrix4x4.TRS(center + inner.def.minifiedDrawOffset, Quaternion.identity, Vector3.one),
            graphic.MatAt(innerRot, minified), 0, southRel, "uls_lift_clip_content"));
    }

    private static void CollectClusterParts(Graphic_Cluster cluster, Thing thing, float southRel,
        List<ULS_LiftPart> parts)
    {
        if (ClusterPositionVariance == null || ClusterSizeVariance == null || ClusterScatterCount == null ||
            ClusterCenter == null)
        {
            return;
        }

        float positionVariance = ClusterPositionVariance(cluster);
        float sizeVariance = ClusterSizeVariance(cluster);
        Vector2 drawSize = cluster.data.drawSize;
        Filth filth = thing as Filth;
        Vector3 footprint = ULS_PlatformContentDraw.FootprintCenter(thing.Position, thing.Rotation, thing.def.Size);
        Rand.PushState(thing.Position.GetHashCode());
        try
        {
            int count = ClusterScatterCount(cluster, thing);
            for (int i = 0; i < count; i++)
            {
                Material material = cluster.MatSingle;
                Vector3 center = ClusterCenter(cluster, thing, i) - new Vector3(footprint.x, 0f, footprint.z) +
                                 new Vector3(Rand.Range(-positionVariance, positionVariance), 0f,
                                     Rand.Range(-positionVariance, positionVariance));
                Vector2 size = new Vector2(
                    Rand.Range(drawSize.x * (1f - sizeVariance), drawSize.x * (1f + sizeVariance)),
                    Rand.Range(drawSize.y * (1f - sizeVariance), drawSize.y * (1f + sizeVariance)));
                float rot = Rand.RangeInclusive(0, 360);
                if (filth?.drawInstances != null && filth.drawInstances.Count == count)
                {
                    rot = filth.drawInstances[i].rotation;
                }

                bool flipUv = Rand.Value < 0.5f;
                parts.Add(new ULS_LiftPart(flipUv ? MeshPool.GridPlaneFlip(size) : MeshPool.GridPlane(size),
                    Matrix4x4.TRS(center, Quaternion.AngleAxis(rot, Vector3.up), Vector3.one), material, 0,
                    southRel, "uls_lift_clip_content"));
            }
        }
        finally
        {
            Rand.PopState();
        }
    }

    internal static bool DrawContentParts(List<ULS_LiftPart> parts, Vector3 center, CellRect clipRect,
        float southStartOffset, float visible01, float sink, ULS_ShaftBounds bounds, in ULS_PlatformMotion motion,
        out ULS_LiftClipLines worldLines)
    {
        worldLines = default;
        if (parts.Count == 0)
        {
            return false;
        }

        ULS_SideClipFrame side = ULS_SideClipFrame.For(clipRect, bounds, center.x);
        ULS_LiftClipLines lines = motion.shaftClip
            ? side.Lines(SouthClipLineRel(parts[0].southLineRel, southStartOffset, motion.SinkOf(sink)), visible01)
            : ULS_LiftClipLines.Unbounded;
        worldLines = new ULS_LiftClipLines(lines.south + center.z, lines.west + center.x, lines.east + center.x,
            lines.bandTop + center.z);
        DrawClippedParts(parts, side, center, 0f, 0f, visible01, sink, southStartOffset, motion);
        return true;
    }

    internal const float FilthRetractWindow = 0.15f;

    internal static float FilthOutsideScale(float visible01)
    {
        return 1f - Math.Clamp(HiddenFraction(visible01) / FilthRetractWindow, 0f, 1f);
    }

    private readonly record struct FilthShaftStrip(float west, float east, float south, float north);

    [ULS_ScratchBuffer]
    private static readonly List<FilthShaftStrip> filthStrips = new();

    internal static bool DrawFilthParts(List<ULS_LiftPart> parts, Vector3 center, CellRect clipRect, float visible01,
        float sink, ULS_ShaftBounds bounds, in ULS_PlatformMotion motion, out ULS_LiftClipLines worldLines)
    {
        worldLines = default;
        if (parts.Count == 0)
        {
            return false;
        }

        int westX = (int)ULS_LiftOverhang.WestBoundary(clipRect, bounds);
        int eastX = (int)ULS_LiftOverhang.EastBoundary(clipRect, bounds);
        float west = westX - center.x;
        float east = eastX - center.x;
        worldLines = new ULS_LiftClipLines(ULS_LiftOverhang.SouthBoundary(clipRect, bounds), west + center.x,
            east + center.x, float.PositiveInfinity);

        filthStrips.Clear();
        for (int x = westX; x < eastX; x++)
        {
            float columnSouth = bounds.SouthZ(x, clipRect.minZ) - center.z;
            float columnNorth = bounds.NorthZ(x, clipRect.maxZ) - center.z;
            float columnWest = x - center.x;
            if (filthStrips.Count > 0 && filthStrips[^1] is var last && last.south == columnSouth &&
                last.north == columnNorth)
            {
                filthStrips[^1] = last with { east = columnWest + 1f };
            }
            else
            {
                filthStrips.Add(new FilthShaftStrip(columnWest, columnWest + 1f, columnSouth, columnNorth));
            }
        }

        bool anyVisible = ULS_LiftOverhang.TryOpaqueUnion(parts, out Rect union, out _);
        float scale = FilthOutsideScale(visible01);
        float reachWest = anyVisible ? west - Math.Max(0f, west - union.xMin) * scale : west;
        float reachEast = anyVisible ? east + Math.Max(0f, union.xMax - east) * scale : east;
        float partSink = motion.SinkOf(sink);
        Matrix4x4 sinkShift = Matrix4x4.Translate(new Vector3(0f, 0f, -partSink));

        Vector3 position = center + motion.offset;
        Matrix4x4 matrix = Matrix4x4.Translate(new Vector3(position.x, motion.offset.y, position.z));
        for (int i = 0; i < parts.Count; i++)
        {
            ULS_LiftPart part = parts[i];
            ULS_LiftPart sunk = part with { localToCenter = sinkShift * part.localToCenter };
            for (int k = 0; k < filthStrips.Count; k++)
            {
                FilthShaftStrip strip = filthStrips[k];
                DrawFilthRect(sunk, Rect.MinMaxRect(strip.west, strip.south, strip.east,
                    strip.north - partSink), "uls_lift_clip_filth_in", matrix);

                DrawFilthRect(part, Rect.MinMaxRect(strip.west, ReachBelow(strip.south, union.yMin, scale),
                    strip.east, strip.south), "uls_lift_clip_filth_out", matrix);
                DrawFilthRect(part, Rect.MinMaxRect(strip.west, strip.north, strip.east,
                    ReachAbove(strip.north, union.yMax, scale)), "uls_lift_clip_filth_out", matrix);
            }

            FilthShaftStrip westStrip = filthStrips[0];
            FilthShaftStrip eastStrip = filthStrips[^1];
            DrawFilthRect(part, Rect.MinMaxRect(reachWest, ReachBelow(westStrip.south, union.yMin, scale), west,
                ReachAbove(westStrip.north, union.yMax, scale)), "uls_lift_clip_filth_out", matrix);
            DrawFilthRect(part, Rect.MinMaxRect(east, ReachBelow(eastStrip.south, union.yMin, scale), reachEast,
                ReachAbove(eastStrip.north, union.yMax, scale)), "uls_lift_clip_filth_out", matrix);
        }

        return true;
    }

    private static float ReachBelow(float south, float unionMin, float scale)
    {
        return south - Math.Max(0f, south - unionMin) * scale;
    }

    private static float ReachAbove(float north, float unionMax, float scale)
    {
        return north + Math.Max(0f, unionMax - north) * scale;
    }

    private static void DrawFilthRect(in ULS_LiftPart part, Rect keep, string meshName, Matrix4x4 matrix)
    {
        if (!(keep.width > 0f) || !(keep.height > 0f))
        {
            return;
        }

        Mesh mesh = ULS_LiftMeshKernel.BuildRect(part, keep, meshName);
        if (mesh == null || ULS_EngineMeshReader.VertexCount(mesh) == 0)
        {
            return;
        }

        DrawLiftPart(mesh, matrix, part.material);
    }
}
