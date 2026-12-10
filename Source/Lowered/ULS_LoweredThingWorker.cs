namespace Universal_Lift_Structure;

internal class ULS_LoweredThingWorker
{
    internal static readonly ULS_LoweredThingWorker Default = new();

    private static readonly List<(Type type, ULS_LoweredThingWorker worker)> registered = new();

    internal static void Register(Type type, ULS_LoweredThingWorker worker)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            if (registered[i].type == type)
            {
                ULS_LogText.Report("ULS_Log_Warning_Internal_LoweredThingWorker_DuplicateRegistration", type.FullName);
                return;
            }
        }

        registered.Add((type, worker));
    }

    internal static ULS_LoweredThingWorker For(Thing thing)
    {
        for (int i = 0; i < registered.Count; i++)
        {
            if (registered[i].type.IsInstanceOfType(thing))
            {
                return registered[i].worker;
            }
        }

        return Default;
    }

    internal virtual CellRect Footprint(Thing thing, IntVec3 anchor, Rot4 rotation) =>
        GenAdj.OccupiedRect(anchor, rotation, thing.def.size);

    internal virtual IntVec3 SpawnCell(Thing thing, IntVec3 anchor, Rot4 rotation) => anchor;

    internal virtual bool SelfDrawn => false;

    internal virtual void CollectGhostParts(Thing thing, ULS_LoweredRecord record, IntVec3 cell,
        List<(Mesh mesh, Matrix4x4 matrix, Material material)> into) =>
        ULS_PlatformPawnPose.CollectGhostParts(thing, record, cell, into);

    internal virtual float? SouthEdgeZ(Pawn pawn, float bodyZ, CellRect footprint)
    {
        return null;
    }

    internal virtual float OpaqueTopZ(Pawn pawn, Rot4 rot, ULS_LoweredRecord record)
    {
        PawnRenderer renderer = pawn.Drawer.renderer;
        renderer.EnsureGraphicsInitialized();
        Graphic body = renderer.BodyGraphic;
        bool humanlike = pawn.RaceProps.Humanlike;
        float bodyWidth = humanlike ? HumanlikeMeshPoolUtility.HumanlikeBodyWidthForPawn(pawn) : body?.drawSize.x ?? 1f;
        float bodyHeight = humanlike ? bodyWidth : body?.drawSize.y ?? 1f;
        Graphic head = humanlike ? renderer.HeadGraphic : null;
        float headSize = head != null ? HumanlikeMeshPoolUtility.HumanlikeHeadWidthForPawn(pawn) : 0f;
        if (TryGetLyingPose(pawn, record, out LyingPose pose))
        {
            if (!pose.angleFixed)
            {
                return MathF.Sqrt(bodyWidth * bodyWidth + bodyHeight * bodyHeight) * 0.5f;
            }

            float radians = pose.bodyAngle * (MathF.PI / 180f);
            float sin = MathF.Sin(radians);
            float cos = MathF.Cos(radians);
            float lyingTop = float.NegativeInfinity;
            if (pose.showBody || head == null)
            {
                lyingTop = RotatedOpaqueTop(body, pose.facing, bodyWidth, bodyHeight, Vector3.zero, sin, cos);
            }

            if (head != null)
            {
                lyingTop = Math.Max(lyingTop, RotatedOpaqueTop(head, pose.facing, headSize, headSize,
                    renderer.BaseHeadOffsetAt(pose.facing), sin, cos));
            }

            return pose.bodyOffsetZ + lyingTop;
        }

        float top = OpaqueTopRel(body, rot, bodyHeight);
        if (head != null)
        {
            top = Math.Max(top, renderer.BaseHeadOffsetAt(rot).z + OpaqueTopRel(head, rot, headSize));
        }

        return top;
    }

    private readonly record struct LyingPose(Rot4 facing, float bodyAngle, float bodyOffsetZ, bool showBody,
        bool angleFixed);

    private static bool TryGetLyingPose(Pawn pawn, ULS_LoweredRecord record, out LyingPose pose)
    {
        pose = default;
        PawnRenderer renderer = pawn.Drawer.renderer;
        bool humanlike = pawn.RaceProps.Humanlike;
        Building_Bed bed;
        Rot4 facing;
        float bodyAngle;
        float bodyOffsetZ;
        if (record is { drawPoseCaptured: true })
        {
            if (record.drawPosture == PawnPosture.Standing)
            {
                return false;
            }

            bed = humanlike ? record.bed : null;
            facing = record.drawFacing;
            bodyAngle = record.drawBodyAngle;
            bodyOffsetZ = record.drawBodyOffset.z;
        }
        else
        {
            if (!pawn.Dead && pawn.GetPosture() == PawnPosture.Standing)
            {
                return false;
            }

            bed = humanlike && !pawn.Dead && pawn.Spawned ? pawn.CurrentBed() : null;
            facing = renderer.LayingFacing();
            bodyAngle = renderer.BodyAngle(PawnRenderFlags.None);
            bodyOffsetZ = 0f;
            if (bed != null)
            {
                Rot4 away = bed.Rotation;
                away.AsInt += 2;
                bodyOffsetZ = -away.FacingCell.z * (renderer.BaseHeadOffsetAt(Rot4.South).z +
                                                    pawn.story.bodyType.bedOffset +
                                                    bed.def.building.bed_pawnDrawOffset);
            }
        }

        bool showBody = bed == null || bed.def.building.bed_showSleeperBody;
        showBody = pawn.mindState?.duty?.def?.drawBodyOverride ?? showBody;
        pose = new LyingPose(facing, bodyAngle, bodyOffsetZ, showBody,
            angleFixed: pawn.Dead || bed != null || !pawn.Downed);
        return true;
    }

    private static float RotatedOpaqueTop(Graphic graphic, Rot4 facing, float meshWidth, float meshHeight,
        Vector3 offset, float sin, float cos)
    {
        float halfX = meshWidth * 0.5f;
        float minZ = -meshHeight * 0.5f;
        float maxZ = meshHeight * 0.5f;
        if (graphic?.MatAt(facing)?.mainTexture is Texture2D texture &&
            ULS_TextureOpaqueBounds.TryGetBounds(texture, out Rect uv))
        {
            halfX = Math.Max(Math.Abs(uv.xMin - 0.5f), Math.Abs(uv.xMax - 0.5f)) * meshWidth;
            minZ = (uv.yMin - 0.5f) * meshHeight;
            maxZ = (uv.yMax - 0.5f) * meshHeight;
        }

        return offset.z * cos - offset.x * sin + halfX * Math.Abs(sin) + Math.Max(minZ * cos, maxZ * cos);
    }

    private static float OpaqueTopRel(Graphic graphic, Rot4 rot, float meshHeight)
    {
        if (graphic?.MatAt(rot)?.mainTexture is Texture2D texture &&
            ULS_TextureOpaqueBounds.TryGetVerticalBounds(texture, out _, out float maxV))
        {
            return (maxV - 0.5f) * meshHeight;
        }

        return meshHeight * 0.5f;
    }

    internal virtual void DrawLowered(Pawn pawn, CellRect footprint, Rot4 rotation)
    {
        throw new NotSupportedException(
            ULS_LogText.ThrowText("ULS_Log_Throw_Visual_LoweredThingWorker_DrawNotImplemented", GetType().Name, pawn));
    }
}
