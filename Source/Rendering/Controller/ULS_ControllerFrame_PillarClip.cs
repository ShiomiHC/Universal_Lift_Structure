namespace Universal_Lift_Structure;

internal static partial class ULS_ControllerFrame
{

    private readonly record struct PillarClip(byte mask, byte step, byte travelKind, float zKeep, float xInset);

    private const int PillarClipWestInward = 1 << 3;
    private const int PillarClipEastInward = 1 << 4;

    private static PillarClip ResolvePillarClip(Map map, IntVec3 cell, int groupId, bool auto, bool space,
        int sinkStep)
    {
        if (sinkStep <= 0)
        {
            return default;
        }

        IntVec3 south = cell + IntVec3.South;
        bool sideContinues = ULS_Utility.TryGetControllerAt(map, south, out Building_LiftController below) &&
                             below.ControllerGroupId == groupId;
        int mask = 0;
        if (NeedsPillarClipAt(map, south, groupId))
        {
            mask |= 1 << (int)SidePart.Front;
            for (int part = 0; part < SideParts; part++)
            {
                if (part != (int)SidePart.Front && !sideContinues &&
                    NeedsPillarClipAt(map, south + new IntVec3(part - 1, 0, 0), groupId))
                {
                    mask |= 1 << part;
                }
            }
        }

        if (NeedsPillarClipAt(map, cell + IntVec3.West, groupId))
        {
            mask |= PillarClipWestInward;
        }

        if (NeedsPillarClipAt(map, cell + IntVec3.East, groupId))
        {
            mask |= PillarClipEastInward;
        }

        if (mask == 0)
        {
            return default;
        }

        float sink01 = sinkStep / (float)SideSinkSteps;
        float sinkD = SideSinkTravelFor(auto, space) * sink01;
        float zKeep = sinkD - 0.5f - FrameWidth * (1f - sink01);
        return new PillarClip((byte)mask, (byte)sinkStep,
            (byte)((auto ? 2 : 0) + (space ? 1 : 0)), zKeep, FrameWidth * (1f - sink01));
    }

    private static bool NeedsPillarClipAt(Map map, IntVec3 below, int groupId)
    {
        if (!below.InBounds(map) || IsOpenWater(map, below, groupId))
        {
            return false;
        }

        return !(ULS_Utility.TryGetControllerAt(map, below, out Building_LiftController controller) &&
                 controller.ControllerGroupId == groupId);
    }

    private readonly record struct PillarClipKey(Mesh source, byte mask, byte step, byte travelKind);

    private static readonly Dictionary<PillarClipKey, Mesh> PillarClipMeshes = new Dictionary<PillarClipKey, Mesh>();

    private static Mesh Clipped(Mesh source, in PillarClip clip)
    {
        if (clip.mask == 0 || source == null)
        {
            return source;
        }

        PillarClipKey key = new PillarClipKey(source, clip.mask, clip.step, clip.travelKind);
        if (!PillarClipMeshes.TryGetValue(key, out Mesh mesh))
        {
            mesh = BuildClippedMesh(source, clip.mask, clip.zKeep, clip.xInset);
            PillarClipMeshes.Add(key, mesh);
        }

        return mesh;
    }

    private static Mesh BuildClippedMesh(Mesh source, int mask, float zKeep, float xInset)
    {
        List<Vector3> sourceVerts = new List<Vector3>();
        List<Vector2> sourceUvs = new List<Vector2>();
        List<int> sourceTris = new List<int>();
        ULS_EngineMeshReader.Positions(source, sourceVerts);
        ULS_EngineMeshReader.Uv0(source, sourceUvs);
        ULS_EngineMeshReader.Triangles(source, sourceTris);
        PolygonClipper clipper = new PolygonClipper();
        for (int t = 0; t + 2 < sourceTris.Count; t += 3)
        {
            for (int part = 0; part < SideParts; part++)
            {
                for (int k = 0; k < 3; k++)
                {
                    int index = sourceTris[t + k];
                    clipper.Add(sourceVerts[index], sourceUvs[index]);
                }

                if (part > 0)
                {
                    clipper.Clip(alongX: true, part == 1 ? -0.5f : 0.5f, keepGreater: true);
                }

                if (part < SideParts - 1)
                {
                    clipper.Clip(alongX: true, part == 0 ? -0.5f : 0.5f, keepGreater: false);
                }

                if ((mask & (1 << part)) != 0)
                {
                    clipper.Clip(alongX: false, zKeep, keepGreater: true);
                }

                if (part == (int)SidePart.West && (mask & PillarClipWestInward) != 0)
                {
                    clipper.Clip(alongX: true, -0.5f - xInset, keepGreater: true);
                }

                if (part == (int)SidePart.East && (mask & PillarClipEastInward) != 0)
                {
                    clipper.Clip(alongX: true, 0.5f + xInset, keepGreater: false);
                }

                clipper.Commit();
            }
        }

        return clipper.ToMesh(source.name + "_pillarclip_" + mask);
    }

    private sealed class PolygonClipper
    {
        private readonly struct Vertex : IULS_ClipVertex<Vertex>
        {
            internal readonly Vector3 P;
            internal readonly Vector2 Uv;

            internal Vertex(Vector3 p, Vector2 uv)
            {
                P = p;
                Uv = uv;
            }

            public float Along(bool alongX) => alongX ? P.x : P.z;

            public static Vertex Lerp(in Vertex from, in Vertex to, float t) =>
                new Vertex(Vector3.Lerp(from.P, to.P, t), Vector2.Lerp(from.Uv, to.Uv, t));
        }

        private List<Vertex> polygon = new List<Vertex>(8);
        private List<Vertex> scratch = new List<Vertex>(8);
        private readonly List<Vector3> vertices = new List<Vector3>(32);
        private readonly List<Vector2> uvs = new List<Vector2>(32);
        private readonly List<int> triangles = new List<int>(48);

        internal bool IsEmpty => vertices.Count == 0;

        internal void Add(Vector3 p, Vector2 uv)
        {
            polygon.Add(new Vertex(p, uv));
        }

        internal void Clip(bool alongX, float bound, bool keepGreater)
        {
            ULS_HalfPlaneClip.Clip(polygon, scratch, bound, alongX, keepGreater);
            (polygon, scratch) = (scratch, polygon);
        }

        internal void Commit()
        {
            if (polygon.Count >= 3)
            {
                int first = vertices.Count;
                foreach (Vertex vertex in polygon)
                {
                    vertices.Add(vertex.P);
                    uvs.Add(vertex.Uv);
                }

                ULS_HalfPlaneClip.AppendFanTriangles(triangles, first, polygon.Count);
            }

            polygon.Clear();
        }

        internal Mesh ToMesh(string name)
        {
            Mesh mesh = ULS_EngineMeshWriter.NewMesh(name);
            ULS_EngineMeshWriter.Write(mesh, vertices, triangles, recalculateNormals: true, uv: uvs);
            return mesh;
        }
    }
}
