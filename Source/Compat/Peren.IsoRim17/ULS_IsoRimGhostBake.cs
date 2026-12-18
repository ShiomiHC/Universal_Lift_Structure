using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimGhostBake
{
    internal enum Kind
    {
        Model,
        Tube,
        Recolor,
        Ground,
        FrameModel,
        Figure
    }

    internal readonly record struct Covering(Building thing, IntVec3 anchor, Rot4 rot);

    private readonly struct Key : IEquatable<Key>
    {
        private readonly Kind kind;
        private readonly int mapId;
        private readonly IntVec3 rootCell;
        private readonly int rot;
        private readonly int stamp;
        private readonly Thing edifice;
        private readonly int stackCount;
        private readonly Graphic graphic;
        private readonly int siblings;
        private readonly int linkMask;
        private readonly int look;

        internal Key(Kind kind, Map map, Thing thing, IntVec3 rootCell, Rot4 rot, Thing edifice, int siblings,
            in ULS_ContentDrawPose pose, int look)
        {
            this.kind = kind;
            mapId = map.uniqueID;
            this.rootCell = rootCell;
            this.rot = rot.AsInt;
            stamp = View3D.Stamp;
            this.edifice = edifice;
            stackCount = thing.stackCount;
            graphic = thing.Graphic;
            this.siblings = siblings;
            linkMask = kind == Kind.Tube ? pose.linkMask & 0xF : 0;
            this.look = look;
        }

        internal int MapId => mapId;

        public bool Equals(Key other)
        {
            return kind == other.kind && mapId == other.mapId && rootCell == other.rootCell && rot == other.rot &&
                   stamp == other.stamp && ReferenceEquals(edifice, other.edifice) &&
                   stackCount == other.stackCount && ReferenceEquals(graphic, other.graphic) &&
                   siblings == other.siblings && linkMask == other.linkMask && look == other.look;
        }

        public override bool Equals(object obj) => obj is Key other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(kind, mapId, rootCell, rot, stamp, stackCount, linkMask, look);
    }

    private sealed class Entry
    {
        internal Key key;
        internal Mesh mesh;
        internal float top;
        internal int lastFrame;
    }

    private readonly Dictionary<Thing, Entry> entries = new();
    private readonly Dictionary<Map, ULS_IsoRimLiftBake.HostLayer> hosts = new();

    private readonly Dictionary<Map, SectionLayer_ThingsGeneral> printLayers = new();
    private readonly ULS_RefreshGate sweepGate = new ULS_RefreshGate(stagger: 0x5e7);
    private int lastSweepFrame = -1;

    private readonly List<Vector3> verts = new();
    private readonly List<Color32> colors = new();
    private readonly List<int> tris = new();
    private readonly List<ULS_IsoRimLiftBake.Placement> placements = new();
    private readonly List<ULS_IsoRimLiftBake.StagedThing> staged = new();
    private readonly List<Thing> sweepScratch = new();
    private readonly List<ULS_PlatformContentItem> siblings = new();
    private readonly List<(Mesh mesh, Matrix4x4 matrix, Material material)> captured = new();
    private readonly List<Vector3> meshVerts = new();
    private readonly List<int> meshTris = new();
    private readonly List<ULS_PlatformContentItem> contentScratch = new();

    internal bool CachesEmpty => entries.Count == 0 && hosts.Count == 0 && printLayers.Count == 0;

    internal void ClearCaches()
    {
        foreach (Entry entry in entries.Values)
        {
            entry.mesh?.Dispose();
        }

        entries.Clear();
        foreach (SectionLayer layer in hosts.Values.Concat<SectionLayer>(printLayers.Values))
        {
            foreach (LayerSubMesh sub in layer.subMeshes)
            {
                sub.mesh.Dispose();
            }
        }

        hosts.Clear();
        printLayers.Clear();
    }

    internal void ForgetMap(Map map)
    {
        foreach ((Thing thing, Entry entry) in entries)
        {
            if (entry.key.MapId == map.uniqueID)
            {
                sweepScratch.Add(thing);
            }
        }

        RemoveSwept();
        if (hosts.Remove(map, out ULS_IsoRimLiftBake.HostLayer host))
        {
            RetireHost(host);
        }

        if (printLayers.Remove(map, out SectionLayer_ThingsGeneral printLayer))
        {
            RetireHost(printLayer);
        }
    }

    internal static bool TryCoveringLowered(Map map, IntVec3 cell, out Covering covering)
    {
        covering = default;
        if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
        {
            return false;
        }

        if (ULS_ControllerContainers.EdificeRecordCovering(map, cell) is { thing: Building { Destroyed: false } held } coveringRecord)
        {
            covering = new Covering(held, ULS_LoweredPlacement.Anchor(coveringRecord), ULS_LoweredPlacement.Rotation(coveringRecord));
            return true;
        }

        return false;
    }

    private int CollectSiblings(Building_LiftController controller, Map map, Thing thing, IntVec3 rootCell, Rot4 rot,
        Kind kind)
    {
        siblings.Clear();
        int hash = 0;
        if (kind == Kind.Model && Forms.For(thing).model.def.linked)
        {
            foreach (IntVec3 side in GenAdj.CellsAdjacentCardinal(rootCell, rot, thing.def.Size))
            {
                if (side.InBounds(map) && TryCoveringLowered(map, side, out Covering neighbor) && neighbor.thing != thing)
                {
                    siblings.Add(new ULS_PlatformContentItem(neighbor.thing, null, neighbor.anchor, neighbor.rot));
                    hash = Gen.HashCombineInt(hash, neighbor.thing.thingIDNumber);
                }
            }

            return hash;
        }

        if (thing.def.category != ThingCategory.Item)
        {
            return hash;
        }

        ULS_PlatformContentDraw.CollectLoweredContent(controller, map, contentScratch);
        foreach (ULS_PlatformContentItem item in contentScratch)
        {
            if (item.thing != thing && !item.thing.Destroyed && item.rootCell == rootCell &&
                item.thing.def.category == ThingCategory.Item)
            {
                siblings.Add(item);
                hash = Gen.HashCombineInt(hash, item.thing.thingIDNumber);
            }
        }

        contentScratch.Clear();
        return hash;
    }

    internal bool TryDraw(Building_LiftController controller, Thing thing, IntVec3 rootCell, Rot4 rot,
        in ULS_ContentDrawPose pose, Kind kind, out float top)
    {
        top = 0f;
        Map map = controller.Map;
        if (map == null || !ULS_IsoRimLiftBake.CanStage())
        {
            return false;
        }

        TryCoveringLowered(map, controller.Position, out Covering covering);
        int siblingHash = CollectSiblings(controller, map, thing, rootCell, rot, kind);
        if (ULS_MeshDraw.printInto is { } layer)
        {
            bool printed = Bake(map, thing, rootCell, rot, pose, kind, covering, out top);
            if (printed)
            {
                ULS_LayerPrint.PrintRaw(layer, R3DMaterials.Ghost, verts, colors, tris, Matrix4x4.identity);
            }

            ClearScratch();
            return printed;
        }

        Sweep();
        Key key = new Key(kind, map, thing, rootCell, rot, covering.thing, siblingHash, pose,
            LookOf(map, thing, rootCell, rot, kind));
        if (!entries.TryGetValue(thing, out Entry entry))
        {
            entry = new Entry();
            entries.Add(thing, entry);
            entry.key = key;
            Rebake(entry, map, thing, rootCell, rot, pose, kind, covering);
        }
        else if (!entry.key.Equals(key))
        {
            entry.key = key;
            Rebake(entry, map, thing, rootCell, rot, pose, kind, covering);
        }

        entry.lastFrame = RealTime.frameCount;
        if (entry.mesh == null)
        {
            return false;
        }

        top = entry.top;
        ULS_MeshDraw.Draw(entry.mesh, Matrix4x4.identity, R3DMaterials.Ghost, ULS_ClipBuffer.None);
        return true;
    }

    internal bool TryDrawFigure(Building_LiftController controller, Thing thing, ULS_LoweredRecord record, IntVec3 cell)
    {
        Pawn pawn = thing as Pawn ?? (thing as Corpse)?.InnerPawn;
        if (pawn == null)
        {
            return false;
        }

        using (new ULS_LoweredRest.BedScope(pawn, record))
        {
            return TryDraw(controller, thing, cell, ULS_LoweredPlacement.Rotation(record), default, Kind.Figure, out _);
        }
    }

    private static int LookOf(Map map, Thing thing, IntVec3 rootCell, Rot4 rot, Kind kind)
    {
        switch (kind)
        {
            case Kind.Model:
                ULS_IsoRimLiftBake.StagedThing pose = ULS_IsoRimLiftBake.StagePose(map, thing, rootCell, rot);
                try
                {
                    ModelEntry entry = Forms.For(thing).model;
                    return HashCode.Combine(StateModels.Choose(thing, entry, entry.Pick(thing))?.id ?? -1,
                        thing is Building_Casket { HasAnyContents: true },
                        thing is Building_TurretGun { Top: { } top } ? top.CurRotation : 0f);
                }
                finally
                {
                    ULS_IsoRimLiftBake.UnstagePose(pose);
                }
            case Kind.Figure:
                Pawn pawn = thing as Pawn ?? ((Corpse)thing).InnerPawn;
                PawnRenderer renderer = pawn.Drawer.renderer;
                return HashCode.Combine(RuntimeHelpers.GetHashCode(renderer.renderTree.rootNode),
                    renderer.CurRotDrawMode, pawn.GetPosture(), pawn.CurrentBed()?.thingIDNumber ?? 0);
            default:
                return 0;
        }
    }

    private void Rebake(Entry entry, Map map, Thing thing, IntVec3 rootCell, Rot4 rot, in ULS_ContentDrawPose pose,
        Kind kind, Covering covering)
    {
        if (entry.mesh != null)
        {
            ULS_PlatformContentDraw.RetireMesh(entry.mesh);
            entry.mesh = null;
        }

        if (Bake(map, thing, rootCell, rot, pose, kind, covering, out entry.top))
        {
            entry.mesh = ULS_EngineMeshWriter.NewMesh("ULS_IsoRimGhostBake");
            ULS_EngineMeshWriter.Write(entry.mesh, verts, tris, colors: colors);
        }

        ClearScratch();
    }

    private bool Bake(Map map, Thing thing, IntVec3 rootCell, Rot4 rot, in ULS_ContentDrawPose pose, Kind kind,
        Covering covering, out float top)
    {
        top = 0f;
        placements.Add(new ULS_IsoRimLiftBake.Placement(thing, rootCell, rot));
        foreach (ULS_PlatformContentItem sibling in siblings)
        {
            placements.Add(new ULS_IsoRimLiftBake.Placement(sibling.thing, sibling.rootCell, sibling.rot));
        }

        if (covering.thing != null && covering.thing != thing)
        {
            placements.Add(new ULS_IsoRimLiftBake.Placement(covering.thing, covering.anchor, covering.rot));
        }

        bool baked;
        try
        {
            ULS_IsoRimLiftBake.Stage(map, placements, staged);
            placements.Clear();
            baked = kind switch
            {
                Kind.Model => BakeModel(map, thing, rootCell),
                Kind.Tube => BakeTube(map, thing, rootCell, pose),
                Kind.Recolor or Kind.Ground => BakeRecolor(map, thing, rootCell, kind),
                Kind.FrameModel => BakeFrameModel(map, (Frame)thing, rootCell),
                Kind.Figure => BakeFigure(thing, rootCell),
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
            };
        }
        finally
        {
            ULS_IsoRimLiftBake.Unstage(map, staged);
        }

        if (!baked || verts.Count == 0)
        {
            return false;
        }

        float maxY = float.MinValue;
        foreach (Vector3 v in verts)
        {
            maxY = MathF.Max(maxY, v.y);
        }

        top = maxY * View3D.Squash;
        return true;
    }

    private bool BakeModel(Map map, Thing thing, IntVec3 rootCell)
    {
        ULS_IsoRimLiftBake.HostLayer host = HostFor(map, rootCell);
        try
        {
            if (!ULS_IsoRimLiftBake.WriteModel(host, thing, Forms.For(thing).model, noFire: true, noFlame: true))
            {
                return false;
            }

            TakeRecolored(host);
        }
        finally
        {
            ClearSubMeshes(host);
        }

        if (thing is Building_TurretGun turret && ULS_IsoRimTurretTop.HasTopModel(turret))
        {
            using (new ULS_IsoRimModelCapture.Scope(captured))
            {
                ULS_IsoRimTurretTop.DrawForGhost(turret);
            }

            TakeCaptured();
        }

        return true;
    }

    private bool BakeFigure(Thing thing, IntVec3 rootCell)
    {
        Pawn pawn = thing as Pawn ?? ((Corpse)thing).InnerPawn;
        using (new ULS_IsoRimModelCapture.Scope(captured))
        {
            pawn.Drawer.renderer.RenderPawnAt(rootCell.ToVector3Shifted(), neverAimWeapon: true);
        }

        TakeCaptured();
        return true;
    }

    private void TakeCaptured()
    {
        foreach ((Mesh mesh, Matrix4x4 matrix, Material material) in captured)
        {
            if (!KeepsForGhost(material))
            {
                continue;
            }

            ULS_EngineMeshReader.Positions(mesh, meshVerts);
            ULS_EngineMeshReader.Triangles(mesh, meshTris);
            for (int i = 0; i < meshVerts.Count; i++)
            {
                meshVerts[i] = matrix.MultiplyPoint3x4(meshVerts[i]);
            }

            AddRecolored(meshVerts, meshTris);
        }

        meshVerts.Clear();
        meshTris.Clear();
        captured.Clear();
    }

    private bool BakeTube(Map map, Thing thing, IntVec3 rootCell, in ULS_ContentDrawPose pose)
    {
        ModelEntry model = Forms.For(thing).model;
        ULS_IsoRimLiftBake.HostLayer host = HostFor(map, rootCell);
        ModelBaker.Ghost = ULS_IsoRimLoweredGhost.PreviewColor(ULS_GhostRenderer.LoweredGhostColor);
        ModelBaker.GhostXray = false;
        bool written;
        try
        {
            written = ULS_IsoRimLiftBake.TryWriteTube(host, thing, model, pose.linkMask & 0xF);
        }
        finally
        {
            ModelBaker.Ghost = new Color(0f, 0f, 0f, 0f);
            ModelBaker.GhostXray = false;
        }

        if (!written)
        {
            ClearSubMeshes(host);
            return false;
        }

        TakeGhost(host, Matrix4x4.identity);
        return true;
    }

    private bool BakeRecolor(Map map, Thing thing, IntVec3 rootCell, Kind kind)
    {
        SectionLayer layer;
        if (kind == Kind.Ground)
        {
            layer = HostFor(map, rootCell);
            WallBoxes.PrintGround(layer, thing);
        }
        else
        {
            if (!printLayers.TryGetValue(map, out SectionLayer_ThingsGeneral printLayer))
            {
                printLayer = new SectionLayer_ThingsGeneral(map.mapDrawer.SectionAt(rootCell));
                printLayers.Add(map, printLayer);
            }

            ULS_IsoRimPlateSurface.printingGhost = true;
            try
            {
                ULS_PrintDraft.PrintInto(printLayer, thing);
            }
            finally
            {
                ULS_IsoRimPlateSurface.printingGhost = false;
            }

            layer = printLayer;
        }

        try
        {
            TakeRecolored(layer);
        }
        finally
        {
            ClearSubMeshes(layer);
        }

        return true;
    }

    private void TakeRecolored(SectionLayer layer)
    {
        foreach (LayerSubMesh sub in layer.subMeshes)
        {
            if (sub.verts.Count > 0 && KeepsForGhost(sub.material))
            {
                AddRecolored(sub.verts, sub.tris);
            }
        }
    }

    private void AddRecolored(List<Vector3> sourceVerts, IReadOnlyList<int> sourceTris)
    {
        Color tint = ULS_IsoRimLoweredGhost.PreviewColor(ULS_GhostRenderer.LoweredGhostColor);
        float squash = View3D.Squash;
        for (int t = 0; t + 2 < sourceTris.Count; t += 3)
        {
            Vector3 a = sourceVerts[sourceTris[t]];
            Vector3 b = sourceVerts[sourceTris[t + 1]];
            Vector3 c = sourceVerts[sourceTris[t + 2]];
            Vector3 n = Vector3.Cross(new Vector3(b.x - a.x, (b.y - a.y) * squash, b.z - a.z),
                new Vector3(c.x - a.x, (c.y - a.y) * squash, c.z - a.z));
            float length = MathF.Sqrt(n.x * n.x + n.y * n.y + n.z * n.z);
            float ny = length > 0f ? n.y / length : 0f;
            float shade = 0.7f + 0.3f * Math.Clamp(ny * 0.5f + 0.5f, 0f, 1f);
            Color32 colour = new Color(tint.r * shade, tint.g * shade, tint.b * shade, tint.a);
            int start = verts.Count;
            verts.Add(a);
            verts.Add(b);
            verts.Add(c);
            colors.Add(colour);
            colors.Add(colour);
            colors.Add(colour);
            tris.Add(start);
            tris.Add(start + 1);
            tris.Add(start + 2);
        }
    }

    private static bool KeepsForGhost(Material material)
    {
        return material?.name != null && material.name.StartsWith("IsoRim_", StringComparison.Ordinal) &&
               material != R3DMaterials.Outline && material != R3DMaterials.OutlineMoving &&
               material != R3DMaterials.OutlineRing && material != R3DMaterials.GroundShadow &&
               material != R3DMaterials.GameShadow && material != R3DMaterials.PlainShadow;
    }

    private bool BakeFrameModel(Map map, Frame frame, IntVec3 rootCell)
    {
        ULS_IsoRimLiftBake.HostLayer host = HostFor(map, rootCell);
        if (!BakeGhost(host, frame, Forms.For(frame.BuildDef).model, 0f, ULS_IsoRimLoweredGhost.FrameGhost3DColor))
        {
            ClearSubMeshes(host);
            return false;
        }

        TakeGhost(host, Matrix4x4.identity);
        return true;
    }

    private static bool BakeGhost(SectionLayer host, Thing thing, ModelEntry model, float baseHeight, Color colour)
    {
        ModelBaker.Ghost = colour;
        ModelBaker.GhostXray = false;
        try
        {
            return ModelBaker.Bake(host, thing, model, baseHeight);
        }
        finally
        {
            ModelBaker.Ghost = new Color(0f, 0f, 0f, 0f);
            ModelBaker.GhostXray = false;
        }
    }

    private void TakeGhost(SectionLayer host, Matrix4x4 toWorld)
    {
        foreach (LayerSubMesh sub in host.subMeshes)
        {
            if (sub.material != R3DMaterials.Ghost || sub.verts.Count == 0)
            {
                continue;
            }

            if (sub.colors.Count != sub.verts.Count)
            {
                throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_IsoRim_GhostChannelMismatch",
                    sub.material, sub.colors.Count, sub.verts.Count));
            }

            int start = verts.Count;
            for (int i = 0; i < sub.verts.Count; i++)
            {
                verts.Add(toWorld.MultiplyPoint3x4(sub.verts[i]));
                colors.Add(sub.colors[i]);
            }

            foreach (int index in sub.tris)
            {
                tris.Add(start + index);
            }
        }

        ClearSubMeshes(host);
    }

    private ULS_IsoRimLiftBake.HostLayer HostFor(Map map, IntVec3 cell)
    {
        if (!hosts.TryGetValue(map, out ULS_IsoRimLiftBake.HostLayer host))
        {
            host = new ULS_IsoRimLiftBake.HostLayer(map.mapDrawer.SectionAt(cell));
            hosts.Add(map, host);
        }

        ClearSubMeshes(host);
        return host;
    }

    private static void ClearSubMeshes(SectionLayer layer)
    {
        foreach (LayerSubMesh sub in layer.subMeshes)
        {
            sub.Clear(MeshParts.All);
        }
    }

    private void ClearScratch()
    {
        verts.Clear();
        colors.Clear();
        tris.Clear();
    }

    private void Sweep()
    {
        if (!sweepGate.Due(fast: false))
        {
            return;
        }

        int since = lastSweepFrame;
        lastSweepFrame = RealTime.frameCount;
        foreach ((Thing thing, Entry entry) in entries)
        {
            if (entry.lastFrame < since || thing.Destroyed ||
                thing.ParentHolder is not Thing_ULS_ControllerContainer)
            {
                sweepScratch.Add(thing);
            }
        }

        RemoveSwept();
    }

    private void RemoveSwept()
    {
        foreach (Thing thing in sweepScratch)
        {
            if (entries.Remove(thing, out Entry entry) && entry.mesh != null)
            {
                ULS_PlatformContentDraw.RetireMesh(entry.mesh);
            }
        }

        sweepScratch.Clear();
    }

    private static void RetireHost(SectionLayer host)
    {
        foreach (LayerSubMesh sub in host.subMeshes)
        {
            ULS_PlatformContentDraw.RetireMesh(sub.mesh);
        }

        host.subMeshes.Clear();
    }
}
