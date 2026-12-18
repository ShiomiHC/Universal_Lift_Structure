using HarmonyLib;
using System;
using System.Collections.Generic;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimOverhang
{
    private const string FlashMeshName = "uls_isorim_overhang_flash";

    internal sealed class Entry
    {
        internal int signature;
        internal IntVec3 position;
        internal Rot4 rotation;
        internal ThingDef stuff;
        internal ThingStyleDef style;
        internal Model model;
        internal bool lit;
        internal ULS_IsoRimLiftBake.Baked baked;
        internal Rect? footprint;
        internal Rect flashBand;
        internal readonly List<(Mesh mesh, Material material)> flashes = new();

        internal bool Matches(Building building, int signature)
        {
            return this.signature == signature && position == building.Position && rotation == building.Rotation &&
                   stuff == building.Stuff && style == building.StyleDef && model == CurrentModel(building) &&
                   lit == LitOf(building);
        }

        internal void Dispose()
        {
            baked?.Dispose();
            baked = null;
            DisposeFlashes();
        }

        internal void DisposeFlashes()
        {
            foreach ((Mesh mesh, _) in flashes)
            {
                mesh.Dispose();
            }

            flashes.Clear();
        }
    }

    private static Dictionary<Building, Entry> Entries => ULS_IsoRimLiftPresenter.Instance.overhangEntries;

    [ULS_ScratchBuffer]
    private static readonly List<Building> pruneScratch = new();

    internal static bool IsEmpty => Entries.Count == 0 && ULS_IsoRimDoorOverhang.IsEmpty;

    private static readonly AccessTools.FieldRef<int> FormsCacheStamp =
        ULS_VisualBinding.StaticFieldRef<int>(typeof(Forms), "cacheStamp",
            () => ULS_LogText.Report("ULS_Log_Error_Gameplay_IsoRim_OverhangModelMissing",
                ULS_IsoRimLocate.Member("Forms.cacheStamp")));

    internal static readonly Func<int> StateSignature =
        ULS_VisualBinding.Delegate<Func<int>>(AccessTools.Method(typeof(View3D), "StateSignature"),
            () => ULS_LogText.Report("ULS_Log_Error_Gameplay_IsoRim_OverhangModelMissing",
                ULS_IsoRimLocate.Member("View3D.StateSignature")));

    private static readonly Func<Thing, ModelEntry, bool, Model> ModelNow =
        ULS_VisualBinding.Delegate<Func<Thing, ModelEntry, bool, Model>>(
            AccessTools.Method(typeof(ModelBaker), "ModelNow", new[] { typeof(Thing), typeof(ModelEntry), typeof(bool) }),
            () => ULS_LogText.Report("ULS_Log_Error_Gameplay_IsoRim_OverhangModelNowMissing",
                ULS_IsoRimLocate.Member("ModelBaker.ModelNow")));

    private static Model CurrentModel(Building building)
    {
        ModelEntry entry = Forms.For(building.def).model;
        return ModelNow != null && entry != null ? ModelNow(building, entry, false) : null;
    }

    private static bool LitOf(Building building)
    {
        return building.def.drawerType != DrawerType.RealtimeOnly || SectionLayer_IsoRimBodies.Lit(building);
    }

    internal static Rect? ModelFootprint(Building building)
    {
        if (FormsCacheStamp == null || StateSignature == null ||
            !ULS_IsoRimMod.Settings.overhangByModel || !ULS_IsoRimTakeover.Enabled || !building.Spawned)
        {
            return null;
        }

        if (View3D.Active)
        {
            return FootprintInView(building, View3D.Stamp);
        }

        View3D.Active = true;
        try
        {
            return FootprintInView(building, StateSignature());
        }
        finally
        {
            EndTemporaryView();
        }
    }

    internal static bool CanMeasureModel => FormsCacheStamp != null && StateSignature != null;

    internal static void EndTemporaryView()
    {
        View3D.Active = false;
        FormsCacheStamp() = int.MinValue;
    }

    private static Rect? FootprintInView(Building building, int signature)
    {
        if (building is Building_Door door)
        {
            return ULS_IsoRimDoorOverhang.Footprint(door);
        }

        ThingForm form = Forms.For(building.def);
        if (form.form == Form3D.Block)
        {
            return new Rect(-0.5f, -0.5f, 1f, 1f);
        }

        return ULS_IsoRimLiftBake.BakesModel(building) ? EntryFor(building, signature).footprint : null;
    }

    internal static bool DrawFlash(Building building, Rect band)
    {
        if (!ULS_IsoRimMod.Settings.overhangByModel || !ULS_IsoRimTakeover.FrameModelView)
        {
            return false;
        }

        if (building is Building_Door door)
        {
            return ULS_IsoRimDoorOverhang.RequestFlash(door, band);
        }

        if (Forms.For(building.def).form == Form3D.Block)
        {
            return true;
        }

        if (!ULS_IsoRimLiftBake.BakesModel(building))
        {
            return false;
        }

        Entry entry = EntryFor(building, View3D.Stamp);
        if (entry.baked == null)
        {
            return true;
        }

        if (entry.flashBand != band || entry.flashes.Count == 0)
        {
            BuildFlashes(entry, band);
        }

        foreach ((Mesh mesh, Material material) in entry.flashes)
        {
            ULS_MeshDraw.Draw(mesh, Matrix4x4.identity, material, ULS_ClipBuffer.None);
        }

        return true;
    }

    private static Entry EntryFor(Building building, int signature)
    {
        if (Entries.TryGetValue(building, out Entry entry) && entry.Matches(building, signature))
        {
            return entry;
        }

        Prune();
        entry?.Dispose();
        entry = new Entry
        {
            signature = signature,
            position = building.Position,
            rotation = building.Rotation,
            stuff = building.Stuff,
            style = building.StyleDef,
            model = CurrentModel(building),
            lit = LitOf(building),
            baked = ULS_IsoRimLiftBake.TryBake(null, building)
        };
        entry.footprint = Footprint(entry.baked, building);
        Entries[building] = entry;
        return entry;
    }

    private static Rect? Footprint(ULS_IsoRimLiftBake.Baked baked, Building building)
    {
        if (baked == null)
        {
            return null;
        }

        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (LayerSubMesh subMesh in baked.SubMeshes)
        {
            if (IsShadow(subMesh.material))
            {
                continue;
            }

            foreach (Vector3 vert in subMesh.verts)
            {
                minX = Math.Min(minX, vert.x);
                maxX = Math.Max(maxX, vert.x);
                minZ = Math.Min(minZ, vert.z);
                maxZ = Math.Max(maxZ, vert.z);
            }
        }

        if (minX > maxX)
        {
            return null;
        }

        Vector3 center = ULS_LiftOverhang.RectCenter(building.OccupiedRect());
        return new Rect(minX - center.x, minZ - center.z, maxX - minX, maxZ - minZ);
    }

    private static bool IsShadow(Material material)
    {
        return material == R3DMaterials.GroundShadow || material == R3DMaterials.GameShadow ||
               material == R3DMaterials.PlainShadow;
    }

    [ULS_ScratchBuffer]
    private static readonly List<FlashVertex> polygon = new(8);
    [ULS_ScratchBuffer]
    private static readonly List<FlashVertex> clipped = new(8);
    [ULS_ScratchBuffer]
    private static readonly List<Vector3> outVerts = new();
    [ULS_ScratchBuffer]
    private static readonly List<Vector2> outUvs = new();
    [ULS_ScratchBuffer]
    private static readonly List<int> outTris = new();

    private static void BuildFlashes(Entry entry, Rect band)
    {
        entry.DisposeFlashes();
        entry.flashBand = band;
        foreach (LayerSubMesh subMesh in entry.baked.SubMeshes)
        {
            if (IsShadow(subMesh.material))
            {
                continue;
            }

            outVerts.Clear();
            outUvs.Clear();
            outTris.Clear();
            bool hasUv = subMesh.uvs.Count == subMesh.verts.Count;
            List<int> tris = subMesh.tris;
            for (int t = 0; t + 2 < tris.Count; t += 3)
            {
                polygon.Clear();
                for (int k = 0; k < 3; k++)
                {
                    int index = tris[t + k];
                    polygon.Add(new FlashVertex(subMesh.verts[index],
                        hasUv ? (Vector2)subMesh.uvs[index] : Vector2.zero));
                }

                ULS_HalfPlaneClip.Clip(polygon, clipped, band.xMin, alongX: true, keepGreater: true);
                ULS_HalfPlaneClip.Clip(clipped, polygon, band.xMax, alongX: true, keepGreater: false);
                ULS_HalfPlaneClip.Clip(polygon, clipped, band.yMin, alongX: false, keepGreater: true);
                ULS_HalfPlaneClip.Clip(clipped, polygon, band.yMax, alongX: false, keepGreater: false);
                if (polygon.Count < 3)
                {
                    continue;
                }

                int start = outVerts.Count;
                foreach (FlashVertex vertex in polygon)
                {
                    outVerts.Add(vertex.position);
                    outUvs.Add(vertex.uv);
                }

                ULS_HalfPlaneClip.AppendFanTriangles(outTris, start, polygon.Count);
            }

            if (outTris.Count == 0)
            {
                continue;
            }

            Mesh mesh = ULS_EngineMeshWriter.NewMesh(FlashMeshName);
            ULS_EngineMeshWriter.Write(mesh, outVerts, outTris, recalculateNormals: true, uv: outUvs);
            entry.flashes.Add((mesh, ULS_OverlayDraw.OverhangFlashMaterial(subMesh.material)));
        }
    }

    private static void Prune()
    {
        foreach ((Building building, Entry entry) in Entries)
        {
            if (!building.Spawned)
            {
                entry.Dispose();
                pruneScratch.Add(building);
            }
        }

        foreach (Building building in pruneScratch)
        {
            Entries.Remove(building);
        }

        pruneScratch.Clear();
    }

    internal static void OnViewRegenerate()
    {
        Clear();
        if (Current.Game != null)
        {
            ULS_SettingsEffects.InvalidateGizmoCachesForAllControllers();
        }
    }

    internal static void Clear()
    {
        foreach (Entry entry in Entries.Values)
        {
            entry.Dispose();
        }

        Entries.Clear();
        ULS_IsoRimDoorOverhang.Clear();
    }

    internal static void ForgetMap(ULS_MapForget forget)
    {
        List<Building> owned = new List<Building>();
        foreach (Building building in Entries.Keys)
        {
            if (forget.OwnsThing(building))
            {
                owned.Add(building);
            }
        }

        foreach (Building building in owned)
        {
            Entries[building].Dispose();
            Entries.Remove(building);
        }

        ULS_IsoRimDoorOverhang.ForgetMap(forget);
    }

    private readonly record struct FlashVertex(Vector3 position, Vector2 uv) : IULS_ClipVertex<FlashVertex>
    {
        public float Along(bool alongX)
        {
            return alongX ? position.x : position.z;
        }

        public static FlashVertex Lerp(in FlashVertex from, in FlashVertex to, float t)
        {
            return new FlashVertex(Vector3.Lerp(from.position, to.position, t), Vector2.Lerp(from.uv, to.uv, t));
        }
    }
}
