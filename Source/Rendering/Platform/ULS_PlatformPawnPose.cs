namespace Universal_Lift_Structure;

internal static class ULS_PlatformPawnPose
{
    private delegate Vector3 GetBodyPosCall(PawnRenderer renderer, Vector3 drawLoc, PawnPosture posture,
        out bool showBody);

    private static readonly Func<PawnRenderer, PawnRenderFlags> DefaultRenderFlagsNow =
        ULS_VisualBinding.Delegate<Func<PawnRenderer, PawnRenderFlags>>(
            AccessTools.PropertyGetter(typeof(PawnRenderer), "DefaultRenderFlagsNow"),
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnPose_RenderFlagsMissing",
                ULS_LogLocate.VanillaMember("PawnRenderer.DefaultRenderFlagsNow")));

    private static readonly GetBodyPosCall GetBodyPos =
        ULS_VisualBinding.Delegate<GetBodyPosCall>(
            AccessTools.Method(typeof(PawnRenderer), "GetBodyPos"),
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnPose_BodyPosMissing",
                ULS_LogLocate.VanillaMember("PawnRenderer.GetBodyPos")));

    private static readonly Action<PawnRenderer, Vector3> DrawShadowInternal =
        ULS_VisualBinding.Delegate<Action<PawnRenderer, Vector3>>(
            AccessTools.Method(typeof(PawnRenderer), "DrawShadowInternal"),
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnPose_ShadowMissing",
                ULS_LogLocate.VanillaMember("PawnRenderer.DrawShadowInternal")));

    private static readonly AccessTools.FieldRef<PawnRenderTree, List<PawnGraphicDrawRequest>> DrawRequests =
        ULS_VisualBinding.FieldRef<PawnRenderTree, List<PawnGraphicDrawRequest>>("drawRequests",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnPose_DrawRequestsMissing",
                ULS_LogLocate.VanillaMember("PawnRenderTree.drawRequests")));

    [ThreadStatic]
    private static bool capturingRest;

    internal static bool CapturingRest => capturingRest;

    internal static bool TryRestBodyPos(Thing thing, Pawn pawn, out Vector3 bodyPos)
    {
        bodyPos = default;
        if (GetBodyPos == null)
        {
            return false;
        }

        Vector3 drawLoc = thing is Corpse corpse
            ? corpse.DrawPos.WithYOffset(pawn.Drawer.SeededYOffset)
            : pawn.DrawPos;
        capturingRest = true;
        try
        {
            bodyPos = GetBodyPos(pawn.Drawer.renderer, drawLoc, pawn.GetPosture(), out _);
        }
        finally
        {
            capturingRest = false;
        }

        return true;
    }

    private static PawnRenderFlags DefaultFlags(PawnRenderer renderer) =>
        DefaultRenderFlagsNow?.Invoke(renderer) ?? PawnRenderFlags.None;

    private readonly struct Pose
    {
        internal readonly PawnPosture posture;
        internal readonly Rot4 facing;
        internal readonly float bodyAngle;
        internal readonly Vector3 bodyOffset;
        internal readonly bool weapon;
        internal readonly bool crawling;

        internal Pose(PawnPosture posture, Rot4 facing, float bodyAngle, Vector3 bodyOffset, bool weapon,
            bool crawling)
        {
            this.posture = posture;
            this.facing = facing;
            this.bodyAngle = bodyAngle;
            this.bodyOffset = bodyOffset;
            this.weapon = weapon;
            this.crawling = crawling;
        }
    }

    internal static void Capture(ULS_LoweredRecord record, Thing thing)
    {
        Pawn pawn = thing as Pawn ?? (thing as Corpse)?.InnerPawn;
        if (pawn == null || !thing.Spawned || ULS_LoweredThingWorker.For(pawn).SelfDrawn || GetBodyPos == null)
        {
            return;
        }

        PawnRenderer renderer = pawn.Drawer.renderer;
        PawnRenderFlags flags = DefaultFlags(renderer) | PawnRenderFlags.Clothes | PawnRenderFlags.Headgear;
        PawnPosture posture = pawn.GetPosture();
        TryRestBodyPos(thing, pawn, out Vector3 bodyPos);
        Vector3 center = thing.Position.ToVector3Shifted();
        record.drawPoseCaptured = true;
        record.drawPosture = posture;
        record.drawFacing = posture == PawnPosture.Standing || pawn.Crawling ? pawn.Rotation : renderer.LayingFacing();
        record.drawBodyAngle = posture == PawnPosture.Standing ? 0f : renderer.BodyAngle(flags);
        record.drawBodyOffset = new Vector3(bodyPos.x - center.x, bodyPos.y, bodyPos.z - center.z);
        record.drawWeapon = !pawn.Dead && WeaponShownOpenly(pawn);
        record.drawCrawling = pawn.Crawling;
        ULS_DrawCompatHooks.LoweredPoseCaptured?.Invoke(pawn);
    }

    private static bool WeaponShownOpenly(Pawn pawn)
    {
        return pawn.equipment?.Primary != null && pawn.CurJob is { def.neverShowWeapon: false } &&
               PawnRenderUtility.CarryWeaponOpenly(pawn);
    }

    private static Pose PoseOf(ULS_LoweredRecord record, Thing thing, Pawn pawn, PawnRenderFlags flags)
    {
        if (record is { drawPoseCaptured: true })
        {
            return new Pose(record.drawPosture, record.drawFacing, record.drawBodyAngle, record.drawBodyOffset,
                record.drawWeapon, record.drawCrawling);
        }

        if (thing is Corpse)
        {
            PawnRenderer renderer = pawn.Drawer.renderer;
            return new Pose(PawnPosture.LayingOnGroundNormal, renderer.LayingFacing(), renderer.BodyAngle(flags),
                new Vector3(0f, thing.def.Altitude + pawn.Drawer.SeededYOffset, 0f), weapon: false,
                crawling: false);
        }

        return new Pose(PawnPosture.Standing, record?.rotation ?? Rot4.South, 0f,
            new Vector3(0f, pawn.def.Altitude, 0f), weapon: record is { drafted: true }, crawling: false);
    }

    internal static Vector3 StrikeLunge(Thing thing, Pawn pawn, ULS_LoweredRecord record, IntVec3 cell)
    {
        float magnitude = ULS_LoweredBreakout.StrikeLungeMagnitude(thing, cell);
        if (magnitude <= 0f)
        {
            return Vector3.zero;
        }

        Pose pose = PoseOf(record, thing, pawn, PawnRenderFlags.None);
        if (pose.posture == PawnPosture.Standing)
        {
            IntVec3 facing = pose.facing.FacingCell;
            return new Vector3(facing.x * magnitude, 0f, facing.z * magnitude);
        }

        float offsetX = pose.bodyOffset.x;
        float offsetZ = pose.bodyOffset.z;
        if (offsetX == 0f && offsetZ == 0f)
        {
            return new Vector3(0f, 0f, magnitude);
        }

        float length = MathF.Sqrt(offsetX * offsetX + offsetZ * offsetZ);
        return new Vector3(-offsetX / length * magnitude, 0f, -offsetZ / length * magnitude);
    }

    internal static void Draw(in ULS_PlatformPawnDraw.LoweredDraw lowered)
    {
        Pawn pawn = lowered.pawn;
        if (pawn.IsHiddenFromPlayer() || !ULS_PlatformPawnDraw.TryGet(pawn, out ULS_PlatformPawnDraw.Entry entry))
        {
            return;
        }

        ULS_LoweredThingWorker worker = ULS_LoweredThingWorker.For(pawn);
        if (worker.SelfDrawn)
        {
            worker.DrawLowered(pawn, lowered.footprint, LoweredRotation(lowered));
            return;
        }

        PawnDrawParms parms = BuildParms(lowered, entry.sink, out Vector3 restPos, out bool weapon, entry.Offset);
        PawnRenderer renderer = pawn.Drawer.renderer;
        renderer.EnsureGraphicsInitialized();
        ULS_PlatformPawnDraw.ScopeToken scope = ULS_PlatformPawnDraw.Push(pawn, noClip: false);
        try
        {
            renderer.renderTree.ParallelPreDraw(parms);
            renderer.renderTree.Draw(parms);
            if (weapon && pawn.equipment?.Primary is { } primary)
            {
                DrawWeapon(pawn, primary, parms);
            }

            ULS_PlatformShieldDraw.Draw(pawn, lowered.record, restPos);
        }
        finally
        {
            ULS_PlatformPawnDraw.Pop(scope);
        }

        if (parms.posture == PawnPosture.Standing && !parms.flags.FlagSet(PawnRenderFlags.Invisible))
        {
            DrawShadowInternal?.Invoke(renderer, restPos);
        }
    }

    private static void DrawWeapon(Pawn pawn, ThingWithComps weapon, in PawnDrawParms parms)
    {
        Vector3 weaponPos = parms.matrix.Position().WithYOffset(
            PawnRenderUtility.AltitudeForLayer(parms.facing == Rot4.North ? -10f : 90f));
        PawnRenderUtility.DrawCarriedWeapon(weapon, weaponPos, parms.facing,
            pawn.ageTracker.CurLifeStage.equipmentDrawDistanceFactor);
    }

    internal static void CollectGhostParts(Thing thing, ULS_LoweredRecord record, IntVec3 cell,
        List<(Mesh mesh, Matrix4x4 matrix, Material material)> into)
    {
        Pawn pawn = thing as Pawn ?? (thing as Corpse)?.InnerPawn;
        if (pawn == null || DrawRequests == null)
        {
            return;
        }

        PawnRenderer renderer = pawn.Drawer.renderer;
        renderer.EnsureGraphicsInitialized();
        PawnDrawParms parms = BuildParms(
            new ULS_PlatformPawnDraw.LoweredDraw(thing, pawn, record, cell, CellRect.SingleCell(cell)), 0f, out _,
            out bool weapon);
        renderer.renderTree.ParallelPreDraw(parms);
        foreach (PawnGraphicDrawRequest request in DrawRequests(renderer.renderTree))
        {
            if (request.mesh != null && request.material != null)
            {
                into.Add((request.mesh, request.preDrawnComputedMatrix, request.material));
            }
        }

        if (weapon && pawn.equipment?.Primary is { } primary)
        {
            using var capture = new ULS_DrawCapture.Scope(into);
            DrawWeapon(pawn, primary, parms);
        }

        into.Sort(static (a, b) => a.matrix.m13.CompareTo(b.matrix.m13));
    }

    internal static Rot4 LoweredRotation(in ULS_PlatformPawnDraw.LoweredDraw lowered)
    {
        return lowered.record?.rotation ?? lowered.pawn.Rotation;
    }

    internal static PawnDrawParms BuildParms(in ULS_PlatformPawnDraw.LoweredDraw lowered, float sink, out Vector3 restPos,
        out bool weapon, Vector3 offset = default)
    {
        Pawn pawn = lowered.pawn;
        PawnRenderer renderer = pawn.Drawer.renderer;
        PawnRenderFlags flags = DefaultFlags(renderer) | PawnRenderFlags.Clothes | PawnRenderFlags.Headgear |
                                PawnRenderFlags.NeverAimWeapon;
        Pose pose = PoseOf(lowered.record, lowered.thing, pawn, flags);
        Vector3 center = lowered.cell.ToVector3Shifted();
        restPos = new Vector3(center.x + pose.bodyOffset.x + lowered.lunge.x, pose.bodyOffset.y,
            center.z + pose.bodyOffset.z + lowered.lunge.z);
        weapon = pose.weapon;
        Vector3 bodyPos = restPos + offset;
        bodyPos.z -= sink;
        return new PawnDrawParms
        {
            pawn = pawn,
            matrix = Matrix4x4.TRS(bodyPos + pawn.ageTracker.CurLifeStage.bodyDrawOffset,
                Quaternion.AngleAxis(pose.bodyAngle, Vector3.up), Vector3.one),
            facing = pose.facing,
            rotDrawMode = renderer.CurRotDrawMode,
            posture = pose.posture,
            flags = flags,
            tint = renderer.flasher.CurColor.ToTransparent(InvisibilityUtility.GetAlpha(pawn)),
            bed = lowered.record?.bed,
            coveredInFoam = renderer.FirefoamOverlays.coveredInFoam,
            dead = pawn.Dead,
            crawling = pose.crawling,
            statueColor = renderer.StatueColor
        };
    }
}
