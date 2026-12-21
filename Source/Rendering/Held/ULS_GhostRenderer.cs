namespace Universal_Lift_Structure;

public static class ULS_GhostRenderer
{
    internal static readonly Color LoweredGhostColor = ULS_Palette.LoweredState.ToTransparent(0.65f);

    internal static readonly Color LoweredFilthGhostColor = ULS_Palette.LoweredState.ToTransparent(0.18f);

    private static readonly Dictionary<GhostGraphicKey, Graphic> ghostGraphicsCache = new();

    private static readonly Dictionary<(Material template, Vector2 scale, Vector2 offset), Material> atlasGhostMaterials =
        new();

    private readonly struct GhostGraphicKey : IEquatable<GhostGraphicKey>
    {
        private readonly Graphic baseGraphic;
        private readonly ThingDef thingDef;
        private readonly Color ghostCol;
        private readonly ThingDef stuff;

        public GhostGraphicKey(Graphic baseGraphic, ThingDef thingDef, Color ghostCol, ThingDef stuff)
        {
            this.baseGraphic = baseGraphic;
            this.thingDef = thingDef;
            this.ghostCol = ghostCol;
            this.stuff = stuff;
        }

        public bool Equals(GhostGraphicKey other)
        {
            return ReferenceEquals(baseGraphic, other.baseGraphic) && ReferenceEquals(thingDef, other.thingDef) &&
                   ghostCol.Equals(other.ghostCol) && ReferenceEquals(stuff, other.stuff);
        }

        public override bool Equals(object obj) => obj is GhostGraphicKey other && Equals(other);

        public override int GetHashCode()
        {
            return Gen.HashCombine(
                Gen.HashCombineStruct(
                    Gen.HashCombine(
                        Gen.HashCombine(0, baseGraphic),
                        thingDef),
                    ghostCol),
                stuff);
        }
    }

    internal static bool IsEmpty => ghostGraphicsCache.Count == 0 && atlasGhostMaterials.Count == 0;

    internal static void ClearGhostGraphicsCache()
    {
        ghostGraphicsCache.Clear();
        foreach (Material material in atlasGhostMaterials.Values)
        {
            UnityEngine.Object.Destroy(material);
        }

        atlasGhostMaterials.Clear();
    }

    internal static void DrawLoweredBuildingGhost(Building_LiftController controller, Building lowered, IntVec3 cell,
        Rot4 rot, Matrix4x4 lift)
    {
        ULS_LiftClipRenderer.CollectParts(lowered, rot, cell, ULS_ShaftBounds.Standalone(controller.Map),
            ghostPartsScratch, ULS_LiftClipRenderer.StandingDoorOpen01(lowered), controller, ULS_MapDrawing.Print.AsInt);
        DrawPartGhosts(ghostPartsScratch,
            GenThing.TrueCenter(cell, rot, lowered.def.Size, AltitudeLayer.Blueprint.AltitudeFor()), lift,
            LoweredGhostColor, LinkedBlueprint(lowered));
        ghostPartsScratch.Clear();
    }

    internal static void DrawLoweredTurretTopGhost(Building lowered, IntVec3 cell, Rot4 rot, Matrix4x4 lift)
    {
        ghostPartsScratch.Clear();
        ULS_LiftClipRenderer.CollectTurretTopParts(lowered, ghostPartsScratch, southLineRel: float.NegativeInfinity);
        DrawPartGhosts(ghostPartsScratch,
            GenThing.TrueCenter(cell, rot, lowered.def.Size, AltitudeLayer.Blueprint.AltitudeFor()), lift,
            LoweredGhostColor, default);
        ghostPartsScratch.Clear();
    }

    private static void DrawPartGhosts(List<ULS_LiftPart> parts, Vector3 center, Matrix4x4 lift, Color color,
        (Texture atlas, Material blueprint) linked)
    {
        Rot4 print = ULS_MapDrawing.Print;
        if (print != Rot4.North) lift *= CounterRotation(center, print);
        for (int i = 0; i < parts.Count; i++)
        {
            ULS_LiftPart part = parts[i];
            if (part.material?.mainTexture is not { } texture)
            {
                continue;
            }

            Material material = linked.blueprint != null && ReferenceEquals(texture, linked.atlas)
                ? AtlasSlice(linked.blueprint, part.material)
                : PartGhostMaterial(part.material, texture, color);
            Vector3 position = center + new Vector3(0f,
                GhostPartAltitudeStep * (part.altitudeLevel + 2) + GhostPartOrderStep * i, 0f);
            Matrix4x4 local = part.localToCenter;
            local.m13 = 0f;
            if (print != Rot4.North && part.meshName == ULS_LiftClipRenderer.TurretTopMeshName)
            {
                Vector3 pivot = local.GetColumn(3);
                local = Matrix4x4.TRS(pivot, print.AsQuat, Vector3.one) * Matrix4x4.Translate(-pivot) * local;
            }

            ULS_MeshDraw.Draw(part.mesh, lift * Matrix4x4.Translate(position) * local, material, ULS_ClipBuffer.None);
        }
    }

    private static (Texture atlas, Material blueprint) LinkedBlueprint(Building lowered)
    {
        if (lowered.def.building?.blueprintGraphicData == null || lowered.def.blueprintDef == null ||
            lowered.Graphic is not Graphic_Linked body ||
            LoweredGhostGraphicFor(lowered.def, lowered.Stuff) is not Graphic_Linked blueprint)
        {
            return default;
        }

        return (body.SubGraphic.MatSingleFor(lowered).mainTexture, blueprint.SubGraphic.MatSingle);
    }

    private static void DrawGhostGraphic(Graphic graphic, Vector3 loc, Rot4 rot, bool rotatable)
    {
        while (graphic is Graphic_Appearances appearances)
        {
            graphic = appearances.SubGraphicFor((Thing)null);
        }

        Rot4 print = ULS_MapDrawing.Print;
        Matrix4x4 counter = print == Rot4.North ? Matrix4x4.identity : CounterRotation(loc, print);
        if (rotatable) rot = new Rot4((rot.AsInt + print.AsInt) % 4);
        if (graphic is Graphic_RandomRotated randomRotated)
        {
            ULS_MeshDraw.Draw(randomRotated.MeshAt(rot), counter * Matrix4x4.TRS(loc, Quaternion.identity, Vector3.one),
                randomRotated.MatSingleFor(null), ULS_ClipBuffer.None);
            return;
        }

        Quaternion quat = graphic.QuatFromRot(rot);
        if (graphic.data is { addTopAltitudeBias: true })
        {
            quat *= Quaternion.Euler(Vector3.left * 2f);
        }

        loc += graphic.DrawOffset(rot);
        ULS_MeshDraw.Draw(graphic.MeshAt(rot), counter * Matrix4x4.TRS(loc, quat, Vector3.one), graphic.MatAt(rot, null), ULS_ClipBuffer.None);
    }

    internal static void DrawLoweredFrameGhost(Frame frame, IntVec3 cell, Rot4 rot)
    {
        DrawLoweredFrameLookGhost(frame, cell, rot);
        ThingDef buildDef = frame.BuildDef;
        Graphic graphic = GetGhostGraphicFor(buildDef.blueprintDef?.graphic ?? buildDef.graphic, buildDef,
            FrameBuildGhostColor, frame.EntityToBuildStuff());
        DrawGhostGraphic(graphic,
            GenThing.TrueCenter(cell, rot, buildDef.Size,
                AltitudeLayer.Blueprint.AltitudeFor() + FramePieceAltitudeStep * 3f), rot, buildDef.rotatable);
    }

    internal static void DrawLoweredFrameLookGhost(Frame frame, IntVec3 cell, Rot4 rot)
    {
        ULS_LiftClipRenderer.DrawLoweredFrameLook(frame, cell, rot, AltitudeLayer.Blueprint.AltitudeFor(),
            FramePieceAltitudeStep);
    }

    private static readonly Color FrameBuildGhostColor = ULS_Palette.LoweredState.ToTransparent(0.25f);

    private const float FramePieceAltitudeStep = 0.002f;

    internal static void DrawLoweredContentGhost(Thing thing, IntVec3 rootCell, Rot4 rot, in ULS_ContentDrawPose pose)
    {
        if (thing is Frame frame)
        {
            ULS_LiftClipRenderer.DrawLoweredFrameLook(frame, rootCell, rot, ContentGhostAltitude(thing),
                FramePieceAltitudeStep);
            return;
        }

        DrawLoweredContentSprite(thing, rootCell, rot, pose, Matrix4x4.identity);
    }

    internal static void DrawLoweredContentSprite(Thing thing, IntVec3 rootCell, Rot4 rot, in ULS_ContentDrawPose pose,
        Matrix4x4 lift)
    {
        ULS_LiftClipRenderer.CollectThingParts(thing, rootCell, rot, pose, ULS_ShaftBounds.Standalone(null), 0f,
            ghostPartsScratch, ULS_MapDrawing.Print.AsInt);
        Vector3 center = ULS_PlatformContentDraw.FootprintCenter(rootCell, rot, thing.def.Size);
        center.y = ContentGhostAltitude(thing);
        DrawPartGhosts(ghostPartsScratch, center, lift, thing is Filth ? LoweredFilthGhostColor : LoweredGhostColor,
            default);
        ghostPartsScratch.Clear();
    }

    private static Matrix4x4 CounterRotation(Vector3 center, Rot4 print) =>
        Matrix4x4.TRS(center, new Rot4((4 - print.AsInt) % 4).AsQuat, Vector3.one) * Matrix4x4.Translate(-center);

    internal static void DrawLoweredPawnGhost(Thing thing, ULS_LoweredRecord record, IntVec3 cell)
    {
        pawnPartsScratch.Clear();
        ULS_LoweredThingWorker.For(thing).CollectGhostParts(thing, record, cell, pawnPartsScratch);
        Rot4 print = ULS_MapDrawing.Print;
        Matrix4x4 counter = print == Rot4.North ? Matrix4x4.identity : CounterRotation(ULS_LoweredPlacement.Footprint(record).CenterVector3, print);
        float altitude = AltitudeLayer.Blueprint.AltitudeFor() + PawnGhostLift;
        for (int i = 0; i < pawnPartsScratch.Count; i++)
        {
            (Mesh mesh, Matrix4x4 matrix, Material source) = pawnPartsScratch[i];
            if (source?.mainTexture is not { } texture)
            {
                continue;
            }

            matrix.m13 = altitude + PawnGhostPartAltitudeStep * i;
            ULS_MeshDraw.Draw(mesh, counter * matrix, PartGhostMaterial(source, texture, LoweredGhostColor), ULS_ClipBuffer.None);
        }

        pawnPartsScratch.Clear();
    }

    private const float PawnGhostLift = 0.012f;
    private const float PawnGhostPartAltitudeStep = 0.0002f;

    [ULS_ScratchBuffer]
    private static readonly List<(Mesh mesh, Matrix4x4 matrix, Material material)> pawnPartsScratch = new();

    private static Material PartGhostMaterial(Material source, Texture texture, Color color)
    {
        return AtlasSlice(MaterialPool.MatFrom(new MaterialRequest(texture, ShaderTypeDefOf.EdgeDetect.Shader, color)),
            source);
    }

    private static Material AtlasSlice(Material template, Material source)
    {
        Vector2 scale = source.mainTextureScale;
        Vector2 offset = source.mainTextureOffset;
        if (scale == Vector2.one && offset == Vector2.zero)
        {
            return template;
        }

        if (!atlasGhostMaterials.TryGetValue((template, scale, offset), out Material sub))
        {
            sub = new Material(template)
            {
                mainTextureScale = scale,
                mainTextureOffset = offset
            };
            atlasGhostMaterials.Add((template, scale, offset), sub);
        }

        return sub;
    }

    private static float ContentGhostAltitude(Thing thing)
    {
        return AltitudeLayer.Blueprint.AltitudeFor() -
               ContentGhostAltitudeStep * (ULS_LoweredContents.KindOf(thing) == ULS_LoweredKind.Item ? 2f : 1f);
    }

    private const float ContentGhostAltitudeStep = 0.01f;

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> ghostPartsScratch = new List<ULS_LiftPart>();

    private const float GhostPartAltitudeStep = 0.002f;
    private const float GhostPartOrderStep = 0.00005f;

    internal static Graphic LoweredGhostGraphicFor(ThingDef def, ThingDef stuff)
    {
        return GetGhostGraphicFor(def.blueprintDef?.graphic ?? def.graphic, def, LoweredGhostColor, stuff);
    }


    private static Graphic GetGhostGraphicFor(Graphic baseGraphic, ThingDef thingDef, Color ghostCol,
        ThingDef stuff = null)
    {
        var key = new GhostGraphicKey(baseGraphic, thingDef, ghostCol, stuff);
        if (!ghostGraphicsCache.TryGetValue(key, out var cachedGraphic))
        {
            cachedGraphic = CreateGhostGraphic(baseGraphic, thingDef, ghostCol, stuff);
            ghostGraphicsCache.Add(key, cachedGraphic);
        }

        return cachedGraphic;
    }


    private static Graphic CreateGhostGraphic(Graphic baseGraphic, ThingDef thingDef, Color ghostCol, ThingDef stuff)
    {
        baseGraphic ??= thingDef.graphic;


        Shader ghostShader = thingDef.blueprintDef != null ? baseGraphic.Shader : ShaderTypeDefOf.EdgeDetect.Shader;

        GraphicData graphicData = null;
        if (baseGraphic.data != null)
        {
            graphicData = new GraphicData();
            graphicData.CopyFrom(baseGraphic.data);
            graphicData.shadowData = null;
        }

        string path = baseGraphic.path;


        if (thingDef.graphicData.Linked)
        {
            if (baseGraphic is Graphic_Linked linkedGraphic)
            {
                Graphic subGhostGraphic = GetGhostGraphicFor(linkedGraphic.SubGraphic, thingDef, ghostCol, stuff);
                return GraphicUtility.WrapLinked(subGhostGraphic, linkedGraphic.LinkerType);
            }

            return GraphicDatabase.Get(
                baseGraphic.GetType(),
                path,
                ghostShader,
                baseGraphic.drawSize,
                ghostCol,
                Color.white,
                graphicData,
                null);
        }


        if (baseGraphic is Graphic_Appearances appearancesGraphic && stuff != null)
        {
            return GraphicDatabase.Get<Graphic_Single>(
                appearancesGraphic.SubGraphicFor(stuff).path,
                ghostShader,
                thingDef.graphicData.drawSize,
                ghostCol,
                Color.white,
                graphicData);
        }


        return GraphicDatabase.Get(
            baseGraphic.GetType(),
            path,
            ghostShader,
            baseGraphic.drawSize,
            ghostCol,
            Color.white,
            graphicData,
            null);
    }
}