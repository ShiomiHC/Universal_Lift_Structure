namespace Universal_Lift_Structure;

public static class ULS_GhostRenderer
{
    internal static readonly Color LoweredGhostColor = ULS_Palette.LoweredState.ToTransparent(0.65f);

    private static readonly Dictionary<GhostGraphicKey, Graphic> ghostGraphicsCache = new();

    private static readonly Dictionary<Material, Material> atlasGhostMaterials = new();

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

    internal static bool IsEmpty => ghostGraphicsCache.Count == 0 && atlasGhostMaterials.Count == 0 && probeParts.Count == 0;

    internal static void ClearGhostGraphicsCache()
    {
        ghostGraphicsCache.Clear();
        foreach (Material material in atlasGhostMaterials.Values)
        {
            UnityEngine.Object.Destroy(material);
        }

        atlasGhostMaterials.Clear();
        probeParts.Clear();
    }

    public static void DrawLoweredBuildingGhost(IntVec3 cell, Rot4 rot, ThingDef def, ThingDef stuff,
        LinkDirections? linkSet = null)
    {
        DrawLoweredBuildingGhost(cell, rot, def, stuff, linkSet, Matrix4x4.identity);
    }

    internal static void DrawLoweredBuildingGhost(IntVec3 cell, Rot4 rot, ThingDef def, ThingDef stuff,
        LinkDirections? linkSet, Matrix4x4 lift)
    {
        if (def == null)
        {
            return;
        }

        Graphic graphic = LoweredGhostGraphicFor(def, stuff);
        if (linkSet.HasValue && graphic is Graphic_Linked linked)
        {
            Vector3 center = cell.ToVector3Shifted();
            center.y = AltitudeLayer.Blueprint.AltitudeFor();
            ULS_MeshDraw.Draw(MeshPool.plane10, lift * Matrix4x4.Translate(center),
                MaterialAtlasPool.SubMaterialFromAtlas(linked.SubGraphic.MatSingle, linkSet.Value));
            return;
        }

        DrawGhostGraphic(graphic, GenThing.TrueCenter(cell, rot, def.Size, AltitudeLayer.Blueprint.AltitudeFor()), rot,
            lift);
    }

    private static void DrawGhostGraphic(Graphic graphic, Vector3 loc, Rot4 rot, Matrix4x4 lift)
    {
        while (graphic is Graphic_Appearances appearances)
        {
            graphic = appearances.SubGraphicFor((Thing)null);
        }

        if (graphic is Graphic_RandomRotated randomRotated)
        {
            ULS_MeshDraw.Draw(randomRotated.MeshAt(rot),
                lift * Matrix4x4.TRS(loc, Quaternion.identity, Vector3.one),
                randomRotated.MatSingleFor(null));
            return;
        }

        Quaternion quat = graphic.QuatFromRot(rot);
        if (graphic.data is { addTopAltitudeBias: true })
        {
            quat *= Quaternion.Euler(Vector3.left * 2f);
        }

        loc += graphic.DrawOffset(rot);
        ULS_MeshDraw.Draw(graphic.MeshAt(rot), lift * Matrix4x4.TRS(loc, quat, Vector3.one), graphic.MatAt(rot, null));
    }

    internal static void DrawLoweredFrameGhost(Frame frame, IntVec3 cell, Rot4 rot)
    {
        DrawLoweredFrameLookGhost(frame, cell, rot);
        ThingDef buildDef = frame.BuildDef;
        Graphic graphic = GetGhostGraphicFor(buildDef.blueprintDef?.graphic ?? buildDef.graphic, buildDef,
            FrameBuildGhostColor, frame.EntityToBuildStuff());
        DrawGhostGraphic(graphic,
            GenThing.TrueCenter(cell, rot, buildDef.Size,
                AltitudeLayer.Blueprint.AltitudeFor() + FramePieceAltitudeStep * 3f), rot, Matrix4x4.identity);
    }

    internal static void DrawLoweredFrameLookGhost(Frame frame, IntVec3 cell, Rot4 rot)
    {
        ULS_LiftClipRenderer.DrawLoweredFrameLook(frame, cell, rot, AltitudeLayer.Blueprint.AltitudeFor(),
            FramePieceAltitudeStep);
    }

    private static readonly Color FrameBuildGhostColor = ULS_Palette.LoweredState.ToTransparent(0.25f);

    private const float FramePieceAltitudeStep = 0.002f;

    internal static void DrawLoweredDoorGhost(Building_Door door, IntVec3 cell, Rot4 rot)
    {
        ULS_LiftClipRenderer.CollectDoorParts(door, rot, ULS_LiftClipRenderer.StandingDoorOpen01(door),
            doorPartsScratch);
        Vector3 center = GenThing.TrueCenter(cell, rot, door.def.Size, AltitudeLayer.Blueprint.AltitudeFor());
        foreach (ULS_LiftPart part in doorPartsScratch)
        {
            if (part.material.mainTexture is not Texture2D texture)
            {
                continue;
            }

            Material material = PartGhostMaterial(part.material, texture);
            Vector3 position = center + new Vector3(0f, DoorGhostPartAltitudeStep * (part.altitudeLevel + 2), 0f);
            ULS_MeshDraw.Draw(part.mesh, Matrix4x4.TRS(position, Quaternion.identity, Vector3.one) * part.localToCenter,
                material);
        }
    }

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
            contentPartsScratch);
        Vector3 center = ULS_PlatformContentDraw.FootprintCenter(rootCell, rot, thing.def.Size);
        center.y = ContentGhostAltitude(thing);
        Matrix4x4 toWorld = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one);
        for (int i = 0; i < contentPartsScratch.Count; i++)
        {
            ULS_LiftPart part = contentPartsScratch[i];
            if (part.material?.mainTexture is not Texture2D texture)
            {
                continue;
            }

            Material material = PartGhostMaterial(part.material, texture);
            Matrix4x4 local = part.localToCenter;
            local.m13 = 0f;
            Matrix4x4 toPart = lift * toWorld * local;
            ULS_MeshDraw.Draw(part.mesh, toPart, material);
            ProbePart(thing, part.mesh, toPart);
        }
    }

    private static Material PartGhostMaterial(Material source, Texture2D texture)
    {
        Material pooled = MaterialPool.MatFrom(new MaterialRequest(texture, ShaderTypeDefOf.EdgeDetect.Shader, LoweredGhostColor));
        if (source.mainTextureScale == Vector2.one && source.mainTextureOffset == Vector2.zero)
        {
            return pooled;
        }

        if (!atlasGhostMaterials.TryGetValue(source, out Material sub))
        {
            sub = new Material(pooled)
            {
                mainTextureScale = source.mainTextureScale,
                mainTextureOffset = source.mainTextureOffset
            };
            atlasGhostMaterials.Add(source, sub);
        }

        return sub;
    }

    private static float ContentGhostAltitude(Thing thing)
    {
        return AltitudeLayer.Blueprint.AltitudeFor() -
               ContentGhostAltitudeStep * (thing.def.category == ThingCategory.Item ? 2f : 1f);
    }

    internal static bool ProbeEnabled;

    private static readonly Dictionary<Thing, List<Bounds>> probeParts = new Dictionary<Thing, List<Bounds>>();

    internal static void ResetProbe()
    {
        probeParts.Clear();
    }

    internal static IReadOnlyList<Bounds> ProbeParts(Thing thing)
    {
        return thing != null && probeParts.TryGetValue(thing, out List<Bounds> bounds) ? bounds : null;
    }

    private static void ProbePart(Thing thing, Mesh mesh, Matrix4x4 toWorld)
    {
        if (!ProbeEnabled || mesh == null)
        {
            return;
        }

        if (!probeParts.TryGetValue(thing, out List<Bounds> bounds))
        {
            bounds = new List<Bounds>();
            probeParts.Add(thing, bounds);
        }

        Bounds local = mesh.bounds;
        Bounds world = default;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = new Vector3((corner & 1) == 0 ? local.min.x : local.max.x,
                (corner & 2) == 0 ? local.min.y : local.max.y, (corner & 4) == 0 ? local.min.z : local.max.z);
            Vector3 placed = toWorld.MultiplyPoint3x4(point);
            if (corner == 0)
            {
                world = new Bounds(placed, Vector3.zero);
            }
            else
            {
                world.Encapsulate(placed);
            }
        }

        bounds.Add(world);
    }

    private const float ContentGhostAltitudeStep = 0.01f;

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> contentPartsScratch = new List<ULS_LiftPart>();

    private const float DoorGhostPartAltitudeStep = 0.002f;

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> doorPartsScratch =
        new List<ULS_LiftPart>();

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