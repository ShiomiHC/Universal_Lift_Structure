using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Universal_Lift_Structure;

internal static class ULS_CrackPrinting
{
    [ThreadStatic, ULS_ScratchBuffer] private static Building selecting;

    [ThreadStatic, ULS_ScratchBuffer] private static SectionLayer_BuildingsDamage printing;

    internal static bool Selecting(Building building) => ReferenceEquals(selecting, building);
    internal static bool IsDraft(SectionLayer_BuildingsDamage layer) => ReferenceEquals(printing, layer);

    internal static bool Eligible(Building building) => building.def.useHitPoints &&
        building.HitPoints < building.MaxHitPoints && building.def.drawDamagedOverlay &&
        building.def.graphicData?.damageData?.enabled != false;

    internal static ULS_LoweredRecord Contained(Map map, IntVec3 cell, ThingDef def, bool damaged)
    {
        if (!cell.InBounds(map) || !ULS_ContainedPose.Available ||
            ULS_ControllerContainerMapComponent.For(map).CoveringAt(cell) is not { } records)
        {
            return null;
        }

        var view = map.GetComponent<ULS_ControllerGroupMapComponent>().RenderView;
        foreach (var record in records)
        {
            if (record.thing is Building b && b.def == def && (!damaged || b.HitPoints < b.MaxHitPoints) &&
                view.IsInFlightStructure(b))
            {
                return record;
            }
        }

        return null;
    }

    internal readonly record struct Source(Building building, IntVec3 cell, Rot4 rot);

    internal static Source Neighbor(Map map, ThingDef def, IntVec3 cell)
    {
        if (cell.InBounds(map))
        {
            foreach (Thing thing in cell.GetThingList(map))
            {
                if (thing is Building b && b.def == def && Eligible(b))
                {
                    return new(b, b.Position, b.Rotation);
                }
            }

            if (Contained(map, cell, def, true) is { } record)
            {
                return new((Building)record.thing, ULS_LoweredPlacement.Anchor(record), ULS_LoweredPlacement.Rotation(record));
            }
        }

        return default;
    }

    internal readonly record struct Owners(Building east, Building north);

    internal static Owners OwnersFor(Map map, Building b, IntVec3 cell) =>
        BuildingsDamageSectionLayerUtility.UsesLinkableCornersAndEdges(b)
            ? new(Neighbor(map, b.def, cell + IntVec3.East).building,
                Neighbor(map, b.def, cell + IntVec3.North).building)
            : default;

    internal static bool Stationary(Building owner) => owner.Spawned && !ULS_DrawSuppression.InFlight(owner);

    internal sealed class Print
    {
        internal Source source;
        internal DamageOverlay[] overlays;
        internal Owners owners;
        internal readonly Part self = new();
        internal readonly Part east = new();
        internal readonly Part north = new();
    }

    internal static Print Select(ULS_ControllerGroupMapComponent groups, Source source, Print cached)
    {
        Building b = source.building;
        bool stage = !b.Spawned || b.Rotation != source.rot;
        if (stage && !ULS_ContainedPose.Available)
        {
            return null;
        }

        using var pose = stage ? new ULS_ContainedPose(b, groups.map, source.cell, source.rot) : default;
        Building saved = selecting;
        selecting = b;
        try
        {
            Owners owners = OwnersFor(groups.map, b, source.cell);
            var overlays = BuildingsDamageSectionLayerUtility.GetOverlays(b);
            if (cached != null && cached.source == source && cached.owners == owners &&
                CollectionsMarshal.AsSpan(overlays).SequenceEqual(cached.overlays))
            {
                return cached;
            }

            var result = new Print { source = source, owners = owners, overlays = overlays.ToArray() };
            PrintDraft(groups.RenderView.DamageDraft, result);
            return result;
        }
        finally
        {
            selecting = saved;
        }
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "PrintDamageVisualsFrom")]
    private static extern void PrintDamage(SectionLayer_BuildingsDamage layer, Building building);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PrintDraft(SectionLayer_BuildingsDamage layer, Print result)
    {
        Building building = result.source.building;
        ULS_DrawCompatHooks.OwnDrawBegin?.Invoke();
        var saved = printing;
        printing = layer;
        try
        {
            var scratches = BuildingsDamageSectionLayerUtility.GetScratchMats(building);
            for (int i = 0; i < scratches.Count; i++)
            {
                EnsureSubMesh(layer, scratches[i]);
            }

            if (building.def.graphicData?.damageData is { } data)
            {
                EnsureSubMesh(layer, data.cornerTLMat);
                EnsureSubMesh(layer, data.cornerTRMat);
                EnsureSubMesh(layer, data.cornerBLMat);
                EnsureSubMesh(layer, data.cornerBRMat);
                EnsureSubMesh(layer, data.edgeTopMat);
                EnsureSubMesh(layer, data.edgeBotMat);
                EnsureSubMesh(layer, data.edgeLeftMat);
                EnsureSubMesh(layer, data.edgeRightMat);
            }

            PrintDamage(layer, building);
            foreach (LayerSubMesh sub in layer.subMeshes)
            {
                if (sub.tris.Count != 0)
                {
                    Split(sub, result.source.cell, result.owners, result, default, default);
                }
            }
        }
        finally
        {
            printing = saved;
            foreach (LayerSubMesh sub in layer.subMeshes)
            {
                sub.Clear(MeshParts.All);
            }

            ULS_DrawCompatHooks.OwnDrawEnd?.Invoke();
        }
    }

    private static void EnsureSubMesh(SectionLayer_BuildingsDamage layer, Material source)
    {
        if (source == null)
        {
            return;
        }

        Graphic.TryGetTextureAtlasReplacementInfo(source, TextureAtlasGroup.Building, false, false,
            out Material material, out _, out _);
        foreach (LayerSubMesh sub in layer.subMeshes)
        {
            if (sub.material == material)
            {
                return;
            }
        }

        layer.subMeshes.Add(new LayerSubMesh(null, material));
    }

    internal readonly record struct Vertex(Vector3 point, Vector3 uv, Color32 color) : IULS_ClipVertex<Vertex>
    {
        public float Along(bool alongX) => alongX ? point.x : point.z;

        public static Vertex Lerp(in Vertex from, in Vertex to, float t) => new(
            Vector3.Lerp(from.point, to.point, t), Vector3.Lerp(from.uv, to.uv, t), Color32.Lerp(from.color, to.color, t));
    }

    internal sealed class Part
    {
        internal readonly List<(Material material, Vertex[] vertices, int[] triangles)> segments = new();
        internal float south = float.PositiveInfinity;

        internal void Add(Material material, List<Vertex> vertices, List<int> triangles)
        {
            if (triangles.Count == 0)
            {
                return;
            }

            foreach (Vertex v in vertices)
            {
                south = Math.Min(south, v.point.z);
            }

            segments.Add((material, vertices.ToArray(), triangles.ToArray()));
        }
    }

    internal readonly struct StaticPrint
    {
        private readonly Owners owners;
        private readonly (int verts, int tris)[] starts;
        internal readonly bool self, east, north;

        internal StaticPrint(SectionLayer_BuildingsDamage layer, Owners owners, bool self, bool east, bool north)
        {
            (this.owners, this.self, this.east, this.north) = (owners, self, east, north);
            starts = new (int, int)[layer.subMeshes.Count];
            for (int i = 0; i < starts.Length; i++)
            {
                var sub = layer.subMeshes[i];
                starts[i] = (sub.verts.Count, sub.tris.Count);
            }
        }

        internal void Apply(SectionLayer_BuildingsDamage layer, IntVec3 cell)
        {
            if (starts == null)
            {
                return;
            }

            for (int i = 0; i < layer.subMeshes.Count; i++)
            {
                var sub = layer.subMeshes[i];
                var start = i < starts.Length ? starts[i] : default;
                if (sub.tris.Count != start.tris)
                {
                    Split(sub, cell, owners, null, this, start);
                }
            }
        }
    }

    private static void Split(LayerSubMesh sub, IntVec3 cell, Owners owners, Print draft, StaticPrint keep,
        (int verts, int tris) start)
    {
        using var a = new PooledList<Vertex>(out var inside);
        using var b = new PooledList<Vertex>(out var outside);
        using var c = new PooledList<Vertex>(out var remaining);
        using var d = new PooledList<Vertex>(out var local);
        using var e = new PooledList<Vertex>(out var right);
        using var f = new PooledList<Vertex>(out var top);
        using var g = new PooledList<int>(out var localTris);
        using var h = new PooledList<int>(out var rightTris);
        using var j = new PooledList<int>(out var topTris);
        Span<Vertex> triangle = stackalloc Vertex[3];
        for (int i = start.tris; i < sub.tris.Count; i += 3)
        {
            for (int k = 0; k < 3; k++)
            {
                int index = sub.tris[i + k];
                triangle[k] = new(sub.verts[index], sub.uvs[index], sub.colors[index]);
            }

            ReadOnlySpan<Vertex> polygon = triangle;
            if (owners.east != null)
            {
                ULS_HalfPlaneClip.Clip(polygon, inside, cell.x + 1, true, false, outside);
                Append(CollectionsMarshal.AsSpan(outside), right, rightTris);
                polygon = CollectionsMarshal.AsSpan(inside);
            }

            if (owners.north != null)
            {
                ULS_HalfPlaneClip.Clip(polygon, remaining, cell.z + 1, false, false, outside);
                Append(CollectionsMarshal.AsSpan(outside), top, topTris);
                polygon = CollectionsMarshal.AsSpan(remaining);
            }

            Append(polygon, local, localTris);
        }

        if (draft != null)
        {
            draft.self.Add(sub.material, local, localTris);
            draft.east.Add(sub.material, right, rightTris);
            draft.north.Add(sub.material, top, topTris);
            return;
        }

        int count = sub.verts.Count - start.verts;
        sub.tris.RemoveRange(start.tris, sub.tris.Count - start.tris);
        sub.verts.RemoveRange(start.verts, count);
        sub.uvs.RemoveRange(start.verts, count);
        sub.colors.RemoveRange(start.verts, count);
        if (keep.self)
        {
            Write(local, localTris);
        }

        if (keep.east)
        {
            Write(right, rightTris);
        }

        if (keep.north)
        {
            Write(top, topTris);
        }

        void Write(List<Vertex> vertices, List<int> triangles)
        {
            int offset = sub.verts.Count;
            foreach (var v in vertices)
            {
                sub.verts.Add(v.point);
                sub.uvs.Add(v.uv);
                sub.colors.Add(v.color);
            }

            foreach (int index in triangles)
            {
                sub.tris.Add(offset + index);
            }
        }

        static void Append(ReadOnlySpan<Vertex> polygon, List<Vertex> vertices, List<int> triangles)
        {
            if (polygon.Length >= 3)
            {
                ULS_HalfPlaneClip.AppendFanTriangles(triangles, vertices.Count, polygon.Length);
                vertices.AddRange(polygon);
            }
        }
    }
}
