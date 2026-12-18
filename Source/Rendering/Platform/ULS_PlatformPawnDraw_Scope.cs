namespace Universal_Lift_Structure;

internal static partial class ULS_PlatformPawnDraw
{
    private readonly struct Scope
    {
        internal readonly Thing thing;
        internal readonly Entry entry;
        internal readonly bool active;
        internal readonly bool sinkInPlace;
        internal readonly bool sinkAlways;
        internal readonly bool noMeasure;

        internal Scope(Thing thing, in Entry entry, bool active, bool sinkInPlace, bool sinkAlways = false,
            bool noMeasure = false)
        {
            this.thing = thing;
            this.entry = entry;
            this.active = active;
            this.sinkInPlace = sinkInPlace;
            this.sinkAlways = sinkAlways;
            this.noMeasure = noMeasure;
        }
    }

    private static readonly List<Scope> scopes = new List<Scope>();

    private static readonly List<Mesh>[] borrowedByFrame = { new List<Mesh>(), new List<Mesh>() };
    private static readonly List<Mesh> freeMeshes = new List<Mesh>();
    private static int borrowFrame;

    internal readonly struct ScopeToken : IDisposable
    {
        internal readonly int depth;
        internal readonly Thing thing;

        internal ScopeToken(int depth, Thing thing)
        {
            this.depth = depth;
            this.thing = thing;
        }

        internal bool Pushed => depth > 0;

        public void Dispose() => Pop(this);
    }

    internal static ScopeToken Push(Pawn pawn, bool noClip, bool noMeasure = false)
    {
        bool inherited = noMeasure || scopes.Count > 0 && scopes[scopes.Count - 1].noMeasure;
        if (!noClip && TryGet(pawn, out Entry entry))
        {
            scopes.Add(new Scope(pawn, entry, active: true, sinkInPlace: false, noMeasure: inherited));
            return new ScopeToken(scopes.Count, pawn);
        }

        if (noClip || scopes.Count == 0)
        {
            scopes.Add(new Scope(pawn, default, active: false, sinkInPlace: false, noMeasure: inherited));
            return new ScopeToken(scopes.Count, pawn);
        }

        Scope outer = scopes[scopes.Count - 1];
        scopes.Add(new Scope(pawn, outer.entry, outer.active, sinkInPlace: true, noMeasure: inherited));
        return new ScopeToken(scopes.Count, pawn);
    }

    internal static ScopeToken PushContent(Thing thing, in Entry entry)
    {
        scopes.Add(new Scope(thing, entry, active: true, sinkInPlace: false, sinkAlways: true));
        return new ScopeToken(scopes.Count, thing);
    }

    internal static ScopeToken PushPlaced(Thing thing, in Entry entry)
    {
        scopes.Add(new Scope(thing, entry, active: true, sinkInPlace: true));
        return new ScopeToken(scopes.Count, thing);
    }

    internal static void Pop(in ScopeToken token)
    {
        if (!token.Pushed)
        {
            return;
        }

        if (pending.depth >= token.depth)
        {
            ClearSubmission();
        }

        if (scopes.Count != token.depth)
        {
            ULS_LogText.ReportOnce("ULS_Log_Warning_Visual_PlatformPawnDraw_ScopeMismatch",
                token.thing?.thingIDNumber ?? 0, token.thing, token.depth, scopes.Count);
        }

        if (scopes.Count >= token.depth)
        {
            scopes.RemoveRange(token.depth - 1, scopes.Count - token.depth + 1);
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
        float ownTotal = ULS_GroupSinkSources.PawnSinkEnvelope(pawn, out _) * (1f - ULS_LiftClipRenderer.LoweredLevel);
        float exposed01 = ownTotal > 0f ? Math.Clamp(1f - sink / ownTotal, 0f, 1f) : 0f;
        ULS_GroupDrawContext context = ULS_GroupDrawContext.For(map, run);
        ULS_LiftClipRenderer.DrawPlatformPawnShadow(map, shadowInfo, loc, 1f - exposed01, sink,
            scope.entry.Displacement, ULS_ShaftBounds.FromContext(context), context.motion.shaftClip);
        return true;
    }

    private struct Submission
    {
        internal int depth;
        internal int nested;
        internal ULS_LiftClipLines lines;
        internal bool sunCast;
        internal bool used;
    }

    private static Submission pending;

    internal static bool HasClip => pending.depth != 0;

    internal static void EndSubmission()
    {
        if (!HasClip)
        {
            return;
        }

        if (pending.nested > 0)
        {
            pending.nested--;
            return;
        }

        ClearSubmission();
    }

    private static void ClearSubmission()
    {
        Submission last = pending;
        pending = default;
        if (!last.used)
        {
            Thing thing = scopes[last.depth - 1].thing;
            ULS_LogText.ReportOnce("ULS_Log_Error_Visual_PlatformPawnDraw_UnusedClip", thing?.thingIDNumber ?? 0, thing);
        }
    }

    internal static bool SubmitClipped(ref Mesh mesh, ref Matrix4x4 matrix, Material material, int layer,
        int submeshIndex, MaterialPropertyBlock properties, int renderQueue)
    {
        pending.used = true;
        if (mesh == null || material == null)
        {
            return true;
        }

        Material copy = ULS_InstancedShaders.ClipMaterial(material, ULS_InstancedShaders.Fetch.Single);
        if (copy == null)
        {
            ClipMesh(ref mesh, ref matrix, pending.lines, pending.sunCast);
            return true;
        }

        ULS_MeshDraw.DrawSubmitted(mesh, matrix, copy, layer, submeshIndex, properties, renderQueue,
            new ULS_ClipBuffer(pending.lines));
        return false;
    }

    internal static void DrawBubble(Mesh mesh, Matrix4x4 matrix, Material material)
    {
        RewriteCore(ref mesh, ref matrix, material, true, false, out ULS_LiftClipLines? clip, direct: true);
        if (clip is { } lines)
        {
            Material copy = ULS_InstancedShaders.ClipMaterial(material, ULS_InstancedShaders.Fetch.Single);
            if (copy != null)
            {
                ULS_MeshDraw.Draw(mesh, matrix, copy, new ULS_ClipBuffer(lines));
                return;
            }

            ClipMesh(ref mesh, ref matrix, lines, false);
        }

        ULS_MeshDraw.Draw(mesh, matrix, material, ULS_ClipBuffer.None);
    }

    internal static void Rewrite(ref Mesh mesh, ref Matrix4x4 matrix, Material material, bool applySink)
    {
        RewriteCore(ref mesh, ref matrix, material, applySink, bakeSunCast: false, out _);
    }

    internal static void RewriteViaGenDraw(ref Mesh mesh, ref Matrix4x4 matrix, Material material, bool drawNow)
    {
        RewriteCore(ref mesh, ref matrix, material, false, false, out ULS_LiftClipLines? clip, direct: drawNow);
        if (drawNow && clip is { } lines)
        {
            ClipMesh(ref mesh, ref matrix, lines, false);
        }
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
        if (!RewriteCore(ref mesh, ref matrix, material, applySink, bakeSunCast, out _, unredirected))
        {
            return;
        }

        position = new Vector3(matrix.m03, matrix.m13, matrix.m23);
    }

    private static bool RewriteCore(ref Mesh mesh, ref Matrix4x4 matrix, Material material, bool applySink,
        bool bakeSunCast, out ULS_LiftClipLines? clip, bool unredirected = false, bool direct = false)
    {
        clip = null;
        if (HasClip && !direct)
        {
            pending.nested++;
            return false;
        }
        if (mesh == null || scopes.Count == 0 || ULS_DrawCapture.Active)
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

        if (shifted || view != Vector3.zero)
        {
            matrix.m03 += offset.x + view.x;
            matrix.m13 += offset.y + view.y;
            matrix.m23 += offset.z - sink + view.z;
        }

        if (!entry.clip)
        {
            return shifted || view != Vector3.zero;
        }

        Vector3 shift = entry.Displacement + view;
        ULS_LiftClipLines lines = new(entry.lines.south + shift.z, entry.lines.west + shift.x,
            entry.lines.east + shift.x, entry.lines.bandTop + shift.z);
        if (!bakeSunCast)
        {
            Bounds placed = WorldBounds(mesh.bounds, matrix);
            if (!NeedsClip(placed, lines))
            {
                return shifted || view != Vector3.zero;
            }

            if (IsDiscarded(placed, lines))
            {
                ClipMesh(ref mesh, ref matrix, lines, false, empty: true);
                return true;
            }
        }

        clip = lines;
        if (!direct)
        {
            pending = new Submission { depth = scopes.Count, lines = lines, sunCast = bakeSunCast };
        }

        return true;
    }

    private static void ClipMesh(ref Mesh mesh, ref Matrix4x4 matrix, ULS_LiftClipLines world, bool bakeSunCast,
        bool empty = false)
    {
        if (empty)
        {
            mesh = EmptyMesh();
            return;
        }

        Vector3 origin = new Vector3(matrix.m03, matrix.m13, matrix.m23);
        Matrix4x4 local = matrix;
        local.m03 = 0f;
        local.m13 = 0f;
        local.m23 = 0f;
        ULS_LiftClipLines lines = new(world.south - origin.z, world.west - origin.x,
            world.east - origin.x, world.bandTop - origin.z);
        Mesh target = BorrowMesh();
        ULS_LiftMeshKernel.BuildInto(target, new ULS_LiftPart(mesh, local, null, 0, 0f, "uls_platform_pawn_clip"),
            0f, lines, bakeSunCast ? ULS_LiftClipRenderer.CurrentShadowCastVector() : null);
        mesh = target;
        matrix = Matrix4x4.Translate(origin);
    }

    private static void MeasureSouth(Mesh mesh, in Matrix4x4 matrix, Material material, float sinkHere,
        float entrySink)
    {
        Pawn owner = null;
        for (int i = scopes.Count - 1; i >= 0; i--)
        {
            Scope scope = scopes[i];
            if (scope.noMeasure)
            {
                return;
            }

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

        if (owner == null || ULS_LiftMeshKernel.IsFullyTransparent(material))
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
        return !ULS_WellClip.Inside(bounds, lines);
    }

    private static bool IsDiscarded(in Bounds bounds, in ULS_LiftClipLines lines)
    {
        return ULS_WellClip.Outside(bounds, lines);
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
        return mesh;
    }
}
