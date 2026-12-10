namespace Universal_Lift_Structure;

[StaticConstructorOnStartup]
internal static partial class ULS_LiftSunShadowDraw
{
    private const int KindInside = 0;
    private const int KindOutside = 1;
    private const int KindStrip = 2;
    private const int KindShaftWall = 3;
    private const int KindNeighbor = 4;

    private const float NoNeighbor = -2f;
    private const float StaticNeighbor = -1f;

    private readonly record struct Key(ULS_GroupLiftRun run, int epoch, int version, int castBand, int castSigns,
        ULS_LiftShadowParts parts);

    private static readonly ULS_FrameFragmentCache<Key> fragments = new ULS_FrameFragmentCache<Key>();

    private readonly record struct BaseKey(ULS_GroupLiftRun run, int epoch, int version, int castSigns,
        ULS_LiftShadowParts parts);

    private static readonly ULS_FrameFragmentCache<BaseKey> baseFragments = new ULS_FrameFragmentCache<BaseKey>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> verts = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<int> tris = new List<int>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector2> uvs = new List<Vector2>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> uv2s = new List<Vector3>();

    internal static bool IsEmpty => fragments.IsEmpty && baseFragments.IsEmpty && allocatedBlocks == 0 && frameRuns.Count == 0;

    internal static void ClearCache()
    {
        fragments.Clear();
        baseFragments.Clear();
        frameRuns.Clear();
        freeBlocks.Clear();
        pendingFree.Clear();
        slotTop = 0;
        allocatedBlocks = 0;
        slotGeneration++;
        maskHash = 0;
        frame = -1;
    }

    internal static void Draw(ULS_GroupDrawContext context)
    {
        if (!Enabled(context.map) || context.groupComp == null || !DrawableOrReport())
        {
            return;
        }

        ULS_ShadowFragment fragment =
            FragmentFor(context.groupComp, context.run, context.presenter.ShadowParts(context.run));
        MarkFrameRun(context.run.sunShadowState.cells, fragment?.maxSlot ?? -1);
        if (fragment != null)
        {
            ULS_LiftShadowBatch.Add(ULS_LiftShadowBatch.Layer.SunShadow, fragment,
                Matrix4x4.Translate(new Vector3(0f, AltitudeLayer.Shadows.AltitudeFor(), 0f)), Material,
                "uls_lift_sun_shadow");
        }
    }

    internal static bool Enabled(Map map)
    {
        return MatBases.SunShadow.shader.isSupported && ULS_VanillaShadowGates.SunShadowVisible(map) &&
               ULS_DrawCompatHooks.SunShadowMeshReplaced?.Invoke() != true;
    }

    internal static ULS_ShadowFragment FragmentFor(ULS_ControllerGroupMapComponent groupComp, ULS_GroupLiftRun run,
        ULS_LiftShadowParts parts)
    {
        groupComp.RenderView.SettleSunShadowFanout();
        WriteParams(groupComp, run);
        List<ULS_GroupLiftRun> neighbors = groupComp.RenderView.SunShadowNeighborsOf(run);
        for (int i = 0; i < neighbors.Count; i++)
        {
            if (!neighbors[i].settled)
            {
                WriteParams(groupComp, neighbors[i]);
            }
        }

        int castSigns = CastSigns();
        Key key = new Key(run, groupComp.RenderView.LiftSunShadowEpoch, run.sunShadowVersion,
            ULS_LiftClipRenderer.ShadowCastBand(), castSigns, parts);
        if (fragments.TryGet(key, out ULS_ShadowFragment fragment))
        {
            return fragment;
        }

        ULS_ShadowFragment baseFragment = BaseFragmentFor(groupComp, run, parts,
            new BaseKey(run, key.epoch, key.version, castSigns, parts));
        int baseMaxSlot = -1;
        if (baseFragment != null)
        {
            verts.AddRange(baseFragment.verts);
            tris.AddRange(baseFragment.tris);
            uvs.AddRange(baseFragment.uvs);
            uv2s.AddRange(baseFragment.uv2s);
            baseMaxSlot = baseFragment.maxSlot;
        }

        buildMaxSlot = -1;
        BuildNeighbor(groupComp, run, parts);
        buildMaxSlot = Math.Max(buildMaxSlot, baseMaxSlot);
        if (tris.Count == 0)
        {
            fragment = null;
        }
        else
        {
            fragment = fragments.Rent();
            fragment.Fill(verts, tris, uvs, uv2s, buildMaxSlot);
        }

        fragments.Add(key, fragment);
        verts.Clear();
        tris.Clear();
        uvs.Clear();
        uv2s.Clear();
        return fragment;
    }

    private static ULS_ShadowFragment BaseFragmentFor(ULS_ControllerGroupMapComponent groupComp, ULS_GroupLiftRun run,
        ULS_LiftShadowParts parts, in BaseKey key)
    {
        if (baseFragments.TryGet(key, out ULS_ShadowFragment fragment))
        {
            return fragment;
        }

        buildMaxSlot = -1;
        BuildBase(groupComp, run, parts);
        if (tris.Count == 0)
        {
            fragment = null;
        }
        else
        {
            fragment = baseFragments.Rent();
            fragment.Fill(verts, tris, uvs, uv2s, buildMaxSlot);
        }

        baseFragments.Add(key, fragment);
        verts.Clear();
        tris.Clear();
        uvs.Clear();
        uv2s.Clear();
        return fragment;
    }

    private static int CastSigns()
    {
        Vector3 cast = ULS_LiftClipRenderer.QuantizedShadowCast();
        return (cast.x > 0f ? 1 : 0) | (cast.x < 0f ? 2 : 0) | (cast.z > 0f ? 4 : 0) | (cast.z < 0f ? 8 : 0);
    }

    private static void FillCells(ULS_GroupLiftRun run)
    {
        ULS_LiftSunShadowCells cells = run.sunShadowState.cells;
        run.CollectMemberCells(cells.memberCells);
        cells.serial = ++nextCellsSerial;
        cells.filledVersion = run.sunShadowVersion;
    }

    private static void BuildBase(ULS_ControllerGroupMapComponent groupComp, ULS_GroupLiftRun run,
        ULS_LiftShadowParts parts)
    {
        FillCells(run);
        IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> liftCells = groupComp.RenderView.GetSunShadowFootprintIndex();
        if (liftCells == null)
        {
            return;
        }

        Vector3 cast3 = ULS_LiftClipRenderer.QuantizedShadowCast();
        Vector2 cast = new Vector2(cast3.x, cast3.z);
        IReadOnlyList<ULS_LiftFootprintEntry> footprints = groupComp.RenderView.GetInFlightFootprintViewFor(run);
        for (int i = 0; i < footprints.Count; i++)
        {
            ULS_LiftFootprintEntry entry = footprints[i];
            if (!(entry.structure.def.staticSunShadowHeight > 0f))
            {
                continue;
            }

            foreach (IntVec3 cell in entry.footprint)
            {
                if (liftCells.TryGetValue(cell, out ULS_LiftFootprintEntry owner) &&
                    ReferenceEquals(owner.structure, entry.structure))
                {
                    AddCell(groupComp, liftCells, cell, owner, parts, cast, SlotOf(groupComp, run, owner.structure));
                }
            }
        }

        if ((parts & ULS_LiftShadowParts.ShaftWall) == 0 ||
            !groupComp.RenderView.TryGetInFlightShaftFor(run, out ULS_LiftShaftEntry shaft) || shaft.shaft.MemberCells == null)
        {
            return;
        }

        int runSlot = run.sunShadowState.slotStart;
        buildMaxSlot = Math.Max(buildMaxSlot, runSlot);
        AddShaftWall(shaft, cast, runSlot);
    }

    private static void BuildNeighbor(ULS_ControllerGroupMapComponent groupComp, ULS_GroupLiftRun run,
        ULS_LiftShadowParts parts)
    {
        run.sunShadowState.neighborCoveredDrop = -1f;
        if ((parts & ULS_LiftShadowParts.NeighborShift) == 0 || groupComp.RenderView.GetSunShadowFootprintIndex() == null ||
            !groupComp.RenderView.TryGetInFlightShaftFor(run, out ULS_LiftShaftEntry shaft) || shaft.shaft.MemberCells == null)
        {
            return;
        }

        int runSlot = run.sunShadowState.slotStart;
        buildMaxSlot = Math.Max(buildMaxSlot, runSlot);
        Vector3 cast3 = ULS_LiftClipRenderer.QuantizedShadowCast();
        AddNeighbor(groupComp, run, shaft, new Vector2(cast3.x, cast3.z), runSlot);
    }

    private static void AddCell(ULS_ControllerGroupMapComponent groupComp,
        IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> liftCells, IntVec3 cell, ULS_LiftFootprintEntry entry,
        ULS_LiftShadowParts parts, Vector2 cast, int slot)
    {
        Map map = groupComp.map;
        Building edifice = map.edificeGrid[cell];
        bool inFlight = IsInFlight(groupComp, edifice);
        float fullHeight = entry.structure.def.staticSunShadowHeight;
        float ownStatic = edifice?.def?.staticSunShadowHeight ?? fullHeight;

        if (!inFlight && edifice?.def != null && ownStatic >= fullHeight)
        {
            return;
        }

        Vector2 sw = new Vector2(cell.x, cell.z), nw = new Vector2(cell.x, cell.z + 1);
        Vector2 ne = new Vector2(cell.x + 1, cell.z + 1), se = new Vector2(cell.x + 1, cell.z);
        if ((parts & ULS_LiftShadowParts.Inside) != 0)
        {
            Quad(sw, nw, ne, se, KindInside, slot, 0f, 0f);
            if (InsideNeighborHeight(liftCells, cell + IntVec3.West, entry) < fullHeight)
            {
                Sweep(sw, nw, cast, KindInside, slot, fullHeight, 0f);
            }

            if (InsideNeighborHeight(liftCells, cell + IntVec3.East, entry) < fullHeight)
            {
                Sweep(se, ne, cast, KindInside, slot, fullHeight, 0f);
            }

            if (InsideNeighborHeight(liftCells, cell + IntVec3.South, entry) < fullHeight)
            {
                Sweep(sw, se, cast, KindInside, slot, fullHeight, 0f);
            }

            if (cast.y > 0f && InsideNeighborHeight(liftCells, cell + IntVec3.North, entry) < fullHeight)
            {
                Sweep(nw, ne, cast, KindInside, slot, fullHeight, 0f);
            }
        }

        if ((parts & ULS_LiftShadowParts.Outside) != 0)
        {
            Quad(sw, nw, ne, se, KindOutside, slot, NoNeighbor, 0f);
            OutsideSweep(groupComp, liftCells, cell + IntVec3.West, sw, nw, cast, slot);
            OutsideSweep(groupComp, liftCells, cell + IntVec3.East, se, ne, cast, slot);
            OutsideSweep(groupComp, liftCells, cell + IntVec3.South, sw, se, cast, slot);
            if (cast.y > 0f)
            {
                OutsideSweep(groupComp, liftCells, cell + IntVec3.North, nw, ne, cast, slot);
            }
        }

        if ((parts & ULS_LiftShadowParts.TallerNeighborStrips) != 0)
        {
            Strip(groupComp, liftCells, cell + IntVec3.West, sw, nw, ownStatic, cast, slot);
            Strip(groupComp, liftCells, cell + IntVec3.East, se, ne, ownStatic, cast, slot);
            Strip(groupComp, liftCells, cell + IntVec3.South, sw, se, ownStatic, cast, slot);
        }
    }

    private static void OutsideSweep(ULS_ControllerGroupMapComponent groupComp,
        IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> liftCells, IntVec3 side, Vector2 a, Vector2 b,
        Vector2 cast, int slot)
    {
        if (!side.InBounds(groupComp.map))
        {
            return;
        }

        if (liftCells.TryGetValue(side, out ULS_LiftFootprintEntry neighbor))
        {
            ULS_GroupLiftRun neighborRun = neighbor.member.AttachedLiftRun
                ?? throw new InvalidOperationException(ULS_LogText.ThrowText(
                    "ULS_Log_Throw_Visual_LiftSunShadow_StructureWithoutSlot", neighbor.structure, -1));
            Sweep(a, b, cast, KindOutside, slot, SlotOf(groupComp, neighborRun, neighbor.structure), 0f);
            return;
        }

        Sweep(a, b, cast, KindOutside, slot, StaticNeighbor, OutsideNeighborHeight(groupComp, liftCells, side));
    }

    private static void Strip(ULS_ControllerGroupMapComponent groupComp,
        IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> liftCells, IntVec3 side, Vector2 a, Vector2 b,
        float ownStatic, Vector2 cast, int slot)
    {
        Map map = groupComp.map;
        if (!side.InBounds(map) || liftCells.ContainsKey(side))
        {
            return;
        }

        Building edifice = map.edificeGrid[side];
        if (edifice == null || IsInFlight(groupComp, edifice))
        {
            return;
        }

        float neighborHeight = edifice.def?.staticSunShadowHeight ?? 0f;
        if (!(neighborHeight > 0f) || !(neighborHeight <= ownStatic))
        {
            return;
        }

        Sweep(a, b, cast, KindStrip, slot, neighborHeight, 0f);
    }

    private static void AddShaftWall(ULS_LiftShaftEntry entry, Vector2 cast, int runSlot)
    {
        foreach (IntVec3 cell in entry.shaft.MemberCells)
        {
            Vector2 sw = new Vector2(cell.x, cell.z), nw = new Vector2(cell.x, cell.z + 1);
            Vector2 ne = new Vector2(cell.x + 1, cell.z + 1), se = new Vector2(cell.x + 1, cell.z);
            if (!entry.shaft.IsSupport(cell + IntVec3.West))
            {
                Sweep(sw, nw, cast, KindShaftWall, runSlot, 0f, 0f);
            }

            if (!entry.shaft.IsSupport(cell + IntVec3.East))
            {
                Sweep(se, ne, cast, KindShaftWall, runSlot, 0f, 0f);
            }

            if (!entry.shaft.IsSupport(cell + IntVec3.South))
            {
                Sweep(sw, se, cast, KindShaftWall, runSlot, 0f, 0f);
            }

            if (!entry.shaft.IsSupport(cell + IntVec3.North))
            {
                Sweep(nw, ne, cast, KindShaftWall, runSlot, 0f, 0f);
            }
        }
    }

    private static void AddNeighbor(ULS_ControllerGroupMapComponent groupComp, ULS_GroupLiftRun run,
        ULS_LiftShaftEntry entry, Vector2 cast, int runSlot)
    {
        Map map = groupComp.map;
        HashSet<IntVec3> memberCells = entry.shaft.MemberCells;
        if (memberCells.Count == 0 || SunShadowLayerType == null)
        {
            return;
        }

        int minX = int.MaxValue, maxX = int.MinValue, minZ = int.MaxValue, maxZ = int.MinValue;
        foreach (IntVec3 cell in memberCells)
        {
            minX = Math.Min(minX, cell.x);
            maxX = Math.Max(maxX, cell.x);
            minZ = Math.Min(minZ, cell.z);
            maxZ = Math.Max(maxZ, cell.z);
        }

        float maxDrop = Math.Max(entry.maxDrop, 1f);
        Vector2 shift = NeighborShift(cast, maxDrop);
        CellRect casters = NeighborCasters(map, minX, maxX, minZ, maxZ, shift);
        NeighborCastCandidates candidates = groupComp.RenderView.NeighborCastCandidatesFor(run);
        if (!candidates.Covers(cast, minX, maxX, minZ, maxZ, maxDrop, casters.minX / Section.Size,
                casters.maxX / Section.Size, casters.minZ / Section.Size, casters.maxZ / Section.Size))
        {
            candidates.Fill(groupComp, cast, minX, maxX, minZ, maxZ, maxDrop);
        }

        run.sunShadowState.neighborCoveredDrop = maxDrop;
        List<Vector2> points = candidates.points;
        for (int t = 0; t + 2 < points.Count; t += 3)
        {
            Triangle(points[t], points[t + 1], points[t + 2], KindNeighbor, runSlot, cast.x, cast.y);
        }
    }

    private static void Triangle(Vector2 a, Vector2 b, Vector2 c, int kind, int slot, float aux, float aux2)
    {
        float twiceArea = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
        if (!(Math.Abs(twiceArea) > 1e-6f))
        {
            return;
        }

        int start = verts.Count;
        Vertex(a, kind, slot, 0f, aux, aux2);
        Vertex(b, kind, slot, 0f, aux, aux2);
        Vertex(c, kind, slot, 0f, aux, aux2);
        bool clockwise = twiceArea < 0f;
        tris.Add(start);
        tris.Add(start + (clockwise ? 1 : 2));
        tris.Add(start + (clockwise ? 2 : 1));
    }

    private static void Sweep(Vector2 a, Vector2 b, Vector2 cast, int kind, int slot, float aux, float aux2)
    {
        Vector2 ab = b - a;
        float twiceArea = ab.x * cast.y - cast.x * ab.y;
        if (!(Math.Abs(twiceArea) > 1e-6f))
        {
            return;
        }

        int start = verts.Count;
        Vertex(a, kind, slot, 0f, aux, aux2);
        Vertex(b, kind, slot, 0f, aux, aux2);
        Vertex(b, kind, slot, 1f, aux, aux2);
        Vertex(a, kind, slot, 1f, aux, aux2);
        AddQuadTris(start, clockwise: twiceArea < 0f);
    }

    private static void Quad(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, int kind, int slot, float aux,
        float aux2)
    {
        int start = verts.Count;
        Vertex(p0, kind, slot, 0f, aux, aux2);
        Vertex(p1, kind, slot, 0f, aux, aux2);
        Vertex(p2, kind, slot, 0f, aux, aux2);
        Vertex(p3, kind, slot, 0f, aux, aux2);
        Vector2 a = p1 - p0, b = p2 - p0;
        AddQuadTris(start, clockwise: a.x * b.y - b.x * a.y < 0f);
    }

    private static void AddQuadTris(int start, bool clockwise)
    {
        for (int i = 1; i < 3; i++)
        {
            tris.Add(start);
            tris.Add(start + (clockwise ? i : i + 1));
            tris.Add(start + (clockwise ? i + 1 : i));
        }
    }

    private static void Vertex(Vector2 p, int kind, int slot, float far, float aux, float aux2)
    {
        verts.Add(new Vector3(p.x, 0f, p.y));
        uvs.Add(new Vector2(slot, kind));
        uv2s.Add(new Vector3(far, aux, aux2));
    }

    private static readonly Type SunShadowLayerType = AccessTools.TypeByName("Verse.SectionLayer_SunShadows");

    private static Vector2 NeighborShift(Vector2 cast, float drop) =>
        cast * (drop * ULS_LiftClipRenderer.DepthPerSinkCell) + new Vector2(0f, -drop);

    private static CellRect NeighborCasters(Map map, int minX, int maxX, int minZ, int maxZ, Vector2 shift)
    {
        int reachX = (int)MathF.Ceiling(ULS_SoftShadowReach.CastMaxX + Math.Abs(shift.x)) + 1;
        int reachZ = (int)MathF.Ceiling(ULS_SoftShadowReach.CastMaxSouth + Math.Abs(shift.y)) + 1;
        return CellRect.FromLimits(minX - reachX, minZ - reachZ, maxX + reachX, maxZ + reachZ).ClipInsideMap(map);
    }

    internal sealed class NeighborCastCandidates : IULS_CellReader
    {
        internal readonly List<Vector2> points = new List<Vector2>();
        internal readonly List<int> sections = new List<int>();
        private readonly ULS_ControllerGroupMapComponent owner;
        private readonly ULS_GroupLiftRun run;
        private Vector2 cast;
        private int minX, maxX, minZ, maxZ;
        private float coveredDrop = -1f;
        private int sxMin, sxMax, szMin, szMax;

        private float envLowX, envHighX, envLowZ, envHighZ;

        internal NeighborCastCandidates(ULS_ControllerGroupMapComponent owner, ULS_GroupLiftRun run)
        {
            this.owner = owner;
            this.run = run;
        }

        internal bool EnvelopeReaches(CellRect changed)
        {
            if (coveredDrop < 0f)
            {
                return false;
            }

            float lowX = changed.minX + Math.Min(0f, cast.x), highX = changed.maxX + 1 + Math.Max(0f, cast.x);
            float lowZ = changed.minZ + Math.Min(0f, cast.y), highZ = changed.maxZ + 1 + Math.Max(0f, cast.y);
            return highX >= envLowX && lowX <= envHighX && highZ >= envLowZ && lowZ <= envHighZ;
        }

        internal bool Covers(Vector2 currentCast, int curMinX, int curMaxX, int curMinZ, int curMaxZ, float drop,
            int curSxMin, int curSxMax, int curSzMin, int curSzMax)
        {
            return currentCast == cast && curMinX == minX && curMaxX == maxX && curMinZ == minZ && curMaxZ == maxZ &&
                   drop <= coveredDrop && curSxMin >= sxMin && curSxMax <= sxMax && curSzMin >= szMin &&
                   curSzMax <= szMax;
        }

        public void Invalidate(CellRect changed, ULS_CellChangeKind kind)
        {
            if (run.settled || !EnvelopeReaches(changed))
            {
                return;
            }

            coveredDrop = -1f;
            owner.RenderView.NotifyLiftSunShadowNeighborCandidatesStale(run);
        }

        internal void Fill(ULS_ControllerGroupMapComponent groupComp, Vector2 newCast, int newMinX, int newMaxX,
            int newMinZ, int newMaxZ, float newCoveredDrop)
        {
            Map map = groupComp.map;
            points.Clear();
            sections.Clear();
            cast = newCast;
            minX = newMinX;
            maxX = newMaxX;
            minZ = newMinZ;
            maxZ = newMaxZ;
            coveredDrop = newCoveredDrop;
            Vector2 far = NeighborShift(newCast, newCoveredDrop);
            CellRect casters = NeighborCasters(map, newMinX, newMaxX, newMinZ, newMaxZ, far);
            sxMin = casters.minX / Section.Size;
            sxMax = casters.maxX / Section.Size;
            szMin = casters.minZ / Section.Size;
            szMax = casters.maxZ / Section.Size;

            const float Slack = 0.001f;
            float lowX = newMinX - Math.Max(0f, far.x) - Slack, highX = newMaxX + 1 - Math.Min(0f, far.x) + Slack;
            float lowZ = newMinZ - Math.Max(0f, far.y) - Slack, highZ = newMaxZ + 1 - Math.Min(0f, far.y) + Slack;
            envLowX = lowX;
            envHighX = highX;
            envLowZ = lowZ;
            envHighZ = highZ;
            for (int sx = sxMin; sx <= sxMax; sx++)
            {
                for (int sz = szMin; sz <= szMax; sz++)
                {
                    Section section = map.mapDrawer.SectionAt(new IntVec3(sx * Section.Size, 0, sz * Section.Size));
                    if (section == null)
                    {
                        continue;
                    }

                    CollectSectionLayer(groupComp, section, section.GetLayer(SunShadowLayerType), held: false, newCast,
                        sx, sz, lowX, highX, lowZ, highZ);
                    CollectSectionLayer(groupComp, section, section.GetLayer(typeof(SectionLayer_ULS_HeldSunShadows)),
                        held: true, newCast, sx, sz, lowX, highX, lowZ, highZ);
                }
            }

            owner.RenderView.CellIndex.Register(this,
                CellRect.FromLimits(sxMin * Section.Size, szMin * Section.Size, sxMax * Section.Size + Section.Size - 1,
                    szMax * Section.Size + Section.Size - 1), ULS_CellChangeKind.SunShadowLayer);
            selectedScratch.Clear();
        }

        private void CollectSectionLayer(ULS_ControllerGroupMapComponent groupComp, Section section, SectionLayer layer,
            bool held, Vector2 newCast, int sx, int sz, float lowX, float highX, float lowZ, float highZ)
        {
            if (layer == null)
            {
                return;
            }

            ULS_SectionShadowTriangles cached = groupComp.RenderView.SectionCastTrianglesFor(section, layer, newCast, held);
            cached.Collect(lowX, highX, lowZ, highZ, selectedScratch);
            for (int i = 0; i < selectedScratch.Count; i++)
            {
                int first = selectedScratch[i] * 3;
                points.Add(cached.points[first]);
                points.Add(cached.points[first + 1]);
                points.Add(cached.points[first + 2]);
                sections.Add(sx << 16 | sz);
            }
        }
    }

    [ULS_ScratchBuffer]
    private static readonly List<int> selectedScratch = new List<int>();

    private static float InsideNeighborHeight(IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> liftCells,
        IntVec3 side, ULS_LiftFootprintEntry entry)
    {
        if (liftCells.TryGetValue(side, out ULS_LiftFootprintEntry neighbor) &&
            ReferenceEquals(neighbor.shaft.MemberCells, entry.shaft.MemberCells))
        {
            return neighbor.structure.def.staticSunShadowHeight;
        }

        return 0f;
    }

    private static float OutsideNeighborHeight(ULS_ControllerGroupMapComponent groupComp,
        IReadOnlyDictionary<IntVec3, ULS_LiftFootprintEntry> liftCells, IntVec3 side)
    {
        Map map = groupComp.map;
        if (!side.InBounds(map))
        {
            return float.MaxValue;
        }

        if (liftCells.TryGetValue(side, out ULS_LiftFootprintEntry neighbor))
        {
            return neighbor.sunShadowHeight;
        }

        Building edifice = map.edificeGrid[side];
        if (edifice == null || IsInFlight(groupComp, edifice))
        {
            return 0f;
        }

        return edifice.def?.staticSunShadowHeight ?? 0f;
    }

    private static bool IsInFlight(ULS_ControllerGroupMapComponent groupComp, Building edifice)
    {
        return edifice != null && groupComp.RenderView.IsInFlightStructure(edifice);
    }
}
