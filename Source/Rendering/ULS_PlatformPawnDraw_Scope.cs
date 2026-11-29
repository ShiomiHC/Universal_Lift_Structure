namespace Universal_Lift_Structure;

internal static partial class ULS_PlatformPawnDraw
{
    internal enum Disposition
    {
        Kept,
        Discarded,
        Clipped
    }

    internal readonly struct Submission
    {
        internal readonly Bounds before;
        internal readonly Bounds after;
        internal readonly Disposition disposition;
        internal readonly bool sunk;
        internal readonly bool viaGenDraw;
        internal readonly Matrix4x4 matrix;

        internal Submission(in Bounds before, in Bounds after, Disposition disposition, bool sunk, bool viaGenDraw,
            in Matrix4x4 matrix)
        {
            this.before = before;
            this.after = after;
            this.disposition = disposition;
            this.sunk = sunk;
            this.viaGenDraw = viaGenDraw;
            this.matrix = matrix;
        }
    }

    private readonly struct Scope
    {
        internal readonly Thing thing;
        internal readonly Entry entry;
        internal readonly bool active;
        internal readonly bool sinkInPlace;
        internal readonly bool sinkAlways;

        internal Scope(Thing thing, in Entry entry, bool active, bool sinkInPlace, bool sinkAlways = false)
        {
            this.thing = thing;
            this.entry = entry;
            this.active = active;
            this.sinkInPlace = sinkInPlace;
            this.sinkAlways = sinkAlways;
        }
    }

    private static readonly List<Scope> scopes = new List<Scope>();

    private static readonly List<Mesh>[] borrowedByFrame = { new List<Mesh>(), new List<Mesh>() };
    private static readonly List<Mesh> freeMeshes = new List<Mesh>();
    private static int borrowFrame;

    internal static bool ProbeEnabled;

    private static readonly Dictionary<Thing, List<Submission>> probeRecords =
        new Dictionary<Thing, List<Submission>>();

    internal static void Push(Pawn pawn, bool noClip)
    {
        if (!noClip && TryGet(pawn, out Entry entry))
        {
            scopes.Add(new Scope(pawn, entry, active: true, sinkInPlace: false));
            return;
        }

        if (noClip || scopes.Count == 0)
        {
            scopes.Add(new Scope(pawn, default, active: false, sinkInPlace: false));
            return;
        }

        Scope outer = scopes[scopes.Count - 1];
        scopes.Add(new Scope(pawn, outer.entry, outer.active, sinkInPlace: true));
    }

    internal static void PushContent(Thing thing, in Entry entry)
    {
        scopes.Add(new Scope(thing, entry, active: true, sinkInPlace: false, sinkAlways: true));
    }

    internal static void PushPlaced(Thing thing, in Entry entry)
    {
        scopes.Add(new Scope(thing, entry, active: true, sinkInPlace: true));
    }

    internal static void Pop()
    {
        if (scopes.Count > 0)
        {
            scopes.RemoveAt(scopes.Count - 1);
        }
    }

    internal static bool WouldRewrite(bool applySink)
    {
        if (scopes.Count == 0)
        {
            return false;
        }

        Scope scope = scopes[scopes.Count - 1];
        if (!scope.active)
        {
            return false;
        }

        bool displace = (applySink || scope.sinkAlways) && !scope.sinkInPlace;
        return scope.entry.clip || displace && scope.entry.Displaces;
    }

    internal static bool TryDrawContactShadow(Thing thing, ShadowData shadowInfo, Vector3 loc)
    {
        if (shadowInfo == null || thing is not Pawn pawn || scopes.Count == 0)
        {
            return false;
        }

        Scope scope = scopes[scopes.Count - 1];
        if (!scope.active || scope.sinkInPlace || scope.sinkAlways || !scope.entry.clip ||
            !ReferenceEquals(scope.thing, thing))
        {
            return false;
        }

        IntVec3 locCell = loc.ToIntVec3();
        if (!cellRuns.TryGetValue(locCell, out ULS_GroupLiftRun run))
        {
            return false;
        }

        Map map = pawn.MapHeld;
        if (locCell.InBounds(map) && map.roofGrid.Roofed(locCell))
        {
            return true;
        }

        float sink = scope.entry.sink;
        float ownTotal = ULS_GroupSinkSources.PawnSinkEnvelope(pawn) * (1f - ULS_LiftClipRenderer.LoweredLevel);
        float exposed01 = ownTotal > 0f ? Math.Clamp(1f - sink / ownTotal, 0f, 1f) : 0f;
        ULS_GroupDrawContext context = ULS_GroupDrawContext.For(map, run);
        ULS_LiftClipRenderer.LiftingShadowPieces pieces = ULS_LiftClipRenderer.DrawPlatformPawnShadow(map, shadowInfo,
            loc, 1f - exposed01, sink, scope.entry.Displacement, ULS_ShaftBounds.FromContext(context),
            context.motion.shaftClip);
        if (ProbeEnabled)
        {
            probeContactShadows[thing] = new ContactShadowProbe(pieces, new Vector3(loc.x, 0f, loc.z),
                scope.entry.Displacement, 1f - exposed01);
        }

        return true;
    }

    internal readonly record struct ContactShadowProbe(ULS_LiftClipRenderer.LiftingShadowPieces pieces, Vector3 origin,
        Vector3 displacement, float openness01);

    private static readonly Dictionary<Thing, ContactShadowProbe> probeContactShadows =
        new Dictionary<Thing, ContactShadowProbe>();

    internal static bool ProbeContactShadow(Thing thing, out ContactShadowProbe probe)
    {
        probe = default;
        return thing != null && probeContactShadows.TryGetValue(thing, out probe);
    }

    internal static void Rewrite(ref Mesh mesh, ref Matrix4x4 matrix, Material material, bool applySink)
    {
        RewriteCore(ref mesh, ref matrix, material, applySink, viaGenDraw: false, bakeSunCast: false, out _);
    }

    internal static void RewriteViaGenDraw(ref Mesh mesh, ref Matrix4x4 matrix, Material material)
    {
        RewriteCore(ref mesh, ref matrix, material, applySink: false, viaGenDraw: true, bakeSunCast: false, out _);
    }

    internal static void RewritePlacement(ref Mesh mesh, ref Vector3 position, ref Quaternion rotation,
        Material material, bool applySink)
    {
        RewritePlacementCore(ref mesh, ref position, ref rotation, material, applySink, bakeSunCast: true);
    }

    internal static void RewritePlacementUnbaked(ref Mesh mesh, ref Vector3 position, ref Quaternion rotation,
        Material material, bool applySink)
    {
        RewritePlacementCore(ref mesh, ref position, ref rotation, material, applySink, bakeSunCast: false);
    }

    internal static void RewritePlacementUnredirected(ref Mesh mesh, ref Vector3 position, ref Quaternion rotation,
        Material material, bool applySink)
    {
        RewritePlacementCore(ref mesh, ref position, ref rotation, material, applySink, bakeSunCast: false,
            unredirected: true);
    }

    private static void RewritePlacementCore(ref Mesh mesh, ref Vector3 position, ref Quaternion rotation,
        Material material, bool applySink, bool bakeSunCast, bool unredirected = false)
    {
        if (scopes.Count == 0)
        {
            return;
        }

        Matrix4x4 matrix = Matrix4x4.TRS(position, rotation, Vector3.one);
        if (!RewriteCore(ref mesh, ref matrix, material, applySink, viaGenDraw: false, bakeSunCast,
                out bool rebaked, unredirected))
        {
            return;
        }

        position = new Vector3(matrix.m03, matrix.m13, matrix.m23);
        if (rebaked)
        {
            rotation = Quaternion.identity;
        }
    }

    private static bool RewriteCore(ref Mesh mesh, ref Matrix4x4 matrix, Material material, bool applySink,
        bool viaGenDraw, bool bakeSunCast, out bool rebaked, bool unredirected = false)
    {
        rebaked = false;
        if (mesh == null || scopes.Count == 0)
        {
            return false;
        }

        Scope scope = scopes[scopes.Count - 1];
        if (!scope.active)
        {
            return false;
        }

        Entry entry = scope.entry;
        bool displace = (applySink || scope.sinkAlways) && !scope.sinkInPlace;
        float sink = displace ? entry.sink : 0f;
        Vector3 offset = displace ? entry.Displacement : Vector3.zero;
        bool shifted = sink != 0f || offset != Vector3.zero;
        Vector3 view = unredirected && ULS_DrawCompatHooks.UnredirectedDrawOffset is { } viewOffset
            ? viewOffset()
            : Vector3.zero;
        if (!bakeSunCast && material != null)
        {
            MeasureSouth(mesh, matrix, material, sink, entry.sink);
        }

        Bounds before = WorldBounds(mesh.bounds, matrix);
        Bounds placed = before;
        placed.center -= new Vector3(0f, 0f, sink);
        if (!entry.clip || !bakeSunCast && !NeedsClip(placed, entry.lines))
        {
            if (shifted || view != Vector3.zero)
            {
                matrix.m03 += offset.x + view.x;
                matrix.m13 += offset.y + view.y;
                matrix.m23 += offset.z - sink + view.z;
            }

            Record(scope, before, mesh, Disposition.Kept, shifted, viaGenDraw, matrix);
            return shifted || view != Vector3.zero;
        }

        if (!bakeSunCast && IsDiscarded(placed, entry.lines))
        {
            mesh = EmptyMesh();
            rebaked = true;
            Record(scope, before, null, Disposition.Discarded, false, viaGenDraw, matrix);
            return true;
        }

        Vector3 origin = new Vector3(matrix.m03, matrix.m13, matrix.m23);
        Matrix4x4 local = matrix;
        local.m03 = 0f;
        local.m13 = 0f;
        local.m23 = 0f;
        ULS_LiftClipLines lines = new ULS_LiftClipLines(entry.lines.south - origin.z,
            entry.lines.west - origin.x, entry.lines.east - origin.x, entry.lines.bandTop - origin.z);
        Mesh target = BorrowMesh();
        ULS_LiftMeshKernel.BuildInto(target, new ULS_LiftPart(mesh, local, null, 0, 0f, "uls_platform_pawn_clip"),
            sink, lines, bakeSunCast ? ULS_LiftClipRenderer.CurrentShadowCastVector() : null);
        ULS_MeshDraw.MarkSubmitted(target);
        if (target.EngineMesh.VertexCount == 0)
        {
            mesh = target;
            rebaked = true;
            Record(scope, before, null, Disposition.Discarded, shifted, viaGenDraw, matrix);
            return true;
        }

        mesh = target;
        matrix = Matrix4x4.TRS(origin + offset + view, Quaternion.identity, Vector3.one);
        rebaked = true;
        Record(scope, before, mesh, Disposition.Clipped, shifted, viaGenDraw, matrix);
        return true;
    }

    private static void MeasureSouth(Mesh mesh, in Matrix4x4 matrix, Material material, float sinkHere,
        float entrySink)
    {
        Pawn owner = null;
        for (int i = scopes.Count - 1; i >= 0; i--)
        {
            Scope scope = scopes[i];
            if (!scope.active || scope.sinkAlways)
            {
                return;
            }

            if (scope.thing is Pawn pawn && bodyZByPawn.ContainsKey(pawn))
            {
                owner = pawn;
                break;
            }
        }

        if (owner == null)
        {
            return;
        }

        Matrix4x4 placed = matrix;
        placed.m23 -= sinkHere;
        ULS_LiftMeshKernel.MeasureOpaqueRect(new ULS_LiftPart(mesh, placed, material, 0, 0f, "uls_platform_pawn_south"),
            out Rect rect);
        float below = bodyZByPawn[owner] - (rect.yMin + entrySink);
        if (!southBelowFrame.TryGetValue(owner, out float current) || below > current)
        {
            southBelowFrame[owner] = below;
        }
    }

    private static bool NeedsClip(in Bounds bounds, in ULS_LiftClipLines lines)
    {
        return !(bounds.min.z >= lines.south &&
                 (bounds.min.z >= lines.bandTop || bounds.min.x >= lines.west && bounds.max.x <= lines.east));
    }

    private static bool IsDiscarded(in Bounds bounds, in ULS_LiftClipLines lines)
    {
        return bounds.max.z < lines.south ||
               bounds.max.z < lines.bandTop && (bounds.max.x < lines.west || bounds.min.x > lines.east);
    }

    private static Bounds WorldBounds(Bounds local, in Matrix4x4 matrix)
    {
        Vector3 min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = new Vector3((corner & 1) == 0 ? local.min.x : local.max.x,
                (corner & 2) == 0 ? local.min.y : local.max.y,
                (corner & 4) == 0 ? local.min.z : local.max.z);
            Vector3 world = matrix.MultiplyPoint3x4(point);
            min = Vector3.Min(min, world);
            max = Vector3.Max(max, world);
        }

        return new Bounds((min + max) * 0.5f, max - min);
    }

    private static void Record(in Scope scope, in Bounds before, Mesh submitted, Disposition disposition, bool sunk,
        bool viaGenDraw, in Matrix4x4 matrix)
    {
        if (!ProbeEnabled)
        {
            return;
        }

        Bounds after = submitted != null ? WorldBounds(submitted.bounds, matrix) : default;

        if (!probeRecords.TryGetValue(scope.thing, out List<Submission> list))
        {
            list = new List<Submission>();
            probeRecords.Add(scope.thing, list);
        }

        list.Add(new Submission(before, after, disposition, sunk, viaGenDraw, matrix));
    }

    internal static void ResetProbe()
    {
        probeRecords.Clear();
        probeContactShadows.Clear();
    }

    internal static IReadOnlyList<Submission> ProbeSubmissions(Thing thing)
    {
        return thing != null && probeRecords.TryGetValue(thing, out List<Submission> list) ? list : null;
    }

    private static void ReturnBorrowedTwoFramesAgo()
    {
        borrowFrame ^= 1;
        List<Mesh> returning = borrowedByFrame[borrowFrame];
        for (int i = 0; i < returning.Count; i++)
        {
            freeMeshes.Add(returning[i]);
        }

        returning.Clear();
    }

    private static Mesh BorrowMesh()
    {
        Mesh mesh;
        if (freeMeshes.Count > 0)
        {
            mesh = freeMeshes[freeMeshes.Count - 1];
            freeMeshes.RemoveAt(freeMeshes.Count - 1);
        }
        else
        {
            mesh = ULS_EngineMeshWriter.NewMesh("uls_platform_pawn_clip");
        }

        borrowedByFrame[borrowFrame].Add(mesh);
        return mesh;
    }

    private static Mesh EmptyMesh()
    {
        Mesh mesh = BorrowMesh();
        ULS_EngineMeshWriter.WriteEmpty(mesh);
        ULS_MeshDraw.MarkSubmitted(mesh);
        return mesh;
    }
}
