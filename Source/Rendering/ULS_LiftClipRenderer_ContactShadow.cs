namespace Universal_Lift_Structure;

internal enum ULS_ContactShadowPieces : byte
{
    All,
    Carried,
    Ground
}

public static partial class ULS_LiftClipRenderer
{
    private const float ContactShadowInDist = 0.45f;

    private static readonly Color32 ContactShadowed = new Color32(195, 195, 195, byte.MaxValue);
    private static readonly Color32 ContactLit = new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue,
        byte.MaxValue);

    private readonly record struct ContactShadowKey(ushort open, int visibleStep, short sinkQ, short clipZ,
        byte fadeQ, ULS_ContactShadowPieces pieces);

    private static readonly ULS_FrameMeshCache<ContactShadowKey> contactShadowCache =
        new ULS_FrameMeshCache<ContactShadowKey>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> contactVerts = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> contactColors = new List<Color32>();

    [ULS_ScratchBuffer]
    private static readonly List<int> contactTris = new List<int>();

    [ULS_ScratchBuffer]
    private static readonly List<ContactVertex> contactClipped = new List<ContactVertex>(6);

    private readonly struct ContactVertex : IULS_ClipVertex<ContactVertex>
    {
        internal readonly float X;
        internal readonly float Z;
        internal readonly Color32 C;

        internal ContactVertex(float x, float z, Color32 c)
        {
            X = x;
            Z = z;
            C = c;
        }

        public float Along(bool alongX) => alongX ? X : Z;

        public static ContactVertex Lerp(in ContactVertex from, in ContactVertex to, float t) =>
            new ContactVertex(from.X + (to.X - from.X) * t, from.Z + (to.Z - from.Z) * t,
                Color32.Lerp(from.C, to.C, t));
    }

    internal static void DrawLiftingContactShadow(Building loweredBuilding, Rot4 rot, IntVec3 rootCell,
        float visible01, float sinkPerHiddenUnit, float fade01, ULS_ShaftBounds bounds, in ULS_PlatformMotion motion,
        ULS_ContactShadowPieces pieces = ULS_ContactShadowPieces.All)
    {
        Map map = bounds.Map;
        if (!ContactShadowEnabled(map, loweredBuilding))
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        int visibleStep = StepFor(visible01);
        byte fadeQ = ContactShadowFadeQ(fade01);
        float y = AltitudeLayer.Shadows.AltitudeFor();
        sinkPerHiddenUnit = motion.SinkOf(sinkPerHiddenUnit);
        foreach (IntVec3 cell in GenAdj.OccupiedRect(rootCell, rot, loweredBuilding.def.Size))
        {
            int open = ContactShadowOpen(map, groupComp, bounds, cell);
            short clipZ = ContactShadowClipZ(bounds, cell, motion);
            Mesh mesh = ContactShadowMesh(open, visibleStep, sinkPerHiddenUnit, clipZ, fadeQ, pieces);
            DrawLiftPart(mesh,
                Matrix4x4.TRS(new Vector3(cell.x, y, cell.z) + motion.offset, Quaternion.identity, Vector3.one),
                MatBases.EdgeShadow);
        }
    }

    internal static Mesh ContactShadowMesh(int open, int visibleStep, float sinkPerHiddenUnit, short clipZ, byte fadeQ,
        ULS_ContactShadowPieces pieces)
    {
        ContactShadowKey key = new ContactShadowKey((ushort)open, visibleStep, QuantizeToShort(sinkPerHiddenUnit),
            clipZ, fadeQ, pieces);
        if (!contactShadowCache.TryGet(key, out Mesh mesh))
        {
            mesh = contactShadowCache.Rent("uls_lift_contact_shadow");
            contactVerts.Clear();
            contactColors.Clear();
            contactTris.Clear();
            AppendContactShadow(contactVerts, contactColors, contactTris, Vector3.zero, open,
                (1f - Visible01ForStep(visibleStep)) * sinkPerHiddenUnit, clipZ, fadeQ / 64f, pieces);
            ULS_EngineMeshWriter.Write(mesh, contactVerts, contactTris, colors: contactColors);
            contactShadowCache.Add(key, mesh);
        }

        return mesh;
    }

    internal static bool ContactShadowEnabled(Map map, Building loweredBuilding)
    {
        return loweredBuilding?.def != null && loweredBuilding.def.castEdgeShadows && DebugViewSettings.drawShadows &&
               !map.Biome.disableShadows;
    }

    internal static byte ContactShadowFadeQ(float fade01)
    {
        return (byte)Math.Clamp((int)MathF.Round(fade01 * 64f), 0, 64);
    }

    internal static int ContactShadowOpen(Map map, ULS_ControllerGroupMapComponent groupComp, ULS_ShaftBounds bounds,
        IntVec3 cell)
    {
        int open = 0;
        for (int i = 0; i < 4; i++)
        {
            IntVec3 side = cell + GenAdj.CardinalDirections[i];
            if (IsContactShadowOpen(map, groupComp, side))
            {
                open |= 1 << i;
                if (bounds.IsSupport(side))
                {
                    open |= 1 << (8 + i);
                }
            }
        }

        for (int i = 0; i < 4; i++)
        {
            IntVec3 diagonal = cell + GenAdj.DiagonalDirectionsAround[i];
            if ((open & DiagonalSidePairs[i]) == DiagonalSidePairs[i] &&
                IsContactShadowOpen(map, groupComp, diagonal))
            {
                open |= 1 << (4 + i);
                if (bounds.IsSupport(diagonal))
                {
                    open |= 1 << (12 + i);
                }
            }
        }

        return open;
    }

    internal static short ContactShadowClipZ(ULS_ShaftBounds bounds, IntVec3 cell, in ULS_PlatformMotion motion)
    {
        return motion.shaftClip ? (short)(bounds.SouthZ(cell.x, cell.z) - cell.z) : short.MinValue;
    }

    private static bool IsContactShadowOpen(Map map, ULS_ControllerGroupMapComponent groupComp, IntVec3 cell)
    {
        if (!cell.InBounds(map) || groupComp.IsEdgeShadowHole(cell))
        {
            return false;
        }

        Building edifice = map.edificeGrid[cell];
        return edifice?.def == null || !edifice.def.castEdgeShadows;
    }

    internal static Mesh ContactShadowMeshProbe(int open, float drop, float clipZ, float fade01)
    {
        Mesh mesh = ULS_EngineMeshWriter.NewMesh("uls_lift_contact_shadow_probe");
        contactVerts.Clear();
        contactColors.Clear();
        contactTris.Clear();
        AppendContactShadow(contactVerts, contactColors, contactTris, Vector3.zero, open, drop, clipZ, fade01,
            ULS_ContactShadowPieces.All);
        ULS_EngineMeshWriter.Write(mesh, contactVerts, contactTris, colors: contactColors);
        return mesh;
    }

    internal static void AppendContactShadow(List<Vector3> verts, List<Color32> colors, List<int> tris,
        Vector3 origin, int open, float drop, float clipZ, float fade01, ULS_ContactShadowPieces pieces)
    {
        int start = verts.Count;
        AppendContactPieces(verts, colors, tris, open, drop, clipZ, fade01, pieces);
        for (int i = start; i < verts.Count; i++)
        {
            verts[i] += origin;
        }
    }

    private static void AppendContactPieces(List<Vector3> verts, List<Color32> colors, List<int> tris, int open,
        float drop, float clipZ, float fade01, ULS_ContactShadowPieces pieces)
    {
        Color32 faded = Color32.Lerp(ContactLit, ContactShadowed, fade01);
        float top = 1f - drop;
        float bottom = -drop;

        if (pieces != ULS_ContactShadowPieces.Ground)
        {
            Span<ContactVertex> basePiece = stackalloc ContactVertex[4];
            basePiece[0] = new ContactVertex(0f, bottom, ContactShadowed);
            basePiece[1] = new ContactVertex(0f, top, ContactShadowed);
            basePiece[2] = new ContactVertex(1f, top, ContactShadowed);
            basePiece[3] = new ContactVertex(1f, bottom, ContactShadowed);
            AddClipped(verts, colors, tris, clipZ, basePiece);
        }

        if (pieces != ULS_ContactShadowPieces.All)
        {
            bool carried = pieces == ULS_ContactShadowPieces.Carried;
            for (int i = 0; i < 4; i++)
            {
                if ((open & (1 << i)) != 0 && ((open & (1 << (8 + i))) != 0) == carried)
                {
                    AddContactPiece(verts, colors, tris, ContactSidePieces[i], carried ? ContactShadowed : faded,
                        carried ? drop : 0f, carried ? clipZ : float.NegativeInfinity);
                }

                if ((open & (1 << (4 + i))) != 0 && ((open & (1 << (12 + i))) != 0) == carried)
                {
                    AddContactPiece(verts, colors, tris, ContactCornerPieces[i], carried ? ContactShadowed : faded,
                        carried ? drop : 0f, carried ? clipZ : float.NegativeInfinity);
                }
            }

            return;
        }

        int fullSides = 1 | (open >> 8) & 0xF;
        for (int i = 0; i < 4; i++)
        {
            if ((open & (1 << i)) != 0)
            {
                bool full = (fullSides & (1 << i)) != 0;
                bool moves = full || i != 2;
                AddContactPiece(verts, colors, tris, ContactSidePieces[i], full ? ContactShadowed : faded,
                    moves ? drop : 0f, moves ? clipZ : float.NegativeInfinity);
            }

            if ((open & (1 << (4 + i))) != 0)
            {
                bool full = (open & (1 << (12 + i))) != 0 ||
                            (fullSides & DiagonalSidePairs[i]) == DiagonalSidePairs[i];
                bool moves = full || i == 1 || i == 2;
                AddContactPiece(verts, colors, tris, ContactCornerPieces[i], full ? ContactShadowed : faded,
                    moves ? drop : 0f, moves ? clipZ : float.NegativeInfinity);
            }
        }
    }

    private static readonly (float x, float z, bool dark)[][] ContactSidePieces =
    {
        new[] { (0f, 1f, true), (0f, 1f + ContactShadowInDist, false), (1f, 1f + ContactShadowInDist, false), (1f, 1f, true) },
        new[] { (1f, 0f, true), (1f, 1f, true), (1f + ContactShadowInDist, 1f, false), (1f + ContactShadowInDist, 0f, false) },
        new[] { (0f, -ContactShadowInDist, false), (0f, 0f, true), (1f, 0f, true), (1f, -ContactShadowInDist, false) },
        new[] { (-ContactShadowInDist, 0f, false), (-ContactShadowInDist, 1f, false), (0f, 1f, true), (0f, 0f, true) }
    };

    private static readonly (float x, float z, bool dark)[][] ContactCornerPieces =
    {
        new[] { (-ContactShadowInDist, 0f, false), (0f, 0f, true), (0f, -ContactShadowInDist, false) },
        new[] { (-ContactShadowInDist, 1f, false), (0f, 1f + ContactShadowInDist, false), (0f, 1f, true) },
        new[] { (1f, 1f, true), (1f, 1f + ContactShadowInDist, false), (1f + ContactShadowInDist, 1f, false) },
        new[] { (1f, 0f, true), (1f + ContactShadowInDist, 0f, false), (1f, -ContactShadowInDist, false) }
    };

    private static void AddContactPiece(List<Vector3> verts, List<Color32> colors, List<int> tris,
        (float x, float z, bool dark)[] piece, Color32 darkColor, float drop, float clipZ)
    {
        Span<ContactVertex> polygon = stackalloc ContactVertex[piece.Length];
        for (int i = 0; i < piece.Length; i++)
        {
            polygon[i] = new ContactVertex(piece[i].x, piece[i].z - drop, piece[i].dark ? darkColor : ContactLit);
        }

        AddClipped(verts, colors, tris, clipZ, polygon);
    }

    private static void AddClipped(List<Vector3> verts, List<Color32> colors, List<int> tris, float clipZ,
        ReadOnlySpan<ContactVertex> polygon)
    {
        List<ContactVertex> clipped = contactClipped;
        ULS_HalfPlaneClip.Clip(polygon, clipped, clipZ, alongX: false, keepGreater: true);
        if (clipped.Count < 3)
        {
            return;
        }

        int start = verts.Count;
        foreach (ContactVertex v in clipped)
        {
            verts.Add(new Vector3(v.X, 0f, v.Z));
            colors.Add(v.C);
        }

        ULS_HalfPlaneClip.AppendFanTriangles(tris, start, clipped.Count);
    }
}
