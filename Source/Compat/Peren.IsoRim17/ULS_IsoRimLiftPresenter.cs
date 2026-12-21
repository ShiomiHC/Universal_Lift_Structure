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
    internal readonly ULS_IsoRimHoleDiff HoleDiff = new();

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

    internal readonly ULS_IsoRimPillarDraw PillarDraw;

    internal readonly ULS_IsoRimCoverDraw CoverDraw;

    internal readonly ULS_IsoRimPlatformDraw PlatformDraw;

    internal readonly ULS_IsoRimTrayPieces TrayPieces;

    private readonly ULS_IsoRimRimShade rimShade;

    internal readonly ULS_IsoRimLoweredFigures LoweredFigures;

    internal readonly ULS_IsoRimPrintCapture PrintCapture;

    internal readonly ULS_IsoRimRunBake RunBake = new();

    internal readonly Dictionary<Building, ULS_IsoRimOverhang.Entry> overhangEntries = new();

    internal readonly Dictionary<Building_Door, ULS_IsoRimDoorOverhang.Request> doorFlashRequests = new();

    internal readonly Dictionary<Map, HashSet<IntVec3>> cutSubstituted = new();

    private const int PlatformQueue = 2001;

    private const int OverWaterQueue = 3056;

    private readonly Dictionary<Material, Material> overWaterMaterials = new();

    private readonly Dictionary<Material, Material> platformMaterials = new();

    private const float ScreenShadowBandStep = 0.05f;

    private const float Lowered = ULS_LiftClipRenderer.LoweredLevel;

    private const float DustInset = 0.08f;
    private const float DustRiseScale = 1.5f;

    internal readonly Dictionary<ULS_GroupLiftRun, ULS_IsoRimRunState> states = new();

    private readonly List<ULS_GroupLiftRun> pruneScratch = new();
    private readonly List<Building> screenShadowScratch = new();
    private int prunedFrame = -1;
    private readonly List<Building_LiftController> memberScratch = new();
    private readonly List<Building_LiftController> loweredDirtyScratch = new();

    private ULS_IsoRimLiftPresenter()
    {
        loweredGhost = new ULS_IsoRimLoweredGhost(ghostBake);
        contentGhost = new ULS_IsoRimLoweredContentGhost(ghostBake, loweredGhost);
        ShaftFixtures = new ULS_IsoRimShaftFixtures(this);
        PillarDraw = new ULS_IsoRimPillarDraw(this);
        CoverDraw = new ULS_IsoRimCoverDraw(this);
        PlatformDraw = new ULS_IsoRimPlatformDraw(this);
        TrayPieces = new ULS_IsoRimTrayPieces(this);
        rimShade = new ULS_IsoRimRimShade(this);
        LoweredFigures = new ULS_IsoRimLoweredFigures(this);
        PrintCapture = new ULS_IsoRimPrintCapture(this);
    }

    internal override bool Accepts(ULS_GroupLiftRun run)
    {
        return ULS_LiftPresentation.AnimationActive(run?.owner?.map) && OwnsGround(run);
    }

    internal override bool AcceptsView(Map map)
    {
        return map == Find.CurrentMap && ULS_LiftPresentation.AnimationActive(map) && ULS_IsoRimTakeover.FrameModelView;
    }

    internal override bool OwnsGround(ULS_GroupLiftRun run)
    {
        return ULS_IsoRimTakeover.FrameModelView;
    }

    internal override void ControllerLinksChanged(Map map, IntVec3 cell)
    {
        ULS_IsoRimWallColumn.DirtyLinks(map, cell);
    }

    internal override void DrawPillarSegment(ULS_GroupDrawContext context, CellRect viewRect)
    {
        PillarDraw.DrawPillarSegment(context, viewRect);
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
        return ULS_IsoRimLiftBake.BakesContent(thing);
    }

    internal override void DrawPillarRiders(ULS_GroupDrawContext context, CellRect viewRect)
    {
        PillarDraw.DrawPillarRiders(context, viewRect);
    }

    internal ULS_IsoRimRunState StateFor(ULS_GroupLiftRun run)
    {
        if (!states.TryGetValue(run, out ULS_IsoRimRunState state))
        {
            state = new ULS_IsoRimRunState();
            states[run] = state;
        }

        return state;
    }

    internal override void DrawPlatformPlates(ULS_GroupDrawContext context, CellRect viewRect)
    {
        ULS_IsoRimRunState state = StateFor(context.run);
        state.trayRise = ULS_IsoRimSinkDepth.TrayRise(context.map, context.members[0].Position, context.platformWellDepth);
        state.platformTop = ULS_IsoRimPlateSurface.Thickness(covered: false) + state.trayRise;
        PlatformDraw.DrawPlatformModels(context, state, viewRect);
    }

    internal override bool CompressesCoverDepth => false;

    internal override void DrawCoverClose(ULS_GroupDrawContext context, CellRect viewRect)
    {
        CoverDraw.DrawCoverClose(context, viewRect);
    }

    internal override void DrawMember(ULS_GroupDrawContext context, Building_LiftController member,
        ULS_ShaftBounds bounds, CellRect viewRect)
    {
        float platformTop = states.TryGetValue(context.run, out ULS_IsoRimRunState state) ? state.platformTop : 0f;
        using (new ULS_IsoRimLiftScope(DeckLift(context.map, member.Position) + platformTop))
        {
            ULS_GroupLiftDraw.DrawPlatform(context, member, bounds, viewRect, plate: false, wallShade: false);
        }
    }

    internal override void DrawPlatformContents(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, CellRect viewRect)
    {
        PlatformDraw.DrawWallFootBatch(context, viewRect);
        using (new ULS_IsoRimLiftScope(ULS_IsoRimDraw.DrawLift))
        {
            if (!ULS_MeshDraw.AnchorAboveView)
            {
                base.DrawPlatformContents(context, bounds, viewRect);
                return;
            }

            using (new ULS_IsoRimFloorScope(ULS_IsoRimLoweredFigures.AboveViewFloor()))
            {
                base.DrawPlatformContents(context, bounds, viewRect);
            }
        }
    }

    internal override void DrawNeighborSoftShadow(ULS_GroupDrawContext context, CellRect viewRect)
    {
    }

    internal override void DrawStructureSoftShadow(ULS_GroupDrawContext context, ULS_GroupDrawStructure item,
        ULS_ShaftBounds bounds)
    {
        if (TrayPieces.BakedFor(context, item.structure) != null)
        {
            return;
        }

        using (new ULS_IsoRimLiftScope(TrayPieces.StructureLift(context, item.structure)))
        {
            base.DrawStructureSoftShadow(context, item, bounds);
        }
    }

    internal override void DrawStructureBatch(ULS_GroupDrawContext context, CellRect viewRect)
    {
        TrayPieces.DrawStructureBatch(context, viewRect);
    }

    internal override void DrawStructureBody(ULS_GroupDrawContext context, ULS_GroupDrawStructure item,
        ULS_ShaftBounds bounds)
    {
        using ULS_IsoRimLiftScope lift = new(TrayPieces.StructureLift(context, item.structure));
        ULS_IsoRimLiftBake.Baked baked = TrayPieces.BakedFor(context, item.structure);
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
        if (!ULS_IsoRimTurretTop.DrawStaged(context.map, context.run, item.structure, item.drawCell, item.drawRot,
                context.motion.offset))
        {
            ULS_LiftClipRenderer.DrawTurretTopFlat(item.structure, item.drawCell, item.drawRot, context.motion.offset);
        }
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

        float platformTop = ULS_IsoRimPlateSurface.Thickness(covered: false);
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
        rimShade.Draw(context, viewRect);
    }

    internal override bool TryDrawPlatformContent(ULS_GroupDrawContext context, Thing thing, IntVec3 rootCell, Rot4 rot)
    {
        return TrayPieces.TryDrawPlatformContent(context, thing, rootCell, rot);
    }

    internal override void DrawLoweredPawn(in ULS_PlatformPawnDraw.LoweredDraw lowered)
    {
        using ULS_IsoRimLiftScope lift = new(TrayPieces.CarriedLift(lowered.thing.MapHeld, lowered.footprint));
        if (ULS_LoweredThingWorker.For(lowered.pawn).SelfDrawn)
        {
            using (new ULS_IsoRimFloorScope(ULS_IsoRimLoweredFigures.DeckFloor()))
            {
                base.DrawLoweredPawn(lowered);
            }

            return;
        }

        LoweredFigures.DrawLoweredPawn(lowered);
    }

    internal override bool DrawsAboveView(ULS_GroupDrawContext context)
    {
        return ULS_IsoRimLoweredFigures.AboveViewRow(context.members[0].Position.z);
    }

    internal override bool PreparesOffView => true;

    internal override int ViewRowShift(ULS_GroupLiftRun run)
    {
        return LoweredFigures.ViewRowShift(run);
    }

    internal override void DrawSettled(Map map, ULS_ControllerGroupMapComponent groupComp, CellRect viewRect)
    {
        LoweredFigures.DrawSettled(map, groupComp, viewRect);
    }

    internal override void DrawMapSideRidersAboveView(ULS_GroupDrawContext context)
    {
        LoweredFigures.DrawMapSideRidersAboveView(context);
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
        ULS_IsoRimRunState state = StateFor(run);
        RunBake.BakeMissing(run, state);
        float need = Need(run, state.heights);
        if (need > state.dmax)
        {
            state.curve = state.curve.Raised(need / (1f - Lowered), visible01);
            state.dmax = need;
            DirtyShaftFixtures(run);
        }

        if (ScreenShadowsTracked)
        {
            DirtyScreenShadowBand(run, state);
        }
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
            ? groupComp.LiftRuns.StructureFor(member)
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
        return TrayPieces.StructureLift(context, structure) + HeightFor(context.run, structure) -
               CurveOf(context.run).Drop(context.visible01);
    }

    internal override void DrawLoweredBuildingGhost(Building_LiftController controller, Building lowered, IntVec3 cell,
        Rot4 rot)
    {
        if (!loweredGhost.TryDraw(controller, lowered, cell, rot))
        {
            base.DrawLoweredBuildingGhost(controller, lowered, cell, rot);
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

    internal override void DrawLoweredPawnGhost(Building_LiftController controller, Thing thing, ULS_LoweredRecord record,
        IntVec3 cell)
    {
        if (!ULS_IsoRimLoweredGhost.GhostsReady || ULS_LoweredThingWorker.For(thing).SelfDrawn ||
            !ghostBake.TryDrawFigure(controller, thing, record, cell))
        {
            base.DrawLoweredPawnGhost(controller, thing, record, cell);
        }
    }

    internal override void ForgetMapCaches(ULS_MapForget forget)
    {
        List<ULS_GroupLiftRun> owned = new List<ULS_GroupLiftRun>();
        foreach (ULS_GroupLiftRun run in states.Keys)
        {
            if (forget.OwnsRun(run))
            {
                owned.Add(run);
            }
        }

        foreach (ULS_GroupLiftRun run in owned)
        {
            DisposeState(states[run]);
            states.Remove(run);
        }

        Index.ForgetMap(forget.map);
        ShaftMask.ForgetMap(forget);
        SkyPlane.ForgetMap(forget.map);
        figureFreeze.ForgetMapCaches(forget);
    }

    internal override void ForgetMapPersistentCaches(ULS_MapForget forget)
    {
        ghostBake.ForgetMap(forget.map);
        cutSubstituted.Remove(forget.map);
        ULS_IsoRimOverhang.ForgetMap(forget);
        PitPrintSink.ForgetMap(forget.map);
        figureFreeze.ForgetMapPersistentCaches(forget);
        ULS_IsoRimShipFlightHoles.ForgetMap(forget.map);
        HoleDiff.ForgetMap(forget.map);
    }

    internal override void ClearCaches()
    {
        foreach (ULS_IsoRimRunState state in states.Values)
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
    }

    internal override bool CachesEmpty =>
        states.Count == 0 && Index.IsEmpty &&
        ShaftMask.CachesEmpty && platformMaterials.Count == 0 && LitMark.CachesEmpty &&
        SkyPlane.CachesEmpty && figureFreeze.CachesEmpty;

    internal void OnViewSignatureChanged()
    {
        loweredGhost.ClearCaches();
        figureFreeze.ClearPersistentCaches();
        ULS_IsoRimOverhang.OnViewRegenerate();
    }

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
        HoleDiff.ClearCaches();
        cutSubstituted.Clear();
        ULS_IsoRimOverhang.Clear();
        RuinPits.ClearCaches();
        PitPrintSink.ClearCaches();
        PlateSurface.ClearCaches();
        HalfOpenWalk.ClearCaches();
        figureFreeze.ClearPersistentCaches();
    }

    internal override bool PersistentCachesEmpty =>
        loweredGhost.CachesEmpty && ghostBake.CachesEmpty && overWaterMaterials.Count == 0 && RaisedDeck.CachesEmpty &&
        cutSubstituted.Count == 0 && ULS_IsoRimOverhang.IsEmpty && RuinPits.CachesEmpty && PitPrintSink.CachesEmpty && PlateSurface.CachesEmpty &&
        HalfOpenWalk.CachesEmpty && HoleDiff.CachesEmpty && figureFreeze.PersistentCachesEmpty;

    private ULS_GroupSinkCurve CurveOf(ULS_GroupLiftRun run)
    {
        if (states.TryGetValue(run, out ULS_IsoRimRunState state) && state.curve.IsDetermined)
        {
            return state.curve;
        }

        Dictionary<Thing, float> heights = new Dictionary<Thing, float>();
        List<Building> structures = new List<Building>();
        run.CollectDrawStructures(structures);
        foreach (Building structure in structures)
        {
            heights[structure] = ULS_IsoRimSinkDepth.HeightOf(structure);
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
        return ULS_IsoRimSinkDepth.CapToStorey(run, Math.Max(tallest, flat) + ULS_IsoRimSinkDepth.Clearance);
    }

    internal override float SettledPlatformDepth(ULS_GroupLiftRun run)
    {
        return ShaftDepth(run);
    }

    private float HeightFor(ULS_GroupLiftRun run, Building structure)
    {
        return states.TryGetValue(run, out ULS_IsoRimRunState state) && state.heights.TryGetValue(structure, out float height)
            ? height
            : ULS_IsoRimSinkDepth.HeightOf(structure);
    }

    private static bool ScreenShadowsTracked => SunShadowsSS.ReplacesGround;

    private void DirtyScreenShadowBand(ULS_GroupLiftRun run, ULS_IsoRimRunState state)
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
        foreach (KeyValuePair<ULS_GroupLiftRun, ULS_IsoRimRunState> pair in states)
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

    private static void DisposeState(ULS_IsoRimRunState state)
    {
        foreach (ULS_IsoRimLiftBake.Baked baked in state.bakes.Values)
        {
            baked?.Dispose();
        }

        state.bakes.Clear();
        state.bakedLit.Clear();
        foreach (ULS_IsoRimLiftBake.Baked baked in state.riderBakes.Values)
        {
            baked?.Dispose();
        }

        state.riderBakes.Clear();
        ULS_IsoRimPillarDraw.DisposePillarModels(state);
        ULS_IsoRimPlatformDraw.DisposePlatformModels(state);
        ULS_IsoRimTrayPieces.DisposeStructureBatch(state);
        ULS_IsoRimPlatformDraw.DisposeWallShade(state);
        ULS_IsoRimRimShade.Dispose(state);
        ULS_IsoRimCoverDraw.DisposeCoverClose(state);
    }

    internal float DeckLift(Map map, IntVec3 cell)
    {
        return RaisedDeck.IsRaised(map, cell) ? Bridges.Deck : 0f;
    }
}
