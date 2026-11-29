using System;
using System.Collections.Generic;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[StaticConstructorOnStartup]
internal sealed class ULS_IsoRimLiftPresenter : ULS_LiftPresenter
{
    internal static readonly ULS_IsoRimLiftPresenter Instance = new();

    internal readonly ULS_IsoRimLiftIndex Index = new();


    private readonly ULS_IsoRimGhostBake ghostBake = new();
    private readonly ULS_IsoRimLoweredGhost loweredGhost;
    private readonly ULS_IsoRimLoweredContentGhost contentGhost;
    internal readonly ULS_IsoRimFigureFreeze figureFreeze = new();

    internal readonly ULS_IsoRimShaftMask ShaftMask = new();

    internal readonly ULS_IsoRimRaisedDeck RaisedDeck = new();

    internal readonly ULS_IsoRimLitMark LitMark = new();

    internal readonly ULS_IsoRimSkyPlane SkyPlane = new();

    internal readonly ULS_IsoRimRuinPits RuinPits = new();

    internal readonly ULS_IsoRimPitPrintSink PitPrintSink = new();

    internal readonly ULS_IsoRimPlateSurface PlateSurface = new();

    internal readonly ULS_IsoRimHalfOpenWalk HalfOpenWalk = new();

    internal readonly ULS_IsoRimShaftFixtures ShaftFixtures;

    internal readonly Dictionary<Building, ULS_IsoRimOverhang.Entry> overhangEntries = new();

    internal readonly Dictionary<Building_Door, ULS_IsoRimDoorOverhang.Request> doorFlashRequests = new();

    internal readonly Dictionary<Map, HashSet<IntVec3>> cutSubstituted = new();

    private const int PlatformQueue = 2001;

    private const int OverWaterQueue = 3056;

    private readonly Dictionary<Material, Material> overWaterMaterials = new();

    private readonly Dictionary<Material, Material> platformMaterials = new();

    internal const float Clearance = ULS_CoverCloseLayout.TravelDrop + ULS_CoverCloseLayout.RibHeight + CoverGap;

    private const float CoverGap = 0.015f;

    private const float ScreenShadowBandStep = 0.05f;

    private const float Lowered = ULS_LiftClipRenderer.LoweredLevel;

    private const float DustInset = 0.08f;
    private const float DustRiseScale = 1.5f;

    private const float WallFootReach = 0.3f;
    private const float WallFootDark = 0.32f;
    private const float WallFootLift = ULS_ControllerFrame.CoverPlateLift + 0.002f;

    private const float WallFootFullDepth = 1f;
    private const int WallFootLevels = 32;

    private static readonly Material[] wallFootMaterials = new Material[WallFootLevels];

    private sealed class RunState
    {
        internal ULS_GroupSinkCurve curve = ULS_GroupSinkCurve.Undetermined;
        internal float dmax;
        internal int screenShadowBand = int.MinValue;

        internal readonly Dictionary<Thing, float> heights = new();

        internal readonly Dictionary<Thing, ULS_IsoRimLiftBake.Baked> bakes = new();

        internal readonly Dictionary<Thing, float> liveBases = new();

        internal readonly Dictionary<Thing, ULS_IsoRimLiftBake.Baked> riderBakes = new();

        internal readonly List<(Mesh mesh, Material material)> pillarSinking = new();
        internal readonly List<(Mesh mesh, Material material)> pillarFixed = new();
        internal CellRect pillarRect;
        internal ulong pillarKey;

        internal readonly List<Vector3> glowVerts = new();
        internal readonly List<Color32> glowColors = new();
        internal readonly List<int> glowTris = new();
        internal Mesh glowMesh;
        internal float glowCut = float.NaN;

        internal CellRect memberRect;

        internal readonly List<(Mesh mesh, Material material)> platformModel = new();
        internal ulong platformModelKey;

        internal readonly List<(Mesh mesh, Material material)> platformMarks = new();
        internal float platformTop;

        internal readonly List<(Mesh mesh, Material material)> blockBatch = new();
        internal readonly List<(Mesh mesh, Material material)> modelBatch = new();
        internal ulong batchKey;

        internal Mesh wallShade;
        internal Mesh wallShadeRaised;
        internal ulong wallShadeKey;

        internal readonly Dictionary<IntVec3, ULS_IsoRimLiftBake.Baked> coverPlates = new();
        internal readonly Dictionary<IntVec3, ULS_IsoRimLiftBake.Baked> coverRibs = new();
        internal readonly List<LayerSubMesh> coverOut = new();
        internal ulong coverKey;
        internal float coverSlide = float.NaN;

    }

    private readonly Dictionary<ULS_GroupLiftRun, RunState> states = new();

    internal static bool PillarRiderProbeEnabled = false;
    internal readonly Dictionary<Thing, (float lift, bool baked)> PillarRiderShotsForProbe = new();

    private readonly List<ULS_GroupLiftRun> pruneScratch = new();
    private int prunedFrame = -1;
    private readonly List<Building> structureScratch = new();
    private readonly List<Building> screenShadowScratch = new();
    private readonly List<ULS_PlatformContentItem> contentScratch = new();
    private readonly List<ULS_IsoRimLiftBake.Placement> placementScratch = new();
    private readonly List<ULS_IsoRimLiftBake.StagedThing> stagedScratch = new();
    private readonly List<Building_LiftController> memberScratch = new();
    private readonly List<Thing> riderScratch = new();
    private readonly List<ULS_LoweredRecord> settledRecordScratch = new();
    private readonly List<Building_LiftController> loweredDirtyScratch = new();
    private readonly List<ULS_IsoRimLiftBake.Baked> blockBakeScratch = new();
    private readonly List<ULS_IsoRimLiftBake.Baked> modelBakeScratch = new();

    private ULS_IsoRimLiftPresenter()
    {
        loweredGhost = new ULS_IsoRimLoweredGhost(ghostBake);
        contentGhost = new ULS_IsoRimLoweredContentGhost(ghostBake, loweredGhost);
        ShaftFixtures = new ULS_IsoRimShaftFixtures(this);
    }

    internal override bool Accepts(ULS_GroupLiftRun run)
    {
        return ULS_LiftPresentation.AnimationActive && OwnsGround(run);
    }

    internal override bool AcceptsView(Map map)
    {
        return map == Find.CurrentMap && ULS_LiftPresentation.AnimationActive && ULS_IsoRimTakeover.FrameModelView;
    }

    internal override bool OwnsGround(ULS_GroupLiftRun run)
    {
        return ULS_IsoRimTakeover.FrameModelView;
    }

    internal override void DrawPillarSegment(ULS_GroupDrawContext context, CellRect viewRect)
    {
        if (!Bridges.Active || !ULS_IsoRimRaisedDeck.WaterRun(context.members))
        {
            return;
        }

        DrawPillarModels(context, viewRect);
    }

    internal override bool PillarRiderCell(ULS_GroupLiftRun run, Building_LiftController controller)
    {
        return Bridges.Active && ULS_IsoRimTakeover.Enabled &&
               ULS_IsoRimPlateSurface.PillarFollows(controller.Map, controller, run, Find.TickManager.TicksGame);
    }

    internal override bool ExcludesPillarRider(Thing thing)
    {
        return ULS_IsoRimPlateSurface.Excluded(thing);
    }

    internal override bool BakesPillarRider(Thing thing)
    {
        return ULS_IsoRimLiftBake.BakesModel(thing);
    }

    internal override void DrawPillarRiders(ULS_GroupDrawContext context, CellRect viewRect)
    {
        if (!Bridges.Active || !ULS_IsoRimRaisedDeck.WaterRun(context.members))
        {
            return;
        }

        RunState state = StateFor(context.run);
        Map map = context.map;
        CellRect reach = viewRect.ExpandedBy(2);
        foreach (Building_LiftController member in context.members)
        {
            IntVec3 cell = member.Position;
            if (!reach.Contains(cell))
            {
                continue;
            }

            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing.Position != cell ||
                    !ULS_DrawSuppression.TryGetPillarRiderRun(thing, out ULS_GroupLiftRun run) || run != context.run ||
                    !thing.def.seeThroughFog && map.fogGrid.IsFogged(cell))
                {
                    continue;
                }

                float lift = PlateSurface.TableLift(map, cell);
                using (new Lift(lift))
                {
                    DrawPillarRider(context.run, state, thing, lift);
                }
            }
        }
    }

    private void DrawPillarRider(ULS_GroupLiftRun run, RunState state, Thing thing, float lift)
    {
        if (ULS_IsoRimLiftBake.BakesModel(thing))
        {
            if (!state.riderBakes.TryGetValue(thing, out ULS_IsoRimLiftBake.Baked baked))
            {
                baked = ULS_IsoRimLiftBake.TryBake(run, thing);
                state.riderBakes[thing] = baked;
            }

            if (baked != null)
            {
                baked.Draw(Vector3.zero);
                RecordPillarRider(thing, lift, baked: true);
                return;
            }
        }

        if (!ULS_PlatformContentDraw.HasCapturedPrint(thing))
        {
            ULS_PlatformContentDraw.CapturePrint(thing);
        }

        ULS_PlatformContentDraw.DrawCaptured(thing);

        RecordPillarRider(thing, lift, baked: false);
    }

    private void RecordPillarRider(Thing thing, float lift, bool baked)
    {
        if (PillarRiderProbeEnabled)
        {
            PillarRiderShotsForProbe[thing] = (lift, baked);
        }
    }

    private void DrawPillarModels(ULS_GroupDrawContext context, CellRect viewRect)
    {
        RunState state = StateFor(context.run);
        ulong key = PillarModelKey(context);
        if (key != state.pillarKey)
        {
            RebuildPillarModels(context, state);
            state.pillarKey = key;
        }

        if (!state.pillarRect.ExpandedBy(1).Overlaps(viewRect))
        {
            return;
        }

        float travel = Bridges.Deck + ULS_IsoRimControllerModel.PartsTop;
        float lift = Bridges.Deck - travel * context.pillarSink01;
        using (new Lift(lift))
        {
            foreach ((Mesh mesh, Material material) in state.pillarSinking)
            {
                ULS_IsoRimLiftBake.DrawPart(mesh, Matrix4x4.identity, material);
            }

            if (GlowAboveWater(state, lift) is Mesh glow)
            {
                ULS_IsoRimLiftBake.DrawPart(glow, Matrix4x4.identity, ULS_IsoRimControllerModel.GlowMaterial);
            }
        }

        using (new Lift(0f))
        {
            foreach ((Mesh mesh, Material material) in state.pillarFixed)
            {
                ULS_IsoRimLiftBake.DrawPart(mesh, Matrix4x4.identity, material);
            }
        }
    }

    private ulong PillarModelKey(ULS_GroupDrawContext context)
    {
        ulong key = (14695981039346656037UL ^ (ulong)(uint)View3D.Stamp) * 1099511628211UL;
        foreach (Building_LiftController member in context.members)
        {
            foreach (IntVec3 cell in member.OccupiedRect())
            {
                int flags = (PlatformPlateDrawable(context.map, member) ? 1 : 0) |
                            (ULS_IsoRimRaisedDeck.Raisable(context.map, cell) ? 2 : 0);
                int colorSlot = -1;
                ULS_ControllerFrame.ResolvePillarCellPrint(context.map, cell, context.groupId,
                    (Building_LiftController _, IntVec3 _, in ULS_ControllerFrame.CellPrint print) =>
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            flags |= (int)print.edges[i] << (2 + i * 2);
                            flags |= (int)print.corners[i] << (10 + i * 2);
                        }

                        flags |= (print.panelSide + 1) << 18 | (print.groupLit ? 1 << 21 : 0) |
                                 (print.usable ? 1 << 22 : 0) | (int)print.look << 23;
                        colorSlot = print.colorSlot;
                    });
                key = (key ^ (ulong)(uint)context.map.cellIndices.CellToIndex(cell)) * 1099511628211UL;
                key = (key ^ (ulong)(uint)flags) * 1099511628211UL;
                key = (key ^ (ulong)(uint)(colorSlot + 1)) * 1099511628211UL;
            }
        }

        return key;
    }

    private void RebuildPillarModels(ULS_GroupDrawContext context, RunState state)
    {
        DisposePillarModels(state);
        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
        foreach (IntVec3 cell in context.memberCells)
        {
            minX = Math.Min(minX, cell.x);
            minZ = Math.Min(minZ, cell.z);
            maxX = Math.Max(maxX, cell.x);
            maxZ = Math.Max(maxZ, cell.z);
        }

        state.pillarRect = CellRect.FromLimits(minX, minZ, maxX, maxZ);
        BakePillarCells(context, state, state.pillarSinking, sinking: true);
        BakePillarCells(context, state, state.pillarFixed, sinking: false);
    }

    internal const float GlowWaterLevel = 0f;

    internal Mesh PillarGlowForProbe(ULS_GroupLiftRun run, out float lift, out int sourceTriangles)
    {
        if (!states.TryGetValue(run, out RunState state))
        {
            lift = float.NaN;
            sourceTriangles = 0;
            return null;
        }

        lift = state.glowCut;
        sourceTriangles = state.glowTris.Count / 3;
        return state.glowTris.Count > 0 && !float.IsNaN(state.glowCut) ? state.glowMesh : null;
    }

    private Mesh GlowAboveWater(RunState state, float lift)
    {
        if (state.glowTris.Count == 0)
        {
            return null;
        }

        if (lift != state.glowCut)
        {
            ClipAbove(state.glowVerts, state.glowColors, state.glowTris, (GlowWaterLevel - lift) / View3D.Squash);
            state.glowMesh ??= ULS_EngineMeshWriter.NewMesh(ULS_IsoRimLiftBake.PillarModelMeshName);
            ULS_EngineMeshWriter.Write(state.glowMesh, clipVerts, clipTris, colors: clipColors, uv: clipUvs);
            state.glowCut = lift;
        }

        return clipTris.Count > 0 ? state.glowMesh : null;
    }

    private readonly List<Vector3> clipVerts = new();
    private readonly List<Color32> clipColors = new();
    private readonly List<Vector2> clipUvs = new();
    private readonly List<int> clipTris = new();

    private void ClipAbove(List<Vector3> verts, List<Color32> colors, List<int> tris, float cutY)
    {
        clipVerts.Clear();
        clipColors.Clear();
        clipUvs.Clear();
        clipTris.Clear();
        Span<int> polygon = stackalloc int[4];
        for (int t = 0; t + 2 < tris.Count; t += 3)
        {
            int count = 0;
            for (int k = 0; k < 3; k++)
            {
                int a = tris[t + k], b = tris[t + (k + 1) % 3];
                float da = verts[a].y - cutY, db = verts[b].y - cutY;
                if (da > 0f)
                {
                    polygon[count++] = AddClipVertex(verts[a], colors[a]);
                }

                if (da > 0f != db > 0f)
                {
                    float f = da / (da - db);
                    Color32 ca = colors[a], cb = colors[b];
                    polygon[count++] = AddClipVertex(Vector3.Lerp(verts[a], verts[b], f),
                        new Color32(LerpByte(ca.r, cb.r, f), LerpByte(ca.g, cb.g, f), LerpByte(ca.b, cb.b, f),
                            LerpByte(ca.a, cb.a, f)));
                }
            }

            for (int k = 1; k + 1 < count; k++)
            {
                clipTris.Add(polygon[0]);
                clipTris.Add(polygon[k]);
                clipTris.Add(polygon[k + 1]);
            }
        }
    }

    private int AddClipVertex(Vector3 position, Color32 color)
    {
        clipVerts.Add(position);
        clipColors.Add(color);
        clipUvs.Add(default);
        return clipVerts.Count - 1;
    }

    private static byte LerpByte(byte a, byte b, float f)
    {
        return (byte)MathF.Round(a + (b - a) * f);
    }

    private void BakePillarCells(ULS_GroupDrawContext context, RunState state,
        List<(Mesh mesh, Material material)> into, bool sinking)
    {
        Map map = context.map;
        int groupId = context.groupId;
        Func<IntVec3, bool> sameLevel = neighbor =>
            ULS_Utility.TryGetControllerAt(map, neighbor, out Building_LiftController other) &&
            other.ControllerGroupId == groupId && ULS_IsoRimRaisedDeck.Raisable(map, neighbor);
        ULS_IsoRimLiftBake.Baked baked = ULS_IsoRimLiftBake.BakeParts(
            map.mapDrawer.SectionAt(context.members[0].Position), layer =>
            {
                foreach (Building_LiftController member in context.members)
                {
                    if (!PlatformPlateDrawable(map, member))
                    {
                        continue;
                    }

                    foreach (IntVec3 cell in member.OccupiedRect())
                    {
                        if (ULS_IsoRimRaisedDeck.Raisable(map, cell) != sinking)
                        {
                            continue;
                        }

                        ULS_ControllerFrame.ResolvePillarCellPrint(map, cell, context.groupId,
                            (Building_LiftController controller, IntVec3 at, in ULS_ControllerFrame.CellPrint print) =>
                            {
                                ULS_IsoRimControllerModel.PrintCell(layer, controller, at, print,
                                    sinking ? sameLevel : null, null);
                                ULS_IsoRimControllerModel.PrintCellGlow(layer, controller, at, print,
                                    sinking ? sameLevel : null, null, buried: false);
                            });
                    }
                }
            });
        if (baked == null)
        {
            return;
        }

        if (sinking)
        {
            TakeGlow(baked, state);
        }

        modelBakeScratch.Clear();
        modelBakeScratch.Add(baked);
        ULS_IsoRimLiftBake.MergeByMaterial(modelBakeScratch, into, ULS_IsoRimLiftBake.PillarModelMeshName);
        modelBakeScratch.Clear();
        baked.Dispose();
        if (sinking)
        {
            Material glow = ULS_IsoRimControllerModel.GlowMaterial;
            for (int i = into.Count - 1; i >= 0; i--)
            {
                if (into[i].material == glow)
                {
                    into[i].mesh.Dispose();
                    into.RemoveAt(i);
                }
            }
        }
    }

    private static void TakeGlow(ULS_IsoRimLiftBake.Baked baked, RunState state)
    {
        Material glow = ULS_IsoRimControllerModel.GlowMaterial;
        foreach (LayerSubMesh subMesh in baked.SubMeshes)
        {
            if (subMesh.material != glow)
            {
                continue;
            }

            int start = state.glowVerts.Count;
            state.glowVerts.AddRange(subMesh.verts);
            state.glowColors.AddRange(subMesh.colors);
            foreach (int index in subMesh.tris)
            {
                state.glowTris.Add(start + index);
            }
        }
    }

    private static void DisposePillarModels(RunState state)
    {
        foreach ((Mesh mesh, Material _) in state.pillarSinking)
        {
            mesh.Dispose();
        }

        foreach ((Mesh mesh, Material _) in state.pillarFixed)
        {
            mesh.Dispose();
        }

        state.pillarSinking.Clear();
        state.pillarFixed.Clear();
        state.pillarKey = 0;
        state.glowMesh?.Dispose();
        state.glowMesh = null;
        state.glowVerts.Clear();
        state.glowColors.Clear();
        state.glowTris.Clear();
        state.glowCut = float.NaN;
    }

    private RunState StateFor(ULS_GroupLiftRun run)
    {
        if (!states.TryGetValue(run, out RunState state))
        {
            state = new RunState();
            states[run] = state;
        }

        return state;
    }

    internal override void DrawPlatformPlates(ULS_GroupDrawContext context, CellRect viewRect)
    {
        RunState state = StateFor(context.run);
        state.platformTop = ULS_IsoRimPlateSurface.Thickness(covered: false);
        DrawPlatformModels(context, state, viewRect);
    }

    internal override bool CompressesCoverDepth => false;

    private readonly List<ULS_CoverClosePlate> coverPlateScratch = new();

    private readonly List<ULS_CoverCloseRib> coverRibScratch = new();

    internal override void DrawCoverClose(ULS_GroupDrawContext context, CellRect viewRect)
    {
        RunState state = StateFor(context.run);
        ulong key = PlatformModelKey(context);
        if (key != state.coverKey)
        {
            RebuildCoverSources(context, state);
            state.coverKey = key;
        }

        ULS_CoverCloseLayout.Collect(context.memberCells, context.coverSlide01, coverPlateScratch, coverRibScratch);
        if (context.coverSlide01 != state.coverSlide)
        {
            AssembleCoverClose(state);
            state.coverSlide = context.coverSlide01;
        }

        if (!state.memberRect.Overlaps(viewRect))
        {
            return;
        }

        float drop = ULS_CoverCloseLayout.TravelDrop * (1f - context.coverLift01);
        Matrix4x4 matrix = Matrix4x4.Translate(new Vector3(0f, -drop / View3D.Squash, 0f));
        using (new Lift(0f))
        {
            foreach (LayerSubMesh sub in state.coverOut)
            {
                if (sub.tris.Count > 0)
                {
                    ULS_IsoRimLiftBake.DrawPart(sub.mesh, matrix, sub.material);
                }
            }
        }

        float coverTop = ULS_IsoRimControllerModel.Cover.maxY - drop;
        float altitude = ULS_ControllerFrame.ShaftCoverPlateAltitude;
        foreach (ULS_CoverClosePlate plate in coverPlateScratch)
        {
            IntVec3 cell = plate.cell;
            if (!ULS_Utility.TryGetControllerAt(context.map, cell, out Building_LiftController member))
            {
                continue;
            }

            using (new Lift(DeckLift(context.map, cell) + coverTop))
            {
                ULS_ControllerFrame.DrawCoverPlateCover(context.map, member, cell,
                    ULS_CoverCloseLayout.PlateKeepSteps(plate, ULS_TransitCoverDraw.KeepSteps),
                    Matrix4x4.Translate(new Vector3(cell.x + 0.5f, altitude, cell.z + 0.5f + plate.offsetNorth)));
            }
        }
    }

    private void RebuildCoverSources(ULS_GroupDrawContext context, RunState state)
    {
        DisposeCoverClose(state);
        Map map = context.map;
        Section section = map.mapDrawer.SectionAt(context.members[0].Position);
        foreach (Building_LiftController member in context.members)
        {
            if (!PlatformPlateDrawable(map, member))
            {
                continue;
            }

            IntVec3 cell = member.Position;
            float deckLift = DeckLift(map, cell);
            ULS_IsoRimLiftBake.Baked plate = ULS_IsoRimLiftBake.BakeParts(section,
                layer => ULS_IsoRimControllerModel.WriteCover(layer, member, cell, deckLift));
            if (plate != null)
            {
                state.coverPlates[cell] = plate;
            }

            ULS_IsoRimLiftBake.Baked rib = ULS_IsoRimLiftBake.BakeParts(section,
                layer => ULS_IsoRimControllerModel.WriteRib(layer, member, cell,
                    deckLift - ULS_CoverCloseLayout.RibHeight));
            if (rib != null)
            {
                state.coverRibs[cell] = rib;
            }
        }
    }

    private void AssembleCoverClose(RunState state)
    {
        foreach (LayerSubMesh sub in state.coverOut)
        {
            sub.Clear(MeshParts.All);
        }

        foreach (ULS_CoverCloseRib rib in coverRibScratch)
        {
            if (state.coverRibs.TryGetValue(rib.cell, out ULS_IsoRimLiftBake.Baked baked))
            {
                ULS_IsoRimCoverClip.Append(baked, state.coverOut, new Vector3(rib.offsetEast, 0f, 0f), alongX: true,
                    rib.eastBound);
            }
        }

        foreach (ULS_CoverClosePlate plate in coverPlateScratch)
        {
            if (state.coverPlates.TryGetValue(plate.cell, out ULS_IsoRimLiftBake.Baked baked))
            {
                ULS_IsoRimCoverClip.Append(baked, state.coverOut, new Vector3(0f, 0f, plate.offsetNorth),
                    alongX: false, plate.northBound);
            }
        }

        foreach (LayerSubMesh sub in state.coverOut)
        {
            if (sub.tris.Count > 0)
            {
                sub.FinalizeMesh(MeshParts.All);
            }
        }
    }

    private static void DisposeCoverClose(RunState state)
    {
        foreach (ULS_IsoRimLiftBake.Baked baked in state.coverPlates.Values)
        {
            baked.Dispose();
        }

        foreach (ULS_IsoRimLiftBake.Baked baked in state.coverRibs.Values)
        {
            baked.Dispose();
        }

        foreach (LayerSubMesh sub in state.coverOut)
        {
            sub.mesh.Dispose();
        }

        state.coverPlates.Clear();
        state.coverRibs.Clear();
        state.coverOut.Clear();
        state.coverKey = 0;
        state.coverSlide = float.NaN;
    }

    private void DrawPlatformModels(ULS_GroupDrawContext context, RunState state, CellRect viewRect)
    {
        ulong key = PlatformModelKey(context);
        if (key != state.platformModelKey)
        {
            RebuildPlatformModels(context, state);
            state.platformModelKey = key;
        }

        if (!state.memberRect.Overlaps(viewRect))
        {
            return;
        }

        Matrix4x4 matrix = Matrix4x4.Translate(context.motion.offset);
        using (new Lift(0f))
        {
            bool recorded = false;
            foreach ((Mesh mesh, Material material) in state.platformModel)
            {
                if (ULS_IsoRimShipFlightCapture.Note(mesh, matrix, material))
                {
                    recorded = true;
                    continue;
                }

                ULS_MeshDraw.Draw(mesh, matrix, material);
            }

            if (recorded)
            {
                return;
            }

            foreach ((Mesh mesh, Material mark) in state.platformMarks)
            {
                ULS_MeshDraw.Draw(mesh, matrix, mark);
            }
        }
    }

    private ulong PlatformModelKey(ULS_GroupDrawContext context)
    {
        Span<ULS_ControllerFrame.EdgeKind> edges = stackalloc ULS_ControllerFrame.EdgeKind[4];
        Span<ULS_ControllerFrame.CornerKind> corners = stackalloc ULS_ControllerFrame.CornerKind[4];
        ulong key = (14695981039346656037UL ^ (ulong)(uint)View3D.Stamp) * 1099511628211UL;
        foreach (Building_LiftController member in context.members)
        {
            int flags = (PlatformPlateDrawable(context.map, member) ? 1 : 0) |
                        (RaisedDeck.IsRaised(context.map, member.Position) ? 1 << 9 : 0);
            ULS_ControllerFrame.Classify(context.map, member.Position, member.ControllerGroupId, edges, corners);
            for (int i = 0; i < 4; i++)
            {
                flags |= (int)edges[i] << (1 + i * 2);
            }

            key = (key ^ (ulong)(uint)context.map.cellIndices.CellToIndex(member.Position)) * 1099511628211UL;
            key = (key ^ (ulong)(uint)flags) * 1099511628211UL;
        }

        return key;
    }

    private void RebuildPlatformModels(ULS_GroupDrawContext context, RunState state)
    {
        DisposePlatformModels(state);
        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
        foreach (Building_LiftController member in context.members)
        {
            IntVec3 cell = member.Position;
            minX = Math.Min(minX, cell.x);
            minZ = Math.Min(minZ, cell.z);
            maxX = Math.Max(maxX, cell.x);
            maxZ = Math.Max(maxZ, cell.z);
        }

        state.memberRect = CellRect.FromLimits(minX, minZ, maxX, maxZ);
        Map map = context.map;
        ULS_IsoRimLiftBake.Baked baked = ULS_IsoRimLiftBake.BakeParts(
            map.mapDrawer.SectionAt(context.members[0].Position), layer =>
            {
                Span<ULS_ControllerFrame.EdgeKind> edges = stackalloc ULS_ControllerFrame.EdgeKind[4];
                Span<ULS_ControllerFrame.CornerKind> corners = stackalloc ULS_ControllerFrame.CornerKind[4];
                foreach (Building_LiftController member in context.members)
                {
                    if (!PlatformPlateDrawable(map, member))
                    {
                        continue;
                    }

                    ULS_ControllerFrame.Classify(map, member.Position, member.ControllerGroupId, edges, corners);
                    ULS_IsoRimControllerModel.WriteCellParts(layer, member,
                        ULS_IsoRimControllerModel.Center(member.Position), edges, covered: false,
                        DeckLift(map, member.Position), ULS_AutoGroupUtility.IsAutoControllerDef(member.def));
                }
            });
        if (baked == null)
        {
            return;
        }

        modelBakeScratch.Clear();
        modelBakeScratch.Add(baked);
        ULS_IsoRimLiftBake.MergeByMaterial(modelBakeScratch, state.platformModel, ULS_IsoRimLiftBake.PlatformModelMeshName);
        ULS_IsoRimLiftBake.MergeMarks(modelBakeScratch, state.platformMarks, ULS_IsoRimLiftBake.PlatformMarkMeshName);
        modelBakeScratch.Clear();
        baked.Dispose();
    }

    internal int PlatformModelQueueMaxForGuard(ULS_GroupLiftRun run)
    {
        int max = -1;
        if (states.TryGetValue(run, out RunState state))
        {
            foreach ((Mesh _, Material material) in state.platformModel)
            {
                max = Math.Max(max, material.renderQueue);
            }
        }

        return max;
    }

    private static void DisposePlatformModels(RunState state)
    {
        foreach ((Mesh mesh, Material _) in state.platformModel)
        {
            mesh.Dispose();
        }

        foreach ((Mesh mesh, Material _) in state.platformMarks)
        {
            mesh.Dispose();
        }

        state.platformModel.Clear();
        state.platformMarks.Clear();
        state.platformModelKey = 0;
    }

    private static bool PlatformPlateDrawable(Map map, Building_LiftController member)
    {
        return ULS_GroupLiftDraw.CellDrawable(map, member.def, member.Position, CellRect.WholeMap(map));
    }

    internal override void DrawMember(ULS_GroupDrawContext context, Building_LiftController member,
        ULS_ShaftBounds bounds, CellRect viewRect)
    {
        float platformTop = states.TryGetValue(context.run, out RunState state) ? state.platformTop : 0f;
        using (new Lift(DeckLift(context.map, member.Position) + platformTop))
        {
            ULS_GroupLiftDraw.DrawPlatform(context, member, bounds, viewRect, plate: false, wallShade: false);
        }
    }

    internal override void DrawPlatformContents(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, CellRect viewRect)
    {
        DrawWallFootBatch(context, viewRect);
        using (new Lift(CarriedLift(context)))
        {
            if (!ULS_MeshDraw.AnchorAboveView)
            {
                base.DrawPlatformContents(context, bounds, viewRect);
                return;
            }

            using (new FloorScope(AboveViewFloor()))
            {
                base.DrawPlatformContents(context, bounds, viewRect);
            }
        }
    }

    private void DrawWallFootBatch(ULS_GroupDrawContext context, CellRect viewRect)
    {
        if (!states.TryGetValue(context.run, out RunState state))
        {
            return;
        }

        int level = IsoRimMod.Settings.groundShadows ? WallFootLevel(context.platformWellDepth) : 0;
        bool on = level > 0;
        ulong key = (14695981039346656037UL ^ (on ? 2UL : 1UL)) * 1099511628211UL;
        if (on)
        {
            foreach (Building_LiftController member in context.members)
            {
                int flags = WallShadeFlags(context.map, member);
                key = (key ^ (ulong)(uint)context.map.cellIndices.CellToIndex(member.Position)) * 1099511628211UL;
                key = (key ^ (ulong)(uint)flags) * 1099511628211UL;
            }
        }

        if (key != state.wallShadeKey)
        {
            DisposeWallShade(state);
            if (on)
            {
                state.wallShade = BuildWallFoot(context, raised: false);
                state.wallShadeRaised = BuildWallFoot(context, raised: true);
            }

            state.wallShadeKey = key;
        }

        if (!state.memberRect.Overlaps(viewRect))
        {
            return;
        }

        Material material = WallFootMaterial(level);
        Matrix4x4 matrix = Matrix4x4.Translate(context.motion.offset + new Vector3(0f,
            ULS_ControllerFrame.ShaftBandAltitude + ULS_LiftClipRenderer.LiftPlatformLift, 0f));
        if (state.wallShade != null)
        {
            using (new Lift(state.platformTop))
            {
                ULS_IsoRimLiftBake.DrawPart(state.wallShade, matrix, material);
            }
        }

        if (state.wallShadeRaised != null)
        {
            using (new Lift(Bridges.Deck + state.platformTop))
            {
                ULS_IsoRimLiftBake.DrawPart(state.wallShadeRaised, matrix, material);
            }
        }
    }

    private int WallShadeFlags(Map map, Building_LiftController member)
    {
        if (!PlatformPlateDrawable(map, member))
        {
            return 0;
        }

        return 1 | (RaisedDeck.IsRaised(map, member.Position) ? 2 : 0) |
               ULS_TransitCoverDraw.WallShadeMask(map, member, member.Position) << 2;
    }

    internal static int WallFootLevel(float platformWellDepth)
    {
        return (int)MathF.Round(Math.Clamp(platformWellDepth / WallFootFullDepth, 0f, 1f) * WallFootLevels);
    }

    private static Material WallFootMaterial(int level)
    {
        Material source = R3DMaterials.GroundShadow;
        if (level >= WallFootLevels)
        {
            return source;
        }

        if (wallFootMaterials[level] == null)
        {
            var material = new Material(source)
            {
                name = source.name + "_ULSWallFoot" + level,
                renderQueue = source.renderQueue
            };
            material.SetColor("_Color", new Color(1f, 1f, 1f, (float)level / WallFootLevels));
            wallFootMaterials[level] = material;
        }

        return wallFootMaterials[level];
    }

    private Mesh BuildWallFoot(ULS_GroupDrawContext context, bool raised)
    {
        List<Vector3> positions = new List<Vector3>();
        List<Color32> colors = new List<Color32>();
        List<int> triangles = new List<int>();
        var dark = new Color32(0, 0, 0, (byte)(WallFootDark * 255f));
        var clear = new Color32(0, 0, 0, 0);
        foreach (Building_LiftController member in context.members)
        {
            int flags = WallShadeFlags(context.map, member);
            if ((flags & 1) == 0 || (flags & 2) != 0 != raised)
            {
                continue;
            }

            int walls = (flags >> 2) & 0xF;
            Vector3 centre = member.Position.ToVector3Shifted();
            centre.y = WallFootLift;
            for (int i = 0; i < 4; i++)
            {
                if ((walls & (1 << i)) == 0)
                {
                    continue;
                }

                Vector3 d = GenAdj.CardinalDirections[i].ToVector3();
                var p = new Vector3(d.z, 0f, -d.x);
                Vector3 a = centre + d * 0.5f + p * 0.5f;
                Vector3 b = a - p;
                int start = positions.Count;
                positions.Add(a);
                positions.Add(a - d * WallFootReach);
                positions.Add(b - d * WallFootReach);
                positions.Add(b);
                colors.Add(dark);
                colors.Add(clear);
                colors.Add(clear);
                colors.Add(dark);
                triangles.Add(start);
                triangles.Add(start + 1);
                triangles.Add(start + 2);
                triangles.Add(start);
                triangles.Add(start + 2);
                triangles.Add(start + 3);
            }
        }

        if (positions.Count == 0)
        {
            return null;
        }

        Mesh mesh = ULS_EngineMeshWriter.NewMesh("uls_lift_platform_wall_foot_batch");
        ULS_EngineMeshWriter.Write(mesh, positions, triangles, colors: colors);
        return mesh;
    }

    private static void DisposeWallShade(RunState state)
    {
        state.wallShade?.Dispose();
        state.wallShadeRaised?.Dispose();
        state.wallShade = null;
        state.wallShadeRaised = null;
        state.wallShadeKey = 0UL;
    }

    internal override void DrawLoweredPawns(ULS_GroupDrawContext context, CellRect viewRect)
    {
        using (new Lift(CarriedLift(context)))
        {
            base.DrawLoweredPawns(context, viewRect);
        }
    }

    internal override void DrawNeighborSoftShadow(ULS_GroupDrawContext context, CellRect viewRect)
    {
    }

    internal override void DrawStructureSoftShadow(ULS_GroupDrawContext context, ULS_GroupDrawStructure item,
        ULS_ShaftBounds bounds)
    {
        if (BakedFor(context, item.structure) != null)
        {
            return;
        }

        using (new Lift(StructureLift(context, item.structure)))
        {
            base.DrawStructureSoftShadow(context, item, bounds);
        }
    }

    internal override void DrawStructureBatch(ULS_GroupDrawContext context, CellRect viewRect)
    {
        if (!states.TryGetValue(context.run, out RunState state))
        {
            return;
        }

        ulong key = 14695981039346656037UL;
        CellRect wholeMap = CellRect.WholeMap(context.map);
        bool any = false;
        CellRect drawn = default;
        for (int i = 0; i < context.StructureCount; i++)
        {
            ULS_GroupDrawStructure item = context.StructureAt(i);
            if (!state.bakes.TryGetValue(item.structure, out ULS_IsoRimLiftBake.Baked baked) || baked == null)
            {
                continue;
            }

            bool drawable = ULS_GroupLiftDraw.ThingDrawable(context.map, item.structure.def, item.drawCell,
                item.drawBounds, wholeMap);
            key = (key ^ (ulong)(uint)item.structure.thingIDNumber) * 1099511628211UL;
            key = (key ^ (drawable ? 1UL : 2UL)) * 1099511628211UL;
            if (drawable)
            {
                drawn = any ? drawn.Encapsulate(item.drawBounds) : item.drawBounds;
                any = true;
            }
        }

        if (key != state.batchKey)
        {
            RebuildStructureBatch(context, state, wholeMap);
            state.batchKey = key;
        }

        if (!any || !drawn.Overlaps(viewRect))
        {
            return;
        }

        Matrix4x4 matrix = Matrix4x4.Translate(context.motion.offset);
        using (new Lift(0f))
        {
            DrawBatch(state.blockBatch, matrix);
        }

        using (new Lift(CarriedLift(context)))
        {
            DrawBatch(state.modelBatch, matrix);
        }
    }

    private void RebuildStructureBatch(ULS_GroupDrawContext context, RunState state, CellRect wholeMap)
    {
        DisposeStructureBatch(state);
        for (int i = 0; i < context.StructureCount; i++)
        {
            ULS_GroupDrawStructure item = context.StructureAt(i);
            if (state.bakes.TryGetValue(item.structure, out ULS_IsoRimLiftBake.Baked baked) && baked != null &&
                ULS_GroupLiftDraw.ThingDrawable(context.map, item.structure.def, item.drawCell, item.drawBounds,
                    wholeMap))
            {
                (Forms.For(item.structure.def).form == Form3D.Block ? blockBakeScratch : modelBakeScratch).Add(baked);
            }
        }

        ULS_IsoRimLiftBake.MergeByMaterial(blockBakeScratch, state.blockBatch);
        ULS_IsoRimLiftBake.MergeByMaterial(modelBakeScratch, state.modelBatch);
        blockBakeScratch.Clear();
        modelBakeScratch.Clear();
    }

    private static void DrawBatch(List<(Mesh mesh, Material material)> batch, Matrix4x4 matrix)
    {
        foreach ((Mesh mesh, Material material) in batch)
        {
            ULS_IsoRimLiftBake.DrawPart(mesh, matrix, material);
        }
    }

    private static void DisposeStructureBatch(RunState state)
    {
        foreach ((Mesh mesh, Material _) in state.blockBatch)
        {
            mesh.Dispose();
        }

        foreach ((Mesh mesh, Material _) in state.modelBatch)
        {
            mesh.Dispose();
        }

        state.blockBatch.Clear();
        state.modelBatch.Clear();
        state.batchKey = 0UL;
    }

    internal override void DrawStructureBody(ULS_GroupDrawContext context, ULS_GroupDrawStructure item,
        ULS_ShaftBounds bounds)
    {
        using Lift lift = new(StructureLift(context, item.structure));
        ULS_IsoRimLiftBake.Baked baked = BakedFor(context, item.structure);
        if (baked == null)
        {
            base.DrawStructureBody(context, item, bounds);
            return;
        }

        if (!item.structure.def.seeThroughFog && context.map.fogGrid.IsFogged(item.drawCell))
        {
            return;
        }

        Patch_IsoRimFlameLift.DrawStaged(context.map, item.structure, item.drawCell, item.drawRot,
            context.motion.offset);
        ULS_IsoRimTurretTop.DrawStaged(context.map, context.run, item.structure, item.drawCell, item.drawRot,
            context.motion.offset);
    }

    private float CarriedLift(ULS_GroupDrawContext context)
    {
        return RunLift(context) + ULS_IsoRimPlateSurface.Thickness(covered: false);
    }

    private float StructureLift(ULS_GroupDrawContext context, Building structure)
    {
        return Forms.For(structure.def).form switch
        {
            Form3D.Block => 0f,
            Form3D.Ground => RunLift(context),
            _ => CarriedLift(context)
        };
    }

    private ULS_IsoRimLiftBake.Baked BakedFor(ULS_GroupDrawContext context, Thing structure)
    {
        return states.TryGetValue(context.run, out RunState state) &&
               state.bakes.TryGetValue(structure, out ULS_IsoRimLiftBake.Baked baked)
            ? baked
            : null;
    }

    internal override void DrawContactShadow(ULS_GroupDrawContext context, ULS_GroupDrawStructure item,
        ULS_ShaftBounds bounds)
    {
    }

    internal override void EmitDust(Map map, ULS_GroupLiftRun run, List<CellRect> units, ULS_LiftDustKind kind,
        float? sinkFraction)
    {
        if (sinkFraction >= 1f)
        {
            base.EmitDust(map, run, units, kind, sinkFraction);
            return;
        }

        float visible01;
        if (sinkFraction is float fraction)
        {
            visible01 = 1f - fraction * (1f - Lowered);
        }
        else if (!run.TryGetStructureVisible01(out visible01))
        {
            return;
        }

        float platformTop = states.TryGetValue(run, out RunState state) ? state.platformTop : 0f;
        float height = MathF.Min(0f, platformTop - CurveOf(run).Drop(visible01));
        bool settling = kind == ULS_LiftDustKind.End;
        float platformRise = settling ? 0f : PlatformRiseSpeed(run);
        float maxLife = !settling && run.direction == ULS_LiftDirection.Lowering
            ? run.RemainingTicks(Find.TickManager.TicksGame) / (float)GenTicks.TicksPerRealSecond
            : float.PositiveInfinity;
        ULS_LiftDust.EmitInShaft(map, run.groupId, units, kind, DustInset, DustRiseScale, maxLife,
            (spawn, rise, size) => Emitters.Raise(spawn, settling ? MathF.Max(height, size * 0.5f) : height,
                rise + platformRise, ULS_FleckDefOf.ULS_LiftDustPuff));
    }

    private float PlatformRiseSpeed(ULS_GroupLiftRun run)
    {
        int now = Find.TickManager.TicksGame;
        ULS_GroupSinkCurve curve = CurveOf(run);
        float climb = curve.Drop(run.StructureVisible01(now)) - curve.Drop(run.StructureVisible01(now + 1));
        return MathF.Max(0f, climb * GenTicks.TicksPerRealSecond);
    }

    internal override void DrawContactShadowBatch(ULS_GroupDrawContext context, CellRect viewRect)
    {
    }

    internal override bool TryDrawPlatformContent(ULS_GroupDrawContext context, Thing thing, IntVec3 rootCell, Rot4 rot)
    {
        if (!states.TryGetValue(context.run, out RunState state))
        {
            return false;
        }

        if (!state.bakes.TryGetValue(thing, out ULS_IsoRimLiftBake.Baked baked) || baked == null)
        {
            return context.run.contentInContainer && TryDrawLiveItemInContainer(context, state, thing, rootCell, rot);
        }

        if (thing.def.seeThroughFog || !context.map.fogGrid.IsFogged(rootCell))
        {
            baked.Draw(context.motion.offset);
            Patch_IsoRimFlameLift.DrawStaged(context.map, thing, rootCell, rot, context.motion.offset);
        }

        return true;
    }

    private static bool TryDrawLiveItemInContainer(ULS_GroupDrawContext context, RunState state, Thing thing, IntVec3 rootCell,
        Rot4 rot)
    {
        if (thing.Spawned || !LiveItems.Is(thing.def) || !ULS_IsoRimLiftBake.CanStage())
        {
            return false;
        }

        if (!thing.def.seeThroughFog && context.map.fogGrid.IsFogged(rootCell))
        {
            return true;
        }

        ULS_IsoRimLiftBake.StagedThing staged = default;
        bool posed = false;
        try
        {
            staged = ULS_IsoRimLiftBake.StagePose(context.map, thing, rootCell, rot);
            posed = true;
            float baseFix = state.liveBases.TryGetValue(thing, out float recorded)
                ? recorded - Forms.BaseUnder(thing, storageOnly: true)
                : 0f;
            Vector3 lift = new Vector3(0f, (ULS_IsoRimCompat.DrawLift + baseFix) / View3D.Squash, 0f);
            using (new FloorScope(Matrix4x4.Translate(context.motion.offset + lift)))
            {
                return LiveItems.Draw(thing);
            }
        }
        finally
        {
            if (posed)
            {
                ULS_IsoRimLiftBake.UnstagePose(staged);
            }
        }
    }

    internal override void DrawLoweredPawn(in ULS_PlatformPawnDraw.LoweredDraw lowered)
    {
        Pawn pawn = lowered.pawn;
        Matrix4x4 deck = AboveViewFloor() *
                         Matrix4x4.Translate(new Vector3(0f, ULS_IsoRimCompat.DrawLift / View3D.Squash, 0f));
        if (ULS_LoweredThingWorker.For(pawn).SelfDrawn)
        {
            using (new FloorScope(deck))
            {
                base.DrawLoweredPawn(lowered);
            }

            return;
        }

        if (pawn.IsHiddenFromPlayer() || !ULS_PlatformPawnDraw.TryGet(pawn, out ULS_PlatformPawnDraw.Entry entry))
        {
            return;
        }

        if (!TryReplayFrozen(pawn, entry.Displacement + lowered.lunge))
        {
            using (new FloorScope(Matrix4x4.Translate(entry.ViewOffset) * deck))
            {
                Patch_IsoRimFigureShadowSink.LoweredPlate = ULS_IsoRimPlateSurface.Thickness(covered: false);
                try
                {
                    pawn.Drawer.renderer.RenderPawnAt(lowered.cell.ToVector3Shifted() + lowered.lunge + entry.Offset,
                        neverAimWeapon: true);
                }
                finally
                {
                    Patch_IsoRimFigureShadowSink.LoweredPlate = 0f;
                }
            }
        }

        ULS_PlatformPawnDraw.Push(pawn, noClip: false);
        try
        {
            ULS_PlatformShieldDraw.DrawBuiltIn(pawn, lowered.record, lowered.cell.ToVector3Shifted() + lowered.lunge);
        }
        finally
        {
            ULS_PlatformPawnDraw.Pop();
        }
    }

    private bool TryReplayFrozen(Pawn pawn, Vector3 offset)
    {
        if (!ULS_MeshDraw.AnchorAboveView)
        {
            return figureFreeze.TryReplay(pawn, offset);
        }

        using (new FloorScope(AboveViewFloor()))
        {
            return figureFreeze.TryReplay(pawn, offset);
        }
    }

    internal override bool DrawsAboveView(ULS_GroupDrawContext context)
    {
        if (!Floors.On)
        {
            return false;
        }

        int k = Floors.FloorOfRow(context.members[0].Position.z);
        return k >= 1 && k == Floors.PointerTop + 1 && !Floors.Shown(k);
    }

    internal static Matrix4x4 AboveViewFloor()
    {
        if (!ULS_MeshDraw.AnchorAboveView)
        {
            return Matrix4x4.identity;
        }

        Floors.RowMatrix(ULS_MeshDraw.AnchorRow, out Matrix4x4 floor);
        return floor;
    }

    internal override void DrawSettled(Map map, ULS_ControllerGroupMapComponent groupComp, CellRect viewRect)
    {
        figureFreeze.Prune();
        Func<Map, IntVec3, bool, IntVec3> stacked = ULS_FloorCompatHooks.StackedCell;
        int k = Floors.PointerTop + 1;
        if (stacked == null || !Floors.On || k < 1 || Floors.Shown(k))
        {
            return;
        }

        foreach (Building_LiftController controller in groupComp.GetAllControllers())
        {
            if (Floors.FloorOfRow(controller.Position.z) != k || !ULS_IsoRimLoweredPrint.Shows(controller))
            {
                continue;
            }

            IntVec3 below = stacked(map, controller.Position, false);
            if (below.IsValid)
            {
                DrawSettledPawns(map, controller, below.z - controller.Position.z, viewRect);
            }
        }
    }

    private void DrawSettledPawns(Map map, Building_LiftController controller, int rowShift, CellRect viewRect)
    {
        IntVec3 cell = controller.Position;
        var displacement = new Vector3(0f, -RestPlatformDepth(controller) / View3D.Squash, 0f);
        float lift = DeckLift(map, cell) + ULS_IsoRimPlateSurface.Thickness(covered: false);
        using var anchor = new ULS_DrawAnchorScope(cell);
        using var aboveView = new ULS_AnchorAboveViewScope(true);
        settledRecordScratch.Clear();
        ULS_ControllerContainers.RecordsAnchoredAt(map, cell, settledRecordScratch);
        try
        {
            foreach (ULS_LoweredRecord record in settledRecordScratch)
            {
                DrawSettledPawn(map, record.thing, ULS_LoweredPlacement.Anchor(record), ULS_LoweredPlacement.Footprint(record),
                    rowShift, viewRect, displacement, lift);
            }
        }
        finally
        {
            settledRecordScratch.Clear();
        }
    }

    private void DrawSettledPawn(Map map, Thing thing, IntVec3 cell, CellRect footprint, int rowShift, CellRect viewRect,
        Vector3 displacement, float lift)
    {
        Pawn pawn = thing as Pawn ?? (thing as Corpse)?.InnerPawn;
        if (pawn == null || pawn.IsHiddenFromPlayer() || ULS_LoweredThingWorker.For(thing).SelfDrawn ||
            !ULS_GroupLiftDraw.ThingDrawable(map, thing.def, cell, footprint.MovedBy(0, rowShift), viewRect))
        {
            return;
        }

        if (TryReplayFrozen(pawn, displacement))
        {
            return;
        }

        Matrix4x4 deck = AboveViewFloor() * Matrix4x4.Translate(new Vector3(0f, lift / View3D.Squash, 0f));
        using (new FloorScope(Matrix4x4.Translate(displacement) * deck))
        {
            Patch_IsoRimFigureShadowSink.LoweredPlate = ULS_IsoRimPlateSurface.Thickness(covered: false);
            try
            {
                pawn.Drawer.renderer.RenderPawnAt(cell.ToVector3Shifted(), neverAimWeapon: true);
            }
            finally
            {
                Patch_IsoRimFigureShadowSink.LoweredPlate = 0f;
            }
        }
    }

    internal override void DrawMapSideRidersAboveView(ULS_GroupDrawContext context)
    {
        Map map = context.map;
        CellRect wholeMap = CellRect.WholeMap(map);
        Matrix4x4 floor = AboveViewFloor();
        ULS_PlatformPawnDraw.RidersOf(context.run, riderScratch);
        try
        {
            foreach (Thing thing in riderScratch)
            {
                if (!thing.Spawned || thing.Map != map || thing is Pawn pawn && pawn.IsHiddenFromPlayer() ||
                    !ULS_GroupLiftDraw.ThingDrawable(map, thing.def, thing.Position, thing.OccupiedRect(), wholeMap))
                {
                    continue;
                }

                using (new FloorScope(floor * Floors.ExtraMatrix(thing)))
                {
                    thing.DrawNowAt(thing.DrawPos);
                }
            }
        }
        finally
        {
            riderScratch.Clear();
        }

        if (context.run.contentInContainer)
        {
            return;
        }

        IReadOnlyList<ULS_PlatformContentItem> items = context.PlatformContent();
        for (int i = 0; i < items.Count; i++)
        {
            Thing thing = items[i].thing;
            if (!thing.Spawned || !ULS_PlatformContentDraw.DrawsDynamicOnMap(thing) ||
                !ULS_GroupLiftDraw.ThingDrawable(map, thing.def, thing.Position, thing.OccupiedRect(), wholeMap))
            {
                continue;
            }

            bool pushed = ULS_PlatformContentDraw.PushMapSideScope(thing, context.run);
            try
            {
                using (new FloorScope(floor * Floors.ExtraMatrix(thing)))
                {
                    thing.DrawNowAt(thing.DrawPos);
                }
            }
            finally
            {
                if (pushed)
                {
                    ULS_PlatformPawnDraw.Pop();
                }
            }
        }
    }

    internal override Material PlatformMaterial(Material material)
    {
        if (material.renderQueue <= PlatformQueue)
        {
            return material;
        }

        if (!platformMaterials.TryGetValue(material, out Material early))
        {
            early = new Material(material) { renderQueue = PlatformQueue + ULS_Materials.ControllerRank(material) };
            platformMaterials[material] = early;
        }

        return early;
    }

    internal override Material PlatformLightMark(Material submitted)
    {
        return LitMark.MarkOf(submitted);
    }

    internal override bool RestPrintAtZero => View3D.Active;

    internal override bool TryBeginThingPrint(SectionLayer layer, Thing thing)
    {
        return Bridges.BeginPrint(layer, thing);
    }

    internal override void EndThingPrint()
    {
        Bridges.EndPrint();
    }

    internal override bool TryPrintControllerModel(SectionLayer layer, Building_LiftController controller,
        IntVec3 cell, in ULS_ControllerFrame.CellPrint print)
    {
        if (!ULS_IsoRimControllerModel.Applies(controller, print.shaftOpen))
        {
            return false;
        }

        Map map = controller.Map;
        Func<IntVec3, bool> raised = neighbor => RaisedDeck.IsRaised(map, neighbor);
        bool deck = RaisedDeck.IsRaised(map, cell);
        ULS_IsoRimControllerModel.PrintCell(layer, controller, cell, print, deck ? raised : null, deck ? null : raised);
        return true;
    }

    internal override bool TryPrintControllerModelGlow(SectionLayer layer, Building_LiftController controller,
        IntVec3 cell, in ULS_ControllerFrame.CellPrint print)
    {
        if (!ULS_IsoRimControllerModel.Applies(controller, print.shaftOpen))
        {
            return false;
        }

        Map map = controller.Map;
        Func<IntVec3, bool> raised = neighbor => RaisedDeck.IsRaised(map, neighbor);
        bool deck = RaisedDeck.IsRaised(map, cell);
        ULS_IsoRimControllerModel.PrintCellGlow(layer, controller, cell, print, deck ? raised : null,
            deck ? null : raised, buried: true);
        return true;
    }

    internal override bool TryGetControllerModelTops(Building_LiftController controller, out ControllerModelTops tops)
    {
        tops = default;
        Map map = controller.Map;
        int groupId = controller.ControllerGroupId;
        if (!ULS_IsoRimTakeover.StaticModelView || map == null || groupId < 1)
        {
            return false;
        }

        bool inFlight = ULS_ControllerPaint.Of(controller).InFlight;
        if (!ULS_IsoRimControllerModel.Applies(controller, inFlight && !controller.IsInPillarSegment))
        {
            return false;
        }

        tops = ULS_IsoRimControllerModel.Tops(inFlight || controller.PresentedPhase != ULS_LiftPhase.Raised);
        return true;
    }

    internal override bool TryAppendCoverStrips(Building_LiftController controller, IntVec3 cell,
        in ULS_ControllerCoverMesh.Sink sink, in ULS_ControllerCoverMesh.CellInput input,
        ReadOnlySpan<ULS_ControllerFrame.CornerKind> corners, float lift)
    {
        if (!TryGetControllerModelTops(controller, out _))
        {
            return false;
        }

        Map map = controller.Map;
        Func<IntVec3, bool> raised = neighbor => RaisedDeck.IsRaised(map, neighbor);
        bool deck = RaisedDeck.IsRaised(map, cell);
        ULS_IsoRimControllerModel.AppendCoverStrips(sink, input, controller, cell, corners, lift,
            deck ? raised : null, deck ? null : raised);
        return true;
    }

    internal override bool PrefersSoftBandGlow => View3D.Active;

    internal override bool DrawsFlatDeckSides => !ULS_IsoRimTakeover.StaticModelView;

    internal override Material OverWaterMaterial(Material material)
    {
        if (!View3D.Active || !ULS_Materials.InControllerQueues(material))
        {
            return material;
        }

        if (!overWaterMaterials.TryGetValue(material, out Material late))
        {
            late = new Material(material) { renderQueue = OverWaterQueue + ULS_Materials.ControllerRank(material) };
            overWaterMaterials[material] = late;
        }

        return late;
    }

    internal override void Prepare(ULS_GroupLiftRun run, float visible01)
    {
        if (prunedFrame != RealTime.frameCount)
        {
            prunedFrame = RealTime.frameCount;
            PruneSettled();
        }

        figureFreeze.Prune();
        if (!states.TryGetValue(run, out RunState state))
        {
            state = new RunState();
            states[run] = state;
        }

        run.CollectDrawStructures(structureScratch);
        for (int i = 0; i < structureScratch.Count; i++)
        {
            Building structure = structureScratch[i];
            if (structure.Spawned)
            {
                if (!state.bakes.ContainsKey(structure))
                {
                    state.bakes[structure] = ULS_IsoRimLiftBake.TryBake(run, structure);
                }
            }

            if (!state.heights.ContainsKey(structure))
            {
                state.heights[structure] = HeightOf(structure);
            }
        }

        ULS_PlatformContentDraw.CollectContent(run, contentScratch);
        for (int i = 0; i < contentScratch.Count; i++)
        {
            Thing thing = contentScratch[i].thing;
            if (thing.Spawned && !state.bakes.ContainsKey(thing))
            {
                BakeContent(run, state, thing);
            }
        }

        BakeContainerSide(run, state);
        contentScratch.Clear();

        float need = Need(run, state.heights);
        if (need > state.dmax)
        {
            state.curve = state.curve.Raised(need / (1f - Lowered), visible01);
            state.dmax = need;
            DirtyShaftFixtures(run);
        }

        structureScratch.Clear();
        if (ScreenShadowsTracked)
        {
            DirtyScreenShadowBand(run, state);
        }
    }

    private static void BakeContent(ULS_GroupLiftRun run, RunState state, Thing thing, ULS_LoweredRecord record = null)
    {
        bool bakes = ULS_IsoRimLiftBake.BakesModel(thing);
        state.bakes[thing] = bakes ? ULS_IsoRimLiftBake.TryBake(run, thing, record) : null;
        state.heights[thing] = bakes ? HeightOf(thing) : 0f;
        if (LiveItems.Is(thing.def))
        {
            state.liveBases[thing] = Forms.BaseUnder(thing, storageOnly: true);
        }
    }

    private void BakeContainerSide(ULS_GroupLiftRun run, RunState state)
    {
        bool pending = false;
        Map map = null;
        for (int i = 0; i < structureScratch.Count; i++)
        {
            Building structure = structureScratch[i];
            map ??= structure.MapHeld;
            pending |= !structure.Spawned && !state.bakes.ContainsKey(structure);
            if (!structure.Spawned && run.TryGetStructureDrawPose(structure, out IntVec3 cell, out Rot4 rot))
            {
                placementScratch.Add(new ULS_IsoRimLiftBake.Placement(structure, cell, rot));
            }
        }

        for (int i = 0; i < contentScratch.Count; i++)
        {
            ULS_PlatformContentItem item = contentScratch[i];
            map ??= item.thing.MapHeld;
            if (!item.thing.Spawned)
            {
                pending |= !state.bakes.ContainsKey(item.thing) || NeedsCapture(item.thing);
                placementScratch.Add(new ULS_IsoRimLiftBake.Placement(item.thing, item.rootCell, item.rot));
            }
        }

        if (!pending || map == null || !ULS_IsoRimLiftBake.CanStage())
        {
            placementScratch.Clear();
            return;
        }

        try
        {
            ULS_IsoRimLiftBake.Stage(map, placementScratch, stagedScratch);
            placementScratch.Clear();
            foreach (ULS_IsoRimLiftBake.StagedThing staged in stagedScratch)
            {
                if (state.bakes.ContainsKey(staged.thing))
                {
                    continue;
                }

                if (staged.thing is Building structure && run.structureRecords.ContainsKey(structure))
                {
                    state.bakes[structure] = ULS_IsoRimLiftBake.TryBake(run, structure);
                }
                else
                {
                    BakeContent(run, state, staged.thing, ContentRecordOf(staged.thing));
                }
            }

            foreach (ULS_IsoRimLiftBake.StagedThing staged in stagedScratch)
            {
                if (NeedsCapture(staged.thing))
                {
                    ULS_PlatformContentDraw.CapturePrint(staged.thing);
                }
            }
        }
        finally
        {
            ULS_IsoRimLiftBake.Unstage(map, stagedScratch);
        }
    }

    private static bool NeedsCapture(Thing thing)
    {
        Form3D form = Forms.For(thing).form;
        return form is Form3D.Extruded or Form3D.Worn && !ULS_IsoRimLiftBake.BakesModel(thing) &&
               !ULS_PlatformContentDraw.DrawsDynamicInContainer(thing) && !ULS_PlatformContentDraw.HasCapturedPrint(thing);
    }

    private ULS_LoweredRecord ContentRecordOf(Thing thing)
    {
        for (int i = 0; i < contentScratch.Count; i++)
        {
            if (contentScratch[i].thing == thing)
            {
                return contentScratch[i].record;
            }
        }

        return null;
    }

    internal override float DrawVisible01(ULS_GroupLiftRun run, float raw)
    {
        return raw;
    }

    internal override ULS_PlatformMotion Motion(ULS_GroupLiftRun run, float visible01)
    {
        float drop = CurveOf(run).Drop(visible01);
        return new ULS_PlatformMotion(new Vector3(0f, -drop / View3D.Squash, 0f), southSink: false, shaftClip: false,
            viewCarriesPawns: true);
    }

    internal override float PlatformWellDepth(ULS_GroupLiftRun run, float visible01)
    {
        return CurveOf(run).Drop(visible01);
    }

    internal float PlatformDepthCells(ULS_GroupLiftRun run)
    {
        if (!run.TryGetDrawVisible01(this, out float raw))
        {
            return 0f;
        }

        float drop = PlatformWellDepth(run, ULS_LiftClipRenderer.Visible01ForStep(ULS_LiftClipRenderer.StepFor(raw)));
        float lift = 0f;
        run.CollectDrawMembers(memberScratch);
        foreach (Building_LiftController member in memberScratch)
        {
            if (RaisedDeck.IsRaised(member.Map, member.Position))
            {
                lift = Bridges.Deck;
                break;
            }
        }

        memberScratch.Clear();
        return Math.Max(0f, drop - lift);
    }

    internal override float SunShadow01(ULS_GroupLiftRun run, Building_LiftController member, float visible01)
    {
        Building structure = ULS_MapComps.TryGet(member.Map, out ULS_ControllerGroupMapComponent groupComp, out _)
            ? groupComp.StructureFor(member)
            : null;
        if (structure?.def == null)
        {
            return 0f;
        }

        float height = HeightFor(run, structure);
        if (!(height > 0f))
        {
            return 0f;
        }

        return Math.Clamp((height - CurveOf(run).Drop(visible01)) / height, 0f, 1f);
    }

    internal override ULS_LiftShadowParts ShadowParts(ULS_GroupLiftRun run)
    {
        return ULS_LiftShadowParts.Outside | ULS_LiftShadowParts.TallerNeighborStrips;
    }

    internal override Material ShaftFloorAtlas => null;

    internal float ScreenShadowHeight(ULS_GroupLiftRun run, float builtHeight)
    {
        if (!run.TryGetStructureVisible01(out float visible01))
        {
            return 0f;
        }

        return Math.Max(0f, builtHeight - CurveOf(run).Drop(visible01));
    }

    internal float StructureTopAt(ULS_GroupDrawContext context, Building structure)
    {
        return StructureLift(context, structure) + HeightFor(context.run, structure) -
               CurveOf(context.run).Drop(context.visible01);
    }

    internal override void DrawLoweredBuildingGhost(Building_LiftController controller, Building lowered, IntVec3 cell,
        Rot4 rot, LinkDirections? linkSet)
    {
        if (!loweredGhost.TryDraw(controller, lowered, cell, rot))
        {
            base.DrawLoweredBuildingGhost(controller, lowered, cell, rot, linkSet);
        }
    }

    internal override void DrawLoweredContentGhost(Building_LiftController controller, Thing thing, IntVec3 rootCell,
        Rot4 rot, in ULS_ContentDrawPose pose)
    {
        if (!contentGhost.TryDraw(controller, thing, rootCell, rot, pose))
        {
            base.DrawLoweredContentGhost(controller, thing, rootCell, rot, pose);
        }
    }

    internal ULS_IsoRimGhostBake GhostBakeForProbe => ghostBake;

    internal override void ForgetMap(Map map)
    {
        ghostBake.ForgetMap(map);
    }

    internal override void ClearCaches()
    {
        foreach (RunState state in states.Values)
        {
            DisposeState(state);
        }

        states.Clear();
        Index.Clear();
        ShaftMask.ClearCaches();
        foreach (Material early in platformMaterials.Values)
        {
            UnityEngine.Object.Destroy(early);
        }

        platformMaterials.Clear();
        LitMark.ClearCaches();
        SkyPlane.ClearCaches();
        figureFreeze.ClearCaches();
        PillarRiderShotsForProbe.Clear();
    }

    internal override bool CachesEmpty =>
        states.Count == 0 && Index.IsEmpty &&
        ShaftMask.CachesEmpty && platformMaterials.Count == 0 && LitMark.CachesEmpty &&
        SkyPlane.CachesEmpty && figureFreeze.CachesEmpty && PillarRiderShotsForProbe.Count == 0;

    internal override void ClearPersistentCaches()
    {
        loweredGhost.ClearCaches();
        ghostBake.ClearCaches();
        foreach (Material late in overWaterMaterials.Values)
        {
            UnityEngine.Object.Destroy(late);
        }

        overWaterMaterials.Clear();
        RaisedDeck.ClearCaches();
        cutSubstituted.Clear();
        ULS_IsoRimOverhang.Clear();
        RuinPits.ClearCaches();
        PitPrintSink.ClearCaches();
        PlateSurface.ClearCaches();
        HalfOpenWalk.ClearCaches();
        ULS_IsoRimWallColumn.ClearFloorsWatch();
        figureFreeze.ClearPersistentCaches();
    }

    internal override bool PersistentCachesEmpty =>
        loweredGhost.CachesEmpty && ghostBake.CachesEmpty && overWaterMaterials.Count == 0 && RaisedDeck.CachesEmpty &&
        cutSubstituted.Count == 0 && ULS_IsoRimOverhang.IsEmpty && RuinPits.CachesEmpty && PitPrintSink.CachesEmpty && PlateSurface.CachesEmpty &&
        HalfOpenWalk.CachesEmpty && ULS_IsoRimWallColumn.FloorsWatchEmpty && figureFreeze.PersistentCachesEmpty;

    internal ULS_GroupSinkCurve CurveOf(ULS_GroupLiftRun run)
    {
        if (states.TryGetValue(run, out RunState state) && state.curve.IsDetermined)
        {
            return state.curve;
        }

        Dictionary<Thing, float> heights = new Dictionary<Thing, float>();
        List<Building> structures = new List<Building>();
        run.CollectDrawStructures(structures);
        foreach (Building structure in structures)
        {
            heights[structure] = HeightOf(structure);
        }

        return new ULS_GroupSinkCurve(Need(run, heights) / (1f - Lowered), 1f, 0f);
    }

    internal float ShaftDepth(ULS_GroupLiftRun run)
    {
        return CurveOf(run).Drop(ULS_LiftClipRenderer.LoweredLevel);
    }

    private static float Need(ULS_GroupLiftRun run, Dictionary<Thing, float> heights)
    {
        float tallest = 0f;
        foreach (float height in heights.Values)
        {
            tallest = Math.Max(tallest, height);
        }

        float flat = ULS_LiftClipRenderer.GroupSinkCurve(run).Drop(Lowered);
        return CapToStorey(run, Math.Max(tallest, flat) + Clearance);
    }

    private const float StoreyCapInset = 0.02f;

    [ULS_ScratchBuffer]
    private static readonly List<Building_LiftController> capMemberScratch = new();

    private static float CapToStorey(ULS_GroupLiftRun run, float need)
    {
        if (!Floors.On)
        {
            return need;
        }

        run.CollectDrawMembers(capMemberScratch);
        try
        {
            Building_LiftController first = capMemberScratch.Count > 0 ? capMemberScratch[0] : null;
            if (first == null || Floors.FloorOfRow(first.Position.z) <= 0)
            {
                return need;
            }

            if (run.direction == ULS_LiftDirection.Raising)
            {
                foreach (Building_LiftController member in capMemberScratch)
                {
                    need = Math.Max(need, RestPlatformDepth(member));
                }
            }

            return Math.Min(need, UpperShaftDepth(first.Map, first.Position));
        }
        finally
        {
            capMemberScratch.Clear();
        }
    }

    internal static float UpperShaftDepth(Map map, IntVec3 upperCell)
    {
        Func<Map, IntVec3, bool, IntVec3> stacked = ULS_FloorCompatHooks.StackedCell ??
                                                     throw new InvalidOperationException(
                                                         ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_IsoRim_UpperShaftNoFloorHook"));
        Floors.ColumnFloor(map, upperCell, out float upper, out _);
        Floors.ColumnFloor(map, stacked(map, upperCell, false), out float lower, out _);
        return upper - lower + Clearance - StoreyCapInset;
    }

    internal static float RestPlatformDepth(Building_LiftController controller)
    {
        float cap = UpperShaftDepth(controller.Map, controller.Position);
        return controller.restPlatformDepth >= 0f ? Math.Min(controller.restPlatformDepth, cap) : cap;
    }

    internal override float SettledPlatformDepth(ULS_GroupLiftRun run)
    {
        return ShaftDepth(run);
    }

    private float HeightFor(ULS_GroupLiftRun run, Building structure)
    {
        return states.TryGetValue(run, out RunState state) && state.heights.TryGetValue(structure, out float height)
            ? height
            : HeightOf(structure);
    }

    internal static float HeightOf(Thing thing)
    {
        if (thing is Building_Door && ULS_IsoRimRuinPits.DoorShows3D(thing.def))
        {
            return View3D.WallHeight;
        }

        ThingForm form = Forms.For(thing.def);
        if (form.form == Form3D.Block)
        {
            return form.height;
        }

        if (form.form != Form3D.Model || form.model is not { HasModel: true })
        {
            return 0f;
        }

        return WallMount.Is(thing.def)
            ? WallMount.TopOf(thing)
            : ULS_IsoRimLiftBake.BaseHeight(thing) + form.model.DrawnHeight(thing.def);
    }

    private static bool ScreenShadowsTracked =>
        SunShadowsSS.ReplacesGround && !Patch_IsoRimShadowHeightsLift.Fallback.Missing;

    internal void DirtyScreenShadows()
    {
        if (!ScreenShadowsTracked)
        {
            return;
        }

        foreach (KeyValuePair<ULS_GroupLiftRun, RunState> pair in states)
        {
            DirtyScreenShadowBand(pair.Key, pair.Value);
        }
    }

    private void DirtyScreenShadowBand(ULS_GroupLiftRun run, RunState state)
    {
        if (run.settled || !run.TryGetDrawVisible01(this, out float raw))
        {
            return;
        }

        float visible01 = ULS_LiftClipRenderer.Visible01ForStep(ULS_LiftClipRenderer.StepFor(raw));
        int band = (int)MathF.Round(state.curve.Drop(visible01) / ScreenShadowBandStep);
        if (band == state.screenShadowBand)
        {
            return;
        }

        state.screenShadowBand = band;
        run.CollectDrawStructures(screenShadowScratch);
        foreach (Building structure in screenShadowScratch)
        {
            if (structure.Spawned)
            {
                ShadowHeights.Dirty(structure.Map, structure.OccupiedRect());
            }
        }

        screenShadowScratch.Clear();
    }

    internal override void DirtyShaftFixtures(ULS_GroupLiftRun run)
    {
        run.CollectDrawMembers(loweredDirtyScratch);
        foreach (Building_LiftController member in loweredDirtyScratch)
        {
            ULS_IsoRimWallColumn.DirtyLowered(member);
        }

        loweredDirtyScratch.Clear();
        if (!View3D.Ready || !Accepts(run) && !states.ContainsKey(run))
        {
            return;
        }

        ShaftFixtures.DirtyRun(run);
    }

    internal override void LoweredChanged(Building_LiftController controller)
    {
        ULS_IsoRimWallColumn.DirtyLowered(controller);
    }
    internal override bool TakesRuinCell(Map map, IntVec3 cell)
    {
        return View3D.Active && RuinPits.IsPit(map, cell);
    }

    internal override void RuinCellsChanged(Map map, CellRect rect)
    {
        ShaftFixtures.RuinCellsChanged(map, rect);
    }

    private void PruneSettled()
    {
        foreach (KeyValuePair<ULS_GroupLiftRun, RunState> pair in states)
        {
            if (pair.Key.settled)
            {
                pruneScratch.Add(pair.Key);
            }
        }

        for (int i = 0; i < pruneScratch.Count; i++)
        {
            DisposeState(states[pruneScratch[i]]);
            states.Remove(pruneScratch[i]);
        }

        pruneScratch.Clear();
    }

    private static void DisposeState(RunState state)
    {
        foreach (ULS_IsoRimLiftBake.Baked baked in state.bakes.Values)
        {
            baked?.Dispose();
        }

        state.bakes.Clear();
        foreach (ULS_IsoRimLiftBake.Baked baked in state.riderBakes.Values)
        {
            baked?.Dispose();
        }

        state.riderBakes.Clear();
        DisposePillarModels(state);
        DisposePlatformModels(state);
        DisposeStructureBatch(state);
        DisposeWallShade(state);
        DisposeCoverClose(state);
    }

    private readonly ref struct Lift
    {
        private readonly float was;

        internal Lift(float height)
        {
            was = ULS_IsoRimCompat.DrawLift;
            ULS_IsoRimCompat.DrawLift = height;
        }

        public void Dispose()
        {
            ULS_IsoRimCompat.DrawLift = was;
        }
    }

    private readonly ref struct FloorScope
    {
        private readonly bool floorWas;
        private readonly Matrix4x4 matrixWas;

        internal FloorScope(Matrix4x4 matrix)
        {
            floorWas = DrawHook.floor;
            matrixWas = DrawHook.floorMatrix;
            DrawHook.floor = true;
            DrawHook.floorMatrix = matrix * (floorWas ? matrixWas : Matrix4x4.identity);
        }

        public void Dispose()
        {
            DrawHook.floor = floorWas;
            DrawHook.floorMatrix = matrixWas;
        }
    }

    internal float DeckLift(Map map, IntVec3 cell)
    {
        return RaisedDeck.IsRaised(map, cell) ? Bridges.Deck : 0f;
    }

    private float RunLift(ULS_GroupDrawContext context)
    {
        foreach (Building_LiftController member in context.members)
        {
            if (RaisedDeck.IsRaised(context.map, member.Position))
            {
                return Bridges.Deck;
            }
        }

        return 0f;
    }
}
