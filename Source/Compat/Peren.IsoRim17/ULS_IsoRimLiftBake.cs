using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimLiftBake
{
    private const int MaxBatchVertices = 65000;

    internal const string BatchMeshName = "uls_iso_structure_batch";

    internal const string PlatformModelMeshName = "uls_iso_controller_platform_model";
    internal const string PillarModelMeshName = "uls_iso_controller_pillar_model";
    internal const string PlatformMarkMeshName = "uls_iso_controller_platform_mark";

    internal sealed class Baked
    {
        private readonly List<LayerSubMesh> subMeshes;
        private bool finalized;

        internal int marks;
        internal int marksStamp;

        internal readonly List<ULS_IsoRimRimShade.Piece> rimShade;

        internal Baked(List<LayerSubMesh> subMeshes, List<ULS_IsoRimRimShade.Piece> rimShade = null)
        {
            this.subMeshes = subMeshes;
            this.rimShade = rimShade;
        }

        internal IReadOnlyList<LayerSubMesh> SubMeshes => subMeshes;

        internal void Draw(Vector3 offset, float trayRise = 0f)
        {
            if (!finalized)
            {
                foreach (LayerSubMesh subMesh in subMeshes)
                {
                    subMesh.FinalizeMesh(MeshParts.All);
                }

                finalized = true;
            }

            Matrix4x4 matrix = Matrix4x4.Translate(offset);
            foreach (LayerSubMesh subMesh in subMeshes)
            {
                DrawPart(subMesh.mesh, subMesh.material == R3DMaterials.GroundShadow ? RaisedBy(matrix, trayRise) : matrix,
                    subMesh.material);
            }
        }

        internal bool MarksChanged(Thing thing)
        {
            int stamp = Patch_IsoRimDamage.Stamp(thing);
            if (stamp == marksStamp)
            {
                return false;
            }

            if (Patch_IsoRimDamage.Count(thing) != marks)
            {
                return true;
            }

            marksStamp = stamp;
            return false;
        }

        internal void Dispose()
        {
            foreach (LayerSubMesh subMesh in subMeshes)
            {
                subMesh.mesh.Dispose();
            }

            subMeshes.Clear();
        }
    }

    internal static Matrix4x4 RaisedBy(Matrix4x4 matrix, float rise)
    {
        return Matrix4x4.Translate(new Vector3(0f, rise / View3D.Squash, 0f)) * matrix;
    }

    internal static void DrawPart(Mesh mesh, Matrix4x4 matrix, Material material)
    {
        if (ULS_IsoRimShipFlightCapture.Note(mesh, matrix, material))
        {
            return;
        }

        if (IsoGlow.Marked(material))
        {
            ULS_IsoRimLiftPresenter.Instance.LitMark.Draw(mesh, matrix, material);
        }
        else
        {
            ULS_MeshDraw.Draw(mesh, matrix, material, ULS_ClipBuffer.None);
        }
    }

    internal static void MergeByMaterial(List<Baked> bakes, List<(Mesh mesh, Material material)> into,
        string meshName = BatchMeshName)
    {
        MergeBy(bakes, into, meshName, material => material);
    }

    internal static void MergeMarks(List<Baked> bakes, List<(Mesh mesh, Material material)> into, string meshName)
    {
        ULS_IsoRimLitMark marks = ULS_IsoRimLiftPresenter.Instance.LitMark;
        MergeBy(bakes, into, meshName, material => IsoGlow.Marked(material) ? marks.SharedMarkOf(material) : null);
    }

    private static void MergeBy(List<Baked> bakes, List<(Mesh mesh, Material material)> into, string meshName,
        Func<Material, Material> targetOf)
    {
        Dictionary<Material, LayerSubMesh> open = new Dictionary<Material, LayerSubMesh>();
        List<LayerSubMesh> merged = new List<LayerSubMesh>();
        foreach (Baked baked in bakes)
        {
            foreach (LayerSubMesh source in baked.SubMeshes)
            {
                Material material = targetOf(source.material);
                if (material == null)
                {
                    continue;
                }

                if (!open.TryGetValue(material, out LayerSubMesh target) ||
                    target.verts.Count + source.verts.Count > MaxBatchVertices)
                {
                    target = new LayerSubMesh(ULS_EngineMeshWriter.NewMesh(meshName), material);
                    open[material] = target;
                    merged.Add(target);
                }

                Append(target, source);
            }
        }

        foreach (LayerSubMesh target in merged)
        {
            target.FinalizeMesh(MeshParts.All);
            into.Add((target.mesh, target.material));
        }
    }

    internal static void AppendTranslated(LayerSubMesh target, LayerSubMesh source, Vector3 offset)
    {
        int start = target.verts.Count;
        int count = source.verts.Count;
        AppendChannel(target.colors, source.colors, start, count, "colors", source.material);
        AppendChannel(target.pollution, source.pollution, start, count, "pollution", source.material);
        AppendChannel(target.uvs, source.uvs, start, count, "uvs", source.material);
        AppendChannel(target.normals, source.normals, start, count, "normals", source.material);
        foreach (Vector3 vert in source.verts)
        {
            target.verts.Add(vert + offset);
        }

        foreach (int index in source.tris)
        {
            target.tris.Add(start + index);
        }
    }

    private static void Append(LayerSubMesh target, LayerSubMesh source)
    {
        int start = target.verts.Count;
        int count = source.verts.Count;
        AppendChannel(target.colors, source.colors, start, count, "colors", source.material);
        AppendChannel(target.pollution, source.pollution, start, count, "pollution", source.material);
        AppendChannel(target.uvs, source.uvs, start, count, "uvs", source.material);
        AppendChannel(target.uvsChannelTwo, source.uvsChannelTwo, start, count, "uvsChannelTwo", source.material);
        AppendChannel(target.normals, source.normals, start, count, "normals", source.material);
        target.verts.AddRange(source.verts);
        foreach (int index in source.tris)
        {
            target.tris.Add(start + index);
        }
    }

    private static void AppendChannel<T>(List<T> target, List<T> source, int targetVerts, int sourceVerts,
        string channel, Material material)
    {
        if (source.Count != 0 && source.Count != sourceVerts ||
            targetVerts > 0 && (target.Count > 0) != (source.Count > 0))
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_IsoRim_BakeChannelMismatch", material, channel,
                source.Count, sourceVerts, target.Count, targetVerts));
        }

        target.AddRange(source);
    }

    internal static bool BakesModel(Thing thing)
    {
        return BakesModel(thing.def);
    }

    internal static bool BakesContent(Thing thing)
    {
        return BakesModel(thing.def) || BakesBlock(thing);
    }

    internal static bool BakesBlock(Thing thing)
    {
        return thing is Building && Forms.For(thing.def).form == Form3D.Block && IsoRimMod.Settings.texturedWalls;
    }

    private static bool BakesModel(ThingDef def)
    {
        ThingForm form = Forms.For(def);
        return form.form == Form3D.Model && form.model is { HasModel: true } &&
               (def.drawerType != DrawerType.RealtimeOnly || !Patch_IsoRimBodiesSkipLift.Fallback.Missing);
    }

    internal static float BaseHeight(Thing thing)
    {
        if (thing is Plant)
        {
            return Forms.BaseUnder(thing, storageOnly: false);
        }

        return thing.def.category == ThingCategory.Item ? Forms.BaseUnder(thing, storageOnly: true) : 0f;
    }

    internal static Baked TryBake(ULS_GroupLiftRun run, Thing thing, ULS_LoweredRecord record = null, bool cutTags = true,
        HashSet<IntVec3> trayCells = null, int marks = 0)
    {
        ThingForm form = Forms.For(thing.def);
        bool block = BakesBlock(thing);
        bool model = BakesModel(thing.def);
        if (!block && !model)
        {
            return null;
        }

        bool tube = model && record != null && form.model.def.shape == ModelShape.Tube && TubeMembersPresent();
        HostLayer host = new HostLayer(thing.Map.mapDrawer.SectionAt(thing.Position));
        List<ULS_IsoRimRimShade.Piece> rimShade = null;

        IntVec3 savedOwner = WallBoxes.prismOwner;
        int savedFlags = WallBoxes.prismFlags;
        WallBoxes.prismFlags = 0;
        ULS_IsoRimLiftIndex index = ULS_IsoRimLiftPresenter.Instance.Index;
        index.BakingRun = run;

        if (block)
        {
            WallBoxes.FullHeights = ShaderCut.On;
            CutTags.Enabled = cutTags && ShaderCut.On;
        }

        try
        {
            if (block)
            {
                GroundShadows.AroundBlock(host, thing);
                if (trayCells != null)
                {
                    rimShade = ULS_IsoRimRimShade.Detach(host, trayCells);
                }

                WallBoxes.PrintBlock(host, thing, WallBoxes.HeightFor(thing, form.height));
                CutTags.Finish(host);
            }
            else if (tube)
            {
                TryWriteTube(host, thing, form.model, ULS_PlatformContentDraw.PoseOf(record, thing).linkMask & 0xF);
            }
            else
            {
                bool realtime = thing.def.drawerType == DrawerType.RealtimeOnly;
                WriteModel(host, thing, form.model, noFire: realtime && !SectionLayer_IsoRimBodies.Lit(thing),
                    noFlame: realtime && Effects.Animates(thing.def));
            }

            if (marks > 0)
            {
                Patch_IsoRimDamage.Append(host, (Building)thing, marks);
            }
        }
        finally
        {
            if (block)
            {
                WallBoxes.FullHeights = false;
                CutTags.Enabled = false;
            }

            index.BakingRun = null;
            WallBoxes.prismOwner = savedOwner;
            WallBoxes.prismFlags = savedFlags;
        }

        List<LayerSubMesh> parts = host.Bake();
        return parts.Count == 0 ? null : new Baked(parts, rimShade)
        {
            marks = marks,
            marksStamp = Patch_IsoRimDamage.Stamp(thing)
        };
    }

    internal static bool WriteModel(SectionLayer host, Thing thing, ModelEntry model, bool noFire, bool noFlame)
    {
        ModelBaker.NoFire = noFire;
        ModelBaker.NoFlame = noFlame;
        try
        {
            if (!ModelBaker.Bake(host, thing, model, BaseHeight(thing)))
            {
                return false;
            }

            if (thing.def.drawerType == DrawerType.RealtimeOnly && thing is Building_Bookcase bookcase)
            {
                Bookcases.Print(host, bookcase, model);
            }

            return true;
        }
        finally
        {
            ModelBaker.NoFire = false;
            ModelBaker.NoFlame = false;
        }
    }

    internal static Baked BakeParts(Section section, Action<SectionLayer> write)
    {
        HostLayer host = new HostLayer(section);
        write(host);
        List<LayerSubMesh> parts = host.Bake();
        return parts.Count == 0 ? null : new Baked(parts);
    }

    private static readonly Func<ModelDef, ShapeTubes.Look, int, int, Model> PieceMethod = PieceDelegateOrNull();

    private delegate bool WriteDelegate(SectionLayer layer, Thing thing, Model m, Vector3 center, Quaternion turn,
        Quaternion lay, Vector3 layLift, Vector3 scale, Vector3 offset, float baseHeight, Color tint, bool bare,
        float outlineBold, int joinedSides);

    private static readonly WriteDelegate WriteMethod = WriteDelegateOrNull();

    private static Func<ModelDef, ShapeTubes.Look, int, int, Model> PieceDelegateOrNull()
    {
        MethodInfo method = AccessTools.Method(typeof(ShapeTubes), "Piece",
            new[] { typeof(ModelDef), typeof(ShapeTubes.Look), typeof(int), typeof(int) });
        return method != null && method.ReturnType == typeof(Model)
            ? AccessTools.MethodDelegate<Func<ModelDef, ShapeTubes.Look, int, int, Model>>(method)
            : null;
    }

    private static WriteDelegate WriteDelegateOrNull()
    {
        MethodInfo method = AccessTools.Method(typeof(ModelBaker), "Write",
            new[]
            {
                typeof(SectionLayer), typeof(Thing), typeof(Model), typeof(Vector3), typeof(Quaternion),
                typeof(Quaternion), typeof(Vector3), typeof(Vector3), typeof(Vector3), typeof(float), typeof(Color),
                typeof(bool), typeof(float), typeof(int)
            });
        return method != null && method.ReturnType == typeof(bool)
            ? AccessTools.MethodDelegate<WriteDelegate>(method)
            : null;
    }

    internal static bool TubeMembersPresent()
    {
        if (PieceMethod == null)
        {
            ULS_LogText.ReportOnce("ULS_Log_Warning_Visual_IsoRim_GhostMemberMissing", 0x1507_6A01, ULS_IsoRimLocate.Member("ShapeTubes.Piece"));
        }

        if (WriteMethod == null)
        {
            ULS_LogText.ReportOnce("ULS_Log_Warning_Visual_IsoRim_GhostMemberMissing", 0x1507_6A03, ULS_IsoRimLocate.Member("ModelBaker.Write"));
        }

        return PieceMethod != null && WriteMethod != null;
    }

    internal static bool TryWriteTube(SectionLayer host, Thing thing, ModelEntry entry, int bits)
    {
        if (!TubeMembersPresent())
        {
            return false;
        }

        ModelDef def = entry.def;
        Model piece = PieceMethod(def, ShapeTubes.LookOf(def, thing), bits, 0);
        ModelBaker.StartPlace(thing, entry, out float scale, out float yaw);
        float baseHeight = BaseHeight(thing);
        ModelBaker.Place(thing, entry, piece, scale, ref yaw, ref baseHeight, out Vector3 center, out Vector3 fit,
            out _);
        Quaternion lay = def.layFlat ? Quaternion.AngleAxis(90f, Vector3.right) : Quaternion.identity;
        Vector3 layLift = def.layFlat ? new Vector3(0f, piece.halfDepth, 0f) : Vector3.zero;
        Color tint = def.spriteTint ? SpriteColors.MeanFor(thing) : R3DTextures.ModelTint(thing);
        int mark = RoofClip.Mark(host);
        try
        {
            return WriteMethod(host, thing, piece, center, Quaternion.AngleAxis(yaw, Vector3.up), lay, layLift, fit,
                def.offset, baseHeight, tint, false, def.outline, 0);
        }
        finally
        {
            RoofClip.Tag(host, mark, thing.TrueCenter().ToIntVec3(), BuildSee.Takes(thing, entry));
        }
    }

    internal readonly record struct Placement(Thing thing, IntVec3 cell, Rot4 rot);

    internal readonly struct StagedThing
    {
        internal readonly Thing thing;
        internal readonly sbyte mapIndexOrState;
        internal readonly IntVec3 position;
        internal readonly Rot4 rotation;
        internal readonly List<int> cells;
        internal readonly bool posed;

        internal StagedThing(Thing thing, List<int> cells, bool posed)
        {
            this.thing = thing;
            mapIndexOrState = MapIndexOrState(thing);
            position = PositionInt(thing);
            rotation = RotationInt(thing);
            this.cells = cells;
            this.posed = posed;
        }
    }

    private static readonly AccessTools.FieldRef<Thing, sbyte> MapIndexOrState =
        RefOrNull<sbyte>("mapIndexOrState");

    private static readonly AccessTools.FieldRef<Thing, IntVec3> PositionInt = RefOrNull<IntVec3>("positionInt");

    private static readonly AccessTools.FieldRef<Thing, Rot4> RotationInt = RefOrNull<Rot4>("rotationInt");

    private static bool stagingWarned;

    private static AccessTools.FieldRef<Thing, T> RefOrNull<T>(string name)
    {
        FieldInfo field = AccessTools.Field(typeof(Thing), name);
        return field != null && field.FieldType == typeof(T) ? AccessTools.FieldRefAccess<Thing, T>(field) : null;
    }

    internal static bool CanStage()
    {
        if (MapIndexOrState != null && PositionInt != null && RotationInt != null)
        {
            return true;
        }

        if (!stagingWarned)
        {
            stagingWarned = true;
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_StagingFieldsMissing", ULS_LogLocate.VanillaMember("Thing.mapIndexOrState / positionInt / rotationInt"));
        }

        return false;
    }

    internal static void Stage(Map map, List<Placement> placements, List<StagedThing> staged)
    {
        CellIndices indices = map.cellIndices;
        sbyte mapIndex = (sbyte)map.Index;
        foreach (Placement placement in placements)
        {
            Thing thing = placement.thing;
            if (thing.Spawned)
            {
                continue;
            }

            List<int> cells = new List<int>();
            staged.Add(new StagedThing(thing, cells, posed: true));
            MapIndexOrState(thing) = mapIndex;
            PositionInt(thing) = placement.cell;
            RotationInt(thing) = placement.rot;
            foreach (IntVec3 c in GenAdj.OccupiedRect(placement.cell, placement.rot, thing.def.Size))
            {
                if (!c.InBounds(map))
                {
                    continue;
                }

                int index = indices.CellToIndex(c);
                ULS_IsoRimStagedCells.Add(map, index, thing);
                cells.Add(index);
            }
        }
    }

    internal static void StageTray(ULS_GroupLiftRun run, Map map, IEnumerable<IntVec3> cells, List<StagedThing> staged)
    {
        using var _ = new PooledList<(int index, Thing thing)>(out var pieces);
        CollectTray(run, map, cells, pieces);
        StageTray(map, pieces, staged);
    }

    internal static void StageTray(Map map, List<(int index, Thing thing)> pieces, List<StagedThing> staged)
    {
        foreach ((int index, Thing thing) in pieces)
        {
            ULS_IsoRimStagedCells.Add(map, index, thing);
            staged.Add(new StagedThing(thing, new List<int> { index }, posed: false));
        }
    }

    internal static void CollectTray(ULS_GroupLiftRun run, Map map, IEnumerable<IntVec3> cells,
        List<(int index, Thing thing)> into)
    {
        CellIndices indices = map.cellIndices;
        HashSet<Building> structures = run.StructureSet;
        foreach (IntVec3 c in cells)
        {
            if (!c.InBounds(map))
            {
                continue;
            }

            int index = indices.CellToIndex(c);
            List<Thing> things = map.thingGrid.ThingsListAtFast(c);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing is Building building && structures.Contains(building) || run.owner.CoverDrop.IsDropCandidate(thing, run))
                {
                    into.Add((index, thing));
                }
            }
        }
    }

    internal static void StageSpawned(Map map, Thing thing, List<StagedThing> staged)
    {
        List<int> cells = new List<int>();
        foreach (IntVec3 c in thing.OccupiedRect())
        {
            if (c.InBounds(map))
            {
                int index = map.cellIndices.CellToIndex(c);
                ULS_IsoRimStagedCells.Add(map, index, thing);
                cells.Add(index);
            }
        }

        staged.Add(new StagedThing(thing, cells, posed: false));
    }

    internal static void Unstage(Map map, List<StagedThing> staged)
    {
        foreach (StagedThing entry in staged)
        {
            foreach (int index in entry.cells)
            {
                ULS_IsoRimStagedCells.Remove(map, index, entry.thing);
            }

            if (entry.posed)
            {
                MapIndexOrState(entry.thing) = entry.mapIndexOrState;
                PositionInt(entry.thing) = entry.position;
                RotationInt(entry.thing) = entry.rotation;
            }
        }

        staged.Clear();
    }

    internal static StagedThing StagePose(Map map, Thing thing, IntVec3 cell, Rot4 rot)
    {
        StagedThing staged = new StagedThing(thing, null, posed: true);
        MapIndexOrState(thing) = (sbyte)map.Index;
        PositionInt(thing) = cell;
        RotationInt(thing) = rot;
        return staged;
    }

    internal static void UnstagePose(StagedThing staged)
    {
        MapIndexOrState(staged.thing) = staged.mapIndexOrState;
        PositionInt(staged.thing) = staged.position;
        RotationInt(staged.thing) = staged.rotation;
    }

    internal sealed class HostLayer : SectionLayer
    {
        public HostLayer(Section section) : base(section)
        {
        }

        public override bool Visible => false;

        public override void Regenerate()
        {
        }

        internal List<LayerSubMesh> Bake()
        {
            List<LayerSubMesh> parts = new List<LayerSubMesh>();
            foreach (LayerSubMesh subMesh in subMeshes)
            {
                if (subMesh.verts.Count == 0 || subMesh.tris.Count == 0)
                {
                    subMesh.mesh.Dispose();
                    continue;
                }

                parts.Add(subMesh);
            }

            subMeshes.Clear();
            return parts;
        }
    }
}
