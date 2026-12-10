namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    private sealed class FrameLookMaterials
    {
        internal readonly Material Underfield;
        internal readonly Material Corner;
        internal readonly Material Tile;

        internal FrameLookMaterials(float underfieldAlpha, float cornerAlpha, float tileAlpha)
        {
            Underfield = MaterialPool.MatFrom("Things/Building/BuildingFrame/Underfield", ShaderDatabase.Transparent,
                FrameLookColor(underfieldAlpha));
            Corner = MaterialPool.MatFrom(ContentFinder<Texture2D>.Get("Things/Building/BuildingFrame/Corner"),
                ShaderDatabase.MetaOverlay, FrameLookColor(cornerAlpha));
            Tile = MaterialPool.MatFrom(ContentFinder<Texture2D>.Get("Things/Building/BuildingFrame/Tile"),
                ShaderDatabase.MetaOverlay, FrameLookColor(tileAlpha));
        }
    }

    private static Color FrameLookColor(float alpha) => ULS_Palette.LoweredState.ToTransparent(alpha);

    private static FrameLookMaterials liftingFrameMaterials;
    private static FrameLookMaterials loweredFrameMaterials;

    private static FrameLookMaterials LiftingFrameMaterials =>
        liftingFrameMaterials ??= new FrameLookMaterials(0.35f, 0.9f, 0.65f);

    private static FrameLookMaterials LoweredFrameMaterials =>
        loweredFrameMaterials ??= new FrameLookMaterials(0.2f, 0.55f, 0.4f);

    private static float FramePieceAltitudeStep(Map map)
    {
        return map == null ? 0f : LiftingRowAltitudeStep(map) * 0.25f;
    }

    internal static void DrawLoweredFrameLook(Frame frame, IntVec3 rootCell, Rot4 rot, float baseAltitude,
        float pieceAltitudeStep)
    {
        CollectLoweredFrameLookParts(frame, rootCell, rot, pieceAltitudeStep, framePartsScratch);
        Vector3 center = GenThing.TrueCenter(rootCell, rot, frame.def.Size, baseAltitude);
        Matrix4x4 toWorld = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one);
        foreach (ULS_LiftPart part in framePartsScratch)
        {
            DrawLiftPart(part.mesh, toWorld * part.localToCenter, part.material);
        }
    }

    internal static void CollectLoweredFrameLookParts(Frame frame, IntVec3 rootCell, Rot4 rot,
        float pieceAltitudeStep, List<ULS_LiftPart> parts)
    {
        CollectFrameParts(frame, rot, rootCell, ULS_ShaftBounds.Standalone(null), LoweredFrameMaterials,
            pieceAltitudeStep, parts);
    }

    private static void CollectFrameParts(Frame frame, Rot4 rot, IntVec3 rootCell, ULS_ShaftBounds bounds,
        FrameLookMaterials materials, float pieceAltitudeStep, List<ULS_LiftPart> parts)
    {
        parts.Clear();
        IntVec2 size = frame.def.Size;
        IntVec2 rotatedSize = rot.IsHorizontal ? new IntVec2(size.z, size.x) : size;
        CellRect rect = GenAdj.OccupiedRect(rootCell, rot, size);
        float centerZ = ULS_LiftOverhang.RectCenter(rect).z;
        float south = ULS_LiftOverhang.SouthBoundary(rect, bounds) - centerZ;

        parts.Add(new ULS_LiftPart(MeshPool.plane10,
            Matrix4x4.TRS(Vector3.zero, rot.AsQuat, new Vector3(size.x * 1.15f, 1f, size.z * 1.15f)),
            materials.Underfield, 0, south, "uls_frame_quad_underfield"));

        int tileCount = (int)MathF.Ceiling(frame.PercentComplete * rotatedSize.x * rotatedSize.z * 4f);
        int tilesPerRow = rotatedSize.x * 2;
        Vector3 tileOrigin = new Vector3(0.25f - rotatedSize.x * 0.5f, pieceAltitudeStep,
            0.25f - rotatedSize.z * 0.5f);
        for (int j = 0; j < tileCount; j++)
        {
            int row = j / tilesPerRow;
            Vector3 tileCenter = tileOrigin + new Vector3((j - row * tilesPerRow) * 0.5f, 0f, row * 0.5f);
            parts.Add(new ULS_LiftPart(MeshPool.plane10,
                Matrix4x4.TRS(tileCenter, Quaternion.identity, new Vector3(0.5f, 1f, 0.5f)),
                materials.Tile, 0, south, "uls_frame_quad_tile"));
        }

        float corner = Math.Min(rotatedSize.x, rotatedSize.z) * 0.38f;
        for (int i = 0; i < 4; i++)
        {
            int dx = i < 2 ? -1 : 1;
            int dz = i is 1 or 2 ? 1 : -1;
            Vector3 cornerCenter = new Vector3(dx * (rotatedSize.x * 0.5f - corner * 0.5f),
                pieceAltitudeStep * 2f, dz * (rotatedSize.z * 0.5f - corner * 0.5f));
            parts.Add(new ULS_LiftPart(MeshPool.plane10,
                Matrix4x4.TRS(cornerCenter, new Rot4(i).AsQuat, new Vector3(corner, 1f, corner)),
                materials.Corner, 0, south, "uls_frame_quad_corner"));
        }

        if (frame.BuildDef?.building?.isAttachment == true)
        {
            Matrix4x4 attach = Matrix4x4.Translate((rot.AsVector2 * 0.5f).ToVector3());
            for (int i = 0; i < parts.Count; i++)
            {
                parts[i] = parts[i] with { localToCenter = attach * parts[i].localToCenter };
            }
        }
    }

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> framePartsScratch = new List<ULS_LiftPart>();
}
