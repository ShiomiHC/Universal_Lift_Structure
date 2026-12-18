using System.Runtime.CompilerServices;

namespace Universal_Lift_Structure;

internal sealed partial class ULS_LiftDrawPlan : IULS_CellReader
{
    private enum ShapeSource : byte
    {
        Fixed,
        Cover,
        WallShade
    }

    private sealed class Shape
    {
        internal ULS_LiftPart part;
        internal ULS_SideClipFrame side;
        internal float startOffset;
        internal ShapeSource source;
        internal int walls;
        internal ULS_TransitCoverDraw.CoverHandle cover;
        internal int frameSerial = int.MinValue;
        internal Mesh placed;
        internal ULS_LiftPart framePart;
        internal ULS_LiftClipLines lines;
        internal Mesh frameMesh;
        internal bool frameSunk;

        internal int memoFrame = int.MinValue;
        internal int memoGeneration;
        internal int memoMapId;
        internal float memoVisible;
        internal float memoSink;
        internal int memoWallShadeLevel;
        internal bool memoShaftClip;
    }

    private readonly record struct ShapeKey(int meshId, string meshName, Matrix4x4 localToCenter, float southLineRel,
        float startOffset, float west, float east, int bandDepth, int bandOffset, ShapeSource source, int walls);

    private sealed class Bucket
    {
        internal int shape;
        internal Material material;
        internal readonly List<Matrix4x4> frame = new();
    }

    private sealed class ShaftClass
    {
        internal int clipCells;
        internal readonly List<Matrix4x4> frame = new();
    }

    private readonly record struct ContactClass(int open, short clipZ);

    private sealed class ContactBucket
    {
        internal int contactClass;
        internal byte fadeQ;
        internal readonly List<Matrix4x4> frame = new();
    }

    private sealed class MemberEntry
    {
        internal IntVec3 cell;
        internal Building_LiftController member;
        internal readonly List<(int bucket, Matrix4x4 matrix)> parts = new();
        internal int shaftClass = -1;
        internal Matrix4x4 shaftMatrix;

        internal bool coversTracked;
        internal int coverFirst;
        internal readonly List<Material> coverMaterials = new();
    }

    private sealed class StructureEntry
    {
        internal int index;
        internal bool batched;
        internal readonly List<(int bucket, Matrix4x4 matrix)> parts = new();
        internal readonly List<(int contactClass, Matrix4x4 matrix)> contacts = new();
    }

    private static readonly Dictionary<ShapeKey, Shape> sharedShapes = new();

    private static int sharedShapeGeneration;

    internal static void ClearSharedShapes()
    {
        sharedShapes.Clear();
        sharedShapeGeneration++;
    }

    internal static bool IsSharedShapesEmpty => sharedShapes.Count == 0;

    private readonly List<Shape> shapes = new();
    private readonly Dictionary<ShapeKey, int> shapeIndex = new();
    private readonly Dictionary<(int shape, Material material, int segment), int> bucketIndex = new();
    private readonly List<Bucket> buckets = new();
    private readonly List<int> plateBuckets = new();
    private readonly List<int> coverBuckets = new();
    private readonly List<int> wallShadeBuckets = new();
    private readonly List<List<int>> segmentBuckets = new();

    private readonly List<int> segmentAfter = new();
    private readonly List<ShaftClass> shaftClasses = new();
    private readonly Dictionary<int, int> shaftClassIndex = new();
    private readonly List<ContactClass> contactClasses = new();
    private readonly Dictionary<ContactClass, int> contactClassIndex = new();
    private readonly List<ContactBucket> contactBuckets = new();
    private readonly Dictionary<(int contactClass, byte fadeQ), int> contactBucketIndex = new();
    private int contactBucketsUsed;
    private readonly List<MemberEntry> memberEntries = new();
    private readonly List<StructureEntry> structureEntries = new();
    private readonly HashSet<Building> batchedStructures = new(ReferenceEqualityComparer.Instance);
    private readonly List<int> coverShapes = new();
    private readonly List<ULS_LiftPart> partsScratch = new();

    private int version;
    private int builtVersion = -1;
    private ulong builtSignature;
    private int builtHeatLevel;

    private ulong builtPlatformCoverPrint;

    private int rebuildSerial;
    private CellRect readRect;
    private int platformPass = int.MinValue;
    private int structurePass = int.MinValue;
    private int frameSerial;
    private float structureVisible;
    private float structureSink;

    private ULS_GroupDrawContext signedContext;
    private int signedFillSerial;

    private int signedEdgeSerial;

    internal void Invalidate()
    {
        version++;
        signedContext = null;
    }

    internal const ULS_CellChangeKind ReadKinds = ULS_CellChangeKind.Buildings | ULS_CellChangeKind.Things |
                                                  ULS_CellChangeKind.GroundCover | ULS_CellChangeKind.ControllerGlow |
                                                  ULS_CellChangeKind.Terrain;

    void IULS_CellReader.Invalidate(CellRect changed, ULS_CellChangeKind kind)
    {
        if (builtVersion == version)
        {
            Invalidate();
        }
    }


    internal bool TakesMember(Building_LiftController member)
    {
        return platformPass == ULS_GroupLiftDraw.PassSerial;
    }

    internal bool TakesStructure(Building structure)
    {
        return structurePass == ULS_GroupLiftDraw.PassSerial && batchedStructures.Contains(structure);
    }

    internal bool DrawPlatform(ULS_GroupDrawContext context, CellRect viewRect)
    {
        if (context.members.Count == 0)
        {
            return false;
        }

        EnsureCurrent(context);
        ulong platformCoverPrint = PlatformCoverPrint(context);
        if (platformCoverPrint != builtPlatformCoverPrint)
        {
            if (!ResamplePlatformCovers(context))
            {
                Invalidate();
                EnsureCurrent(context);
            }

            builtPlatformCoverPrint = platformCoverPrint;
        }

        if (!RefetchCovers())
        {
            Invalidate();
            EnsureCurrent(context);
            if (!RefetchCovers())
            {
                ULS_LogText.ReportOnce("ULS_Log_Error_Visual_LiftDrawPlan_CoverMissing", context.groupId, context.groupId);
            }
        }

        frameSerial++;
        Map map = context.map;
        float sink = context.motion.SinkOf(context.effectiveSink);
        float depth = context.platformWellDepth;
        float brightness = ULS_LiftClipRenderer.PlatformBrightness(depth, context.shaftSpan);
        int wallShadeLevel = ULS_TransitCoverDraw.WallShadeLevel(depth);
        bool shaftShade = sink > 0f && context.motion.shaftClip;
        ClearFrame();
        foreach (MemberEntry entry in memberEntries)
        {
            if (!ULS_GroupLiftDraw.CellDrawable(map, entry.member.def, entry.cell, viewRect))
            {
                continue;
            }

            foreach ((int bucket, Matrix4x4 matrix) in entry.parts)
            {
                buckets[bucket].frame.Add(matrix);
            }

            if (shaftShade && entry.shaftClass >= 0)
            {
                shaftClasses[entry.shaftClass].frame.Add(entry.shaftMatrix);
            }
        }

        SubmitPlatformKind(context, plateBuckets, ULS_LiftPartBatch.Slot.Plate, sink, wallShadeLevel, brightness,
            shaded: true);
        SubmitPlatformKind(context, coverBuckets, ULS_LiftPartBatch.Slot.Cover, sink, wallShadeLevel, brightness,
            shaded: true);
        SubmitPlatformKind(context, wallShadeBuckets, ULS_LiftPartBatch.Slot.WallShade, sink, wallShadeLevel,
            brightness, shaded: false);

        if (shaftShade)
        {
            foreach (ShaftClass shaft in shaftClasses)
            {
                if (shaft.frame.Count == 0)
                {
                    continue;
                }

                Mesh mesh = ULS_TransitCoverDraw.ShaftWallShade(map, sink, depth, shaft.clipCells, context.shaftSpan);
                if (mesh != null)
                {
                    ULS_LiftPartBatch.Defer(ULS_LiftPartBatch.Slot.ShaftWallShade, mesh, MatBases.EdgeShadow, null,
                        shaft.frame, 0f, null);
                }
            }
        }

        platformPass = ULS_GroupLiftDraw.PassSerial;
        return true;
    }

    internal bool DrawStructures(ULS_GroupDrawContext context, CellRect viewRect)
    {
        EnsureCurrent(context);
        frameSerial++;
        Map map = context.map;
        structureVisible = ULS_LiftClipRenderer.Visible01ForStep(ULS_LiftClipRenderer.StepFor(context.visible01));
        structureSink = context.motion.SinkOf((1f - structureVisible) * context.sinkPerHiddenUnit);
        ClearFrame();
        foreach (StructureEntry entry in structureEntries)
        {
            if (!entry.batched)
            {
                continue;
            }

            ULS_GroupDrawStructure item = context.StructureAt(entry.index);
            if (!ULS_GroupLiftDraw.ThingDrawable(map, item.structure.def, item.drawCell, item.drawBounds, viewRect))
            {
                continue;
            }

            foreach ((int bucket, Matrix4x4 matrix) in entry.parts)
            {
                buckets[bucket].frame.Add(matrix);
            }
        }

        structurePass = ULS_GroupLiftDraw.PassSerial;
        SubmitSegment(context, 0);
        return true;
    }

    internal void DrawStructuresAfter(ULS_GroupDrawContext context, int structureIndex)
    {
        if (structurePass != ULS_GroupLiftDraw.PassSerial || structureIndex >= segmentAfter.Count)
        {
            return;
        }

        int segment = segmentAfter[structureIndex];
        if (segment >= 0)
        {
            SubmitSegment(context, segment);
        }
    }

    private void SubmitSegment(ULS_GroupDrawContext context, int segment)
    {
        if (segment >= segmentBuckets.Count)
        {
            return;
        }

        ULS_LiftPartBatch batch = segmentBuckets.Count > 1 ? ULS_LiftPartBatch.Immediate() : null;
        foreach (int b in segmentBuckets[segment])
        {
            Bucket bucket = buckets[b];
            if (bucket.frame.Count > 0)
            {
                SubmitShape(context, bucket, ULS_LiftPartBatch.Slot.Body, structureVisible, structureSink, 0,
                    bucket.material, null, batch);
            }
        }

        batch?.Submit();
    }

    internal void DrawContactShadows(ULS_GroupDrawContext context, CellRect viewRect)
    {
        Map map = context.map;
        if (structurePass != ULS_GroupLiftDraw.PassSerial || !ULS_VanillaShadowGates.ShadowsVisible(map))
        {
            return;
        }

        contactBucketsUsed = 0;
        contactBucketIndex.Clear();
        foreach (StructureEntry entry in structureEntries)
        {
            if (!entry.batched || entry.contacts.Count == 0)
            {
                continue;
            }

            ULS_GroupDrawStructure item = context.StructureAt(entry.index);
            if (!ULS_GroupLiftDraw.ThingDrawable(map, item.structure.def, item.drawCell, item.drawBounds, viewRect))
            {
                continue;
            }

            byte fadeQ = ULS_LiftClipRenderer.ContactShadowFadeQ(item.sunShadow01);
            foreach ((int contactClass, Matrix4x4 matrix) in entry.contacts)
            {
                if (!contactBucketIndex.TryGetValue((contactClass, fadeQ), out int index))
                {
                    index = contactBucketsUsed++;
                    if (index == contactBuckets.Count)
                    {
                        contactBuckets.Add(new ContactBucket());
                    }

                    ContactBucket fresh = contactBuckets[index];
                    fresh.contactClass = contactClass;
                    fresh.fadeQ = fadeQ;
                    fresh.frame.Clear();
                    contactBucketIndex.Add((contactClass, fadeQ), index);
                }

                contactBuckets[index].frame.Add(matrix);
            }
        }

        int visibleStep = ULS_LiftClipRenderer.StepFor(context.visible01);
        float sinkPerHiddenUnit = context.motion.SinkOf(context.sinkPerHiddenUnit);
        for (int i = 0; i < contactBucketsUsed; i++)
        {
            ContactBucket bucket = contactBuckets[i];
            ContactClass shape = contactClasses[bucket.contactClass];
            Mesh mesh = ULS_LiftClipRenderer.ContactShadowMesh(shape.open, visibleStep, sinkPerHiddenUnit,
                shape.clipZ, bucket.fadeQ, ULS_ContactShadowPieces.All);
            ULS_LiftClipRenderer.DrawLiftPartsMerged(ULS_LiftPartBatch.Slot.Contact, mesh, MatBases.EdgeShadow, null,
                bucket.frame, 0f, null, null);
        }
    }

    private void SubmitPlatformKind(ULS_GroupDrawContext context, List<int> kindBuckets, ULS_LiftPartBatch.Slot slot,
        float sink, int wallShadeLevel, float brightness, bool shaded)
    {
        foreach (int b in kindBuckets)
        {
            Bucket bucket = buckets[b];
            if (bucket.frame.Count == 0)
            {
                continue;
            }

            Material material = shaded
                ? context.presenter.PlatformMaterial(ULS_LiftClipRenderer.PlatformShadeMaterial(bucket.material, brightness))
                : bucket.material;
            SubmitShape(context, bucket, slot, context.visible01, sink, wallShadeLevel, material,
                shaded ? context.presenter.PlatformLightMark(material) : null, null);
        }
    }

    private void SubmitShape(ULS_GroupDrawContext context, Bucket bucket, ULS_LiftPartBatch.Slot slot,
        float visible, float sink, int wallShadeLevel, Material material, Material companion, ULS_LiftPartBatch batch)
    {
        Shape shape = shapes[bucket.shape];
        PrepareShape(context, shape, visible, sink, wallShadeLevel);
        if (shape.placed == null)
        {
            return;
        }

        if (ULS_InstancedShaders.ClipMaterial(material, ULS_InstancedShaders.Fetch.Instances, companion: companion) != null)
        {
            ULS_LiftClipRenderer.DrawLiftPartsMerged(slot, shape.placed, material, companion, bucket.frame, sink,
                batch, shape.lines);
            return;
        }

        if (shape.frameMesh == null)
        {
            ULS_LiftPart part = shape.framePart;
            shape.frameSunk = sink != 0f && ULS_LiftMeshKernel.Unclipped(part.mesh, part.localToCenter, sink, shape.lines);
            shape.frameMesh = shape.frameSunk ? shape.placed : ULS_LiftMeshKernel.Build(part, sink, shape.lines);
        }

        if (shape.frameMesh != null && ULS_EngineMeshReader.VertexCount(shape.frameMesh) != 0)
        {
            ULS_LiftClipRenderer.DrawLiftPartsMerged(slot, shape.frameMesh, material, companion, bucket.frame,
                shape.frameSunk ? sink : 0f, batch, null);
        }
    }

    private void PrepareShape(ULS_GroupDrawContext context, Shape shape, float visible, float sink, int wallShadeLevel)
    {
        int mapId = context.map.uniqueID;
        bool shaftClip = context.motion.shaftClip;
        if (shape.source == ShapeSource.Cover)
        {
            if (shape.frameSerial == frameSerial)
            {
                return;
            }

            shape.frameSerial = frameSerial;
        }
        else
        {
            int frame = RealTime.frameCount;
            if (shape.memoFrame == frame && shape.memoGeneration == sharedShapeGeneration &&
                shape.memoMapId == mapId && shape.memoVisible == visible && shape.memoSink == sink &&
                shape.memoWallShadeLevel == wallShadeLevel && shape.memoShaftClip == shaftClip)
            {
                return;
            }

            shape.memoFrame = frame;
            shape.memoGeneration = sharedShapeGeneration;
            shape.memoMapId = mapId;
            shape.memoVisible = visible;
            shape.memoSink = sink;
            shape.memoWallShadeLevel = wallShadeLevel;
            shape.memoShaftClip = shaftClip;
        }

        shape.placed = null;
        shape.frameMesh = null;
        shape.frameSunk = false;
        ULS_LiftPart part = shape.part;
        switch (shape.source)
        {
            case ShapeSource.Cover:
                part = part with { mesh = ULS_TransitCoverDraw.Refetch(shape.cover) };
                break;
            case ShapeSource.WallShade:
                if (wallShadeLevel == 0)
                {
                    return;
                }

                part = part with { mesh = ULS_TransitCoverDraw.WallShadeMesh(context.map, shape.walls, wallShadeLevel) };
                break;
        }

        if (part.mesh == null)
        {
            return;
        }

        float south = ULS_LiftClipRenderer.SouthClipLineRel(part.southLineRel, shape.startOffset, sink);
        ULS_LiftClipLines lines = shaftClip ? shape.side.Lines(south, visible) : ULS_LiftClipLines.Unbounded;
        Mesh placed = ULS_LiftMeshKernel.Build(part, 0f, ULS_LiftClipLines.Unbounded);
        if (placed == null || ULS_EngineMeshReader.VertexCount(placed) == 0)
        {
            return;
        }

        Bounds bounds = placed.bounds;
        bounds.center -= new Vector3(0f, 0f, sink);
        if (!ULS_WellClip.Outside(bounds, lines))
        {
            shape.placed = placed;
            shape.framePart = part;
            shape.lines = lines;
        }
    }

    private bool RefetchCovers()
    {
        foreach (int index in coverShapes)
        {
            if (ULS_TransitCoverDraw.Refetch(shapes[index].cover) == null)
            {
                return false;
            }
        }

        return true;
    }

    private static ulong PlatformCoverPrint(ULS_GroupDrawContext context)
    {
        ulong hash = 14695981039346656037UL;
        foreach (Building_LiftController member in context.members)
        {
            if (!member.CoverSealed)
            {
                hash = Mix(hash, -1);
                continue;
            }

            for (int k = 0; k < ULS_ControllerCover.Kinds.Length; k++)
            {
                float carried = ULS_ControllerCover.Kinds[k].carriedOf(member);
                hash = Mix(hash, (int)MathF.Round(Math.Clamp(carried, 0f, 1f) * 255f));
            }
        }

        return hash;
    }

    private bool ResamplePlatformCovers(ULS_GroupDrawContext context)
    {
        float heatKeep = ULS_TransitCoverDraw.PlatformHeatKeep(context.platformWellDepth);
        foreach (MemberEntry entry in memberEntries)
        {
            if (!entry.coversTracked)
            {
                continue;
            }

            int count = ULS_TransitCoverDraw.Collect(context.map, entry.member, entry.cell,
                ULS_TransitCoverDraw.Part.PlatformPlate, heatKeep);
            if (count != entry.coverMaterials.Count)
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                if (ULS_TransitCoverDraw.Results[i].material != entry.coverMaterials[i])
                {
                    return false;
                }
            }

            for (int i = 0; i < count; i++)
            {
                shapes[entry.coverFirst + i].cover = ULS_TransitCoverDraw.ResultHandles[i];
            }
        }

        return true;
    }

    private void ClearFrame()
    {
        foreach (Bucket bucket in buckets)
        {
            bucket.frame.Clear();
        }

        foreach (ShaftClass shaft in shaftClasses)
        {
            shaft.frame.Clear();
        }
    }

    private void EnsureCurrent(ULS_GroupDrawContext context)
    {
        if (builtVersion == version && ReferenceEquals(signedContext, context) &&
            signedFillSerial == context.FillSerial && signedEdgeSerial == context.EdgeStarts.BuildSerial)
        {
            return;
        }

        ulong signature = Signature(context);
        int heatLevel = ULS_TransitCoverDraw.HeatLevel(ULS_TransitCoverDraw.PlatformHeatKeep(context.platformWellDepth));
        if (!(builtVersion == version && builtSignature == signature &&
              (coverShapes.Count == 0 || builtHeatLevel == heatLevel)))
        {
            Rebuild(context);
            builtVersion = version;
            builtSignature = signature;
            builtHeatLevel = heatLevel;
        }

        signedContext = context;
        signedFillSerial = context.FillSerial;
        signedEdgeSerial = context.EdgeStarts.BuildSerial;
    }

    private static ulong Signature(ULS_GroupDrawContext context)
    {
        ulong hash = 14695981039346656037UL;
        hash = Mix(hash, context.map.uniqueID);
        hash = Mix(hash, context.groupId);
        hash = Mix(hash, UniversalLiftStructureMod.Settings.requireOverhangSupport ? 1 : 0);
        ULS_PlatformMotion motion = context.motion;
        hash = Mix(hash, BitConverter.SingleToInt32Bits(motion.offset.x));
        hash = Mix(hash, BitConverter.SingleToInt32Bits(motion.offset.y));
        hash = Mix(hash, BitConverter.SingleToInt32Bits(motion.offset.z));
        hash = Mix(hash, (motion.southSink ? 1 : 0) | (motion.shaftClip ? 2 : 0) | (motion.viewCarriesPawns ? 4 : 0));
        for (int k = 0; k < ULS_ControllerCover.Kinds.Length; k++)
        {
            hash = Mix(hash, ULS_ControllerCover.Kinds[k].Visible ? 1 : 0);
        }

        hash = Mix(hash, context.members.Count);
        foreach (Building_LiftController member in context.members)
        {
            hash = Mix(hash, member.thingIDNumber);
            hash = Mix(hash, member.Position.x);
            hash = Mix(hash, member.Position.z);
        }

        hash = Mix(hash, context.StructureCount);
        for (int i = 0; i < context.StructureCount; i++)
        {
            ULS_GroupDrawStructure item = context.StructureAt(i);
            Building structure = item.structure;
            hash = Mix(hash, structure.thingIDNumber);
            hash = Mix(hash, item.drawCell.x);
            hash = Mix(hash, item.drawCell.z);
            hash = Mix(hash, item.drawRot.AsInt);
            hash = Mix(hash, RuntimeHelpers.GetHashCode(structure.Graphic));
            hash = Mix(hash, BitConverter.SingleToInt32Bits(item.doorOpen01));
            hash = Mix(hash, item.holder?.thingIDNumber ?? -1);
            hash = Mix(hash, ULS_LiftClipRenderer.DoorStateBits(structure));
        }

        ulong edgeStarts = context.EdgeStarts.Fingerprint();
        hash = Mix(hash, (int)edgeStarts);
        hash = Mix(hash, (int)(edgeStarts >> 32));

        IReadOnlyList<ULS_PlatformContentItem> content = context.PlatformContent();
        hash = Mix(hash, content.Count);
        foreach (ULS_PlatformContentItem item in content)
        {
            hash = Mix(hash, item.thing.thingIDNumber);
            hash = Mix(hash, item.rootCell.x);
            hash = Mix(hash, item.rootCell.z);
            hash = Mix(hash, item.rot.AsInt);
        }

        return hash;
    }

    private static ulong Mix(ulong hash, int value)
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

    private void Rebuild(ULS_GroupDrawContext context)
    {
        rebuildSerial++;
        shapes.Clear();
        shapeIndex.Clear();
        bucketIndex.Clear();
        buckets.Clear();
        plateBuckets.Clear();
        coverBuckets.Clear();
        wallShadeBuckets.Clear();
        segmentBuckets.Clear();
        segmentAfter.Clear();
        shaftClasses.Clear();
        shaftClassIndex.Clear();
        contactClasses.Clear();
        contactClassIndex.Clear();
        memberEntries.Clear();
        structureEntries.Clear();
        batchedStructures.Clear();
        coverShapes.Clear();

        Map map = context.map;
        ULS_ShaftBounds bounds = ULS_ShaftBounds.FromContext(context);
        ULS_PlatformMotion motion = context.motion;
        bool hasRead = false;
        CellRect read = default;

        float heatKeep = ULS_TransitCoverDraw.PlatformHeatKeep(context.platformWellDepth);
        float plateAltitude = ULS_ControllerFrame.WellBandAltitude + ULS_LiftClipRenderer.LiftPlatformLift;
        float shaftAltitude = ULS_ControllerFrame.WellBandAltitude + ULS_GroupLiftDraw.ShaftWallShadeLift;
        foreach (Building_LiftController member in context.members)
        {
            IntVec3 cell = member.Position;
            Include(ref read, ref hasRead, CellRect.SingleCell(cell));
            var entry = new MemberEntry { cell = cell, member = member };
            memberEntries.Add(entry);
            ULS_LiftClipRenderer.CollectPlatformParts(cell, Rot4.North, IntVec2.One, bounds, partsScratch);
            if (partsScratch.Count == 0)
            {
                continue;
            }

            ULS_LiftPart plate = partsScratch[0];
            float southLineRel = plate.southLineRel;
            ULS_SideClipFrame side = ULS_LiftClipRenderer.FootprintSideClip(cell, Rot4.North, IntVec2.One, bounds);
            Vector3 position = GenThing.TrueCenter(cell, Rot4.North, IntVec2.One, 0f) + motion.offset;
            position.y = plateAltitude + motion.offset.y;
            Matrix4x4 matrix = Matrix4x4.TRS(position, Quaternion.identity, Vector3.one);
            entry.parts.Add((BucketFor(ShapeFor(plate, side, 0f, ShapeSource.Fixed, 0, default), plate.material,
                plateBuckets), matrix));

            int coverCount = ULS_TransitCoverDraw.Collect(map, member, cell,
                ULS_TransitCoverDraw.Part.PlatformPlate, heatKeep);
            entry.coversTracked = true;
            entry.coverFirst = shapes.Count;
            entry.coverMaterials.Clear();
            for (int i = 0; i < coverCount; i++)
            {
                (Mesh mesh, Material material) cover = ULS_TransitCoverDraw.Results[i];
                var part = new ULS_LiftPart(cover.mesh, Matrix4x4.identity, cover.material, 0, southLineRel,
                    "uls_lift_clip_platform_cover");
                int shape = ShapeFor(part, side, 0f, ShapeSource.Cover, 0, ULS_TransitCoverDraw.ResultHandles[i]);
                entry.parts.Add((BucketFor(shape, cover.material, coverBuckets), matrix));
                entry.coverMaterials.Add(cover.material);
            }

            int walls = ULS_TransitCoverDraw.WallShadeMask(map, member, cell);
            if (walls != 0)
            {
                var part = new ULS_LiftPart(null, Matrix4x4.identity, MatBases.EdgeShadow, 0, southLineRel,
                    "uls_lift_clip_platform_wall_shade");
                entry.parts.Add((BucketFor(ShapeFor(part, side, 0f, ShapeSource.WallShade, walls, default),
                    MatBases.EdgeShadow, wallShadeBuckets), matrix));
            }

            if (!bounds.IsSupport(cell + IntVec3.North))
            {
                int clipCells = cell.z + 1 - bounds.SouthZ(cell.x, cell.z);
                if (!shaftClassIndex.TryGetValue(clipCells, out int shaft))
                {
                    shaft = shaftClasses.Count;
                    shaftClasses.Add(new ShaftClass { clipCells = clipCells });
                    shaftClassIndex.Add(clipCells, shaft);
                }

                entry.shaftClass = shaft;
                entry.shaftMatrix = Matrix4x4.TRS(new Vector3(cell.x + 0.5f, shaftAltitude, cell.z + 0.5f),
                    Quaternion.identity, Vector3.one);
            }
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        float contactAltitude = AltitudeLayer.Shadows.AltitudeFor();
        int segment = 0;
        for (int i = 0; i < context.StructureCount; i++)
        {
            ULS_GroupDrawStructure item = context.StructureAt(i);
            Building structure = item.structure;
            var entry = new StructureEntry { index = i };
            structureEntries.Add(entry);
            segmentAfter.Add(-1);
            if (ULS_LiftClipRenderer.PartsVaryPerFrame(structure) || structure.def == null)
            {
                segmentAfter[i] = ++segment;
                continue;
            }

            entry.batched = true;
            batchedStructures.Add(structure);
            CellRect rect = GenAdj.OccupiedRect(item.drawCell, item.drawRot, structure.def.Size);
            Include(ref read, ref hasRead, rect);
            ULS_LiftClipRenderer.CollectParts(structure, item.drawRot, item.drawCell, bounds, partsScratch,
                item.doorOpen01, item.holder);
            if (partsScratch.Count > 0)
            {
                float startOffset = ULS_LiftClipRenderer.StructureStartOffset(structure, item.drawRot, item.drawCell,
                    bounds, partsScratch, context.EdgeStarts);
                ULS_SideClipFrame side = ULS_LiftClipRenderer.FootprintSideClip(item.drawCell, item.drawRot,
                    structure.def.Size, bounds);
                Vector3 center = GenThing.TrueCenter(item.drawCell, item.drawRot, structure.def.Size, 0f) +
                                 motion.offset;
                float baseAltitude = ULS_LiftClipRenderer.LiftingBodyAltitude(map, rect.minZ);
                float altitudeStep = structure is Building_Door ? ULS_LiftClipRenderer.DoorPartAltitudeStep(map) : 0f;
                foreach (ULS_LiftPart part in partsScratch)
                {
                    Vector3 position = center;
                    position.y = baseAltitude + altitudeStep * part.altitudeLevel + motion.offset.y;
                    int shape = ShapeFor(part, side, startOffset, ShapeSource.Fixed, 0, default);
                    entry.parts.Add((BucketFor(shape, part.material, SegmentBuckets(segment), segment),
                        Matrix4x4.TRS(position, Quaternion.identity, Vector3.one)));
                }
            }

            if (!structure.def.castEdgeShadows)
            {
                continue;
            }

            foreach (IntVec3 cell in rect)
            {
                var contact = new ContactClass(ULS_LiftClipRenderer.ContactShadowOpen(map, groupComp, bounds, cell),
                    ULS_LiftClipRenderer.ContactShadowClipZ(bounds, cell, motion));
                if (!contactClassIndex.TryGetValue(contact, out int index))
                {
                    index = contactClasses.Count;
                    contactClasses.Add(contact);
                    contactClassIndex.Add(contact, index);
                }

                entry.contacts.Add((index, Matrix4x4.TRS(new Vector3(cell.x, contactAltitude, cell.z) + motion.offset,
                    Quaternion.identity, Vector3.one)));
            }
        }

        partsScratch.Clear();
        builtPlatformCoverPrint = PlatformCoverPrint(context);
        readRect = hasRead ? read.ExpandedBy(1) : CellRect.Empty;
        groupComp.RenderView.CellIndex.Register(this, readRect, ReadKinds);
    }

    private static void Include(ref CellRect read, ref bool hasRead, CellRect rect)
    {
        read = hasRead ? read.Encapsulate(rect) : rect;
        hasRead = true;
    }

    private int ShapeFor(in ULS_LiftPart part, in ULS_SideClipFrame side, float startOffset, ShapeSource source,
        int walls, ULS_TransitCoverDraw.CoverHandle cover)
    {
        if (source == ShapeSource.Cover)
        {
            coverShapes.Add(shapes.Count);
            return AddShape(part, side, startOffset, source, walls, cover);
        }

        var key = new ShapeKey(source == ShapeSource.Fixed ? part.mesh.GetInstanceID() : 0, part.meshName,
            part.localToCenter, part.southLineRel, startOffset, side.west, side.east, side.bandDepth, side.bandOffset,
            source, walls);
        if (shapeIndex.TryGetValue(key, out int index))
        {
            return index;
        }

        if (!sharedShapes.TryGetValue(key, out Shape shared))
        {
            shared = NewShape(part, side, startOffset, source, walls, cover);
            sharedShapes.Add(key, shared);
        }

        index = shapes.Count;
        shapes.Add(shared);
        shapeIndex.Add(key, index);
        return index;
    }

    private int AddShape(in ULS_LiftPart part, in ULS_SideClipFrame side, float startOffset, ShapeSource source,
        int walls, ULS_TransitCoverDraw.CoverHandle cover)
    {
        shapes.Add(NewShape(part, side, startOffset, source, walls, cover));
        return shapes.Count - 1;
    }

    private static Shape NewShape(in ULS_LiftPart part, in ULS_SideClipFrame side, float startOffset,
        ShapeSource source, int walls, ULS_TransitCoverDraw.CoverHandle cover)
    {
        return new Shape
        {
            part = part with { material = null, companion = null },
            side = side,
            startOffset = startOffset,
            source = source,
            walls = walls,
            cover = cover
        };
    }

    private List<int> SegmentBuckets(int segment)
    {
        while (segmentBuckets.Count <= segment)
        {
            segmentBuckets.Add(new List<int>());
        }

        return segmentBuckets[segment];
    }

    private int BucketFor(int shape, Material material, List<int> kindBuckets, int segment = 0)
    {
        if (bucketIndex.TryGetValue((shape, material, segment), out int index))
        {
            return index;
        }

        index = buckets.Count;
        buckets.Add(new Bucket { shape = shape, material = material });
        bucketIndex.Add((shape, material, segment), index);
        kindBuckets.Add(index);
        return index;
    }
}
