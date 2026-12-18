using static Universal_Lift_Structure.ULS_CrackPrinting;

namespace Universal_Lift_Structure;

internal sealed class ULS_LiftCracks : IULS_CellReader
{
    private readonly record struct Item(Source source, CellRect clip, CellRect drawBounds, float height);
    private sealed class Piece
    {
        internal Item item;
        internal Print own;
        internal Part west;
        internal Part south;
        internal float minZ;
        internal ULS_LiftClipLines lines;
    }

    private sealed class Fragment
    {
        internal readonly ULS_ShadowFragment mesh = new() { pieceLines = new() };
        internal readonly List<Piece> pieces = new();

        internal void Append(Piece piece, Vertex[] vertices, int[] triangles)
        {
            if (pieces.Count == 0 || pieces[^1] != piece)
            {
                pieces.Add(piece);
                mesh.pieceLines.Add(default);
            }

            int start = mesh.verts.Count;
            foreach (var vertex in vertices)
            {
                mesh.verts.Add(new Vector3(vertex.point.x, 0f, vertex.point.z));
                mesh.uvs.Add(new Vector2(vertex.uv.x, vertex.uv.y));
                mesh.colors.Add(vertex.color);
                mesh.uv2s.Add(new Vector3(pieces.Count - 1, 0f, 0f));
            }

            foreach (int index in triangles)
            {
                mesh.tris.Add(start + index);
            }
        }
    }

    private bool dirty = true;
    private int runsVersion;
    private int viewVersion;
    private readonly List<ULS_PlatformContentItem> content = new();
    private readonly Dictionary<Building, Print> prints = new();
    private readonly Dictionary<Building, Piece> pieces = new();
    private readonly Dictionary<(Material material, float height), Fragment> fragments = new();

    public void Invalidate(CellRect changed, ULS_CellChangeKind kind) => dirty = true;

    internal void Draw(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, CellRect viewRect)
    {
        var items = context.PlatformContent();
        var view = context.groupComp.RenderView;
        if (dirty || runsVersion != view.LiftRunsVersion || viewVersion != context.run.viewVersion || ContentChanged(items))
        {
            dirty = false;
            runsVersion = view.LiftRunsVersion;
            viewVersion = context.run.viewVersion;
            Refresh(context, items);
        }

        if (fragments.Count == 0)
        {
            return;
        }

        foreach (Piece piece in pieces.Values)
        {
            Item item = piece.item;
            piece.lines = ULS_GroupLiftDraw.ThingDrawable(context.map, item.source.building.def,
                item.source.cell, item.drawBounds, viewRect)
                ? Lines(context, bounds, item, piece.minZ)
                : ULS_LiftClipLines.Unbounded with { south = float.PositiveInfinity };
        }

        foreach (var (key, fragment) in fragments)
        {
            bool visible = false;
            for (int i = 0; i < fragment.pieces.Count; i++)
            {
                var lines = fragment.pieces[i].lines;
                visible |= !float.IsPositiveInfinity(lines.south);
                fragment.mesh.pieceLines[i] = lines;
            }

            if (visible)
            {
                Vector3 offset = context.motion.offset + new Vector3(0f, key.height, -context.effectiveSink);
                ULS_LiftShadowBatch.Add(ULS_LiftShadowBatch.Layer.Cracks, fragment.mesh, Matrix4x4.Translate(offset),
                    key.material, "uls_lift_cracks");
            }
        }
    }

    private bool ContentChanged(IReadOnlyList<ULS_PlatformContentItem> items)
    {
        if (items.Count != content.Count)
        {
            return true;
        }

        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] != content[i])
            {
                return true;
            }
        }

        return false;
    }

    private static ULS_LiftClipLines Lines(ULS_GroupDrawContext context, ULS_ShaftBounds bounds, Item item, float minZ)
    {
        if (!context.motion.shaftClip)
        {
            return ULS_LiftClipLines.Unbounded;
        }

        CellRect rect = item.clip;
        float south = ULS_LiftOverhang.SouthBoundary(rect, bounds);
        var starts = context.EdgeStarts;
        bool ownPinned = starts.Pinned(item.source.building);
        float body = starts.StartOffset(rect, bounds, 0f, ownPinned, out bool pinned);
        float start = pinned ? 0f : Math.Min(body, minZ - south);
        float bodyLine = ULS_LiftClipRenderer.SouthClipLineRel(south, body, context.effectiveSink);
        var lines = ULS_SideClipFrame.For(rect, bounds, 0f).Lines(bodyLine, context.visible01);
        return lines with { south = ULS_LiftClipRenderer.SouthClipLineRel(south, start, context.effectiveSink) };
    }

    private void Refresh(ULS_GroupDrawContext context, IReadOnlyList<ULS_PlatformContentItem> items)
    {
        using var a = new PooledHashSet<Building>(out var selected);
        using var b = new PooledHashSet<Building>(out var current);
        bool changed = false;
        CellRect read = CellRect.Empty;
        foreach (var cell in context.memberCells)
        {
            read = read.IsEmpty ? CellRect.SingleCell(cell) : read.Encapsulate(CellRect.SingleCell(cell));
        }

        for (int i = 0; i < context.StructureCount; i++)
        {
            var item = context.StructureAt(i);
            Visit(new Source(item.structure, item.drawCell, item.drawRot),
                GenAdj.OccupiedRect(item.drawCell, item.drawRot, item.structure.def.Size), item.drawBounds,
                AltitudeLayer.Building.AltitudeFor());
        }

        content.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            content.Add(item);
            if (item.thing is Building building)
            {
                CellRect clip = ULS_PlatformContentDraw.ClipRect(building, item.rootCell, item.rot);
                Visit(new Source(building, item.rootCell, item.rot), clip, clip.ExpandedBy(1), building.def.Altitude);
            }
        }

        var index = context.groupComp.RenderView.CellIndex;
        index.Register(this, read.ExpandedBy(1), ULS_CellChangeKind.Buildings | ULS_CellChangeKind.Cracks);
        foreach (Building building in prints.Keys)
        {
            if (!selected.Contains(building))
            {
                prints.Remove(building);
            }
        }

        foreach (Building building in pieces.Keys)
        {
            if (!current.Contains(building))
            {
                pieces.Remove(building);
                changed = true;
            }
        }

        if (changed)
        {
            RebuildFragments();
        }

        void Visit(Source source, CellRect clip, CellRect drawBounds, float altitude)
        {
            read = read.IsEmpty ? clip : read.Encapsulate(clip);
            Building building = source.building;
            if (!Eligible(building) || Get(source) is not { } own || !current.Add(building))
            {
                return;
            }

            Part west = null;
            Part south = null;
            if (BuildingsDamageSectionLayerUtility.UsesLinkableCornersAndEdges(building))
            {
                west = Get(Neighbor(context.map, building.def, source.cell + IntVec3.West))?.east;
                south = Get(Neighbor(context.map, building.def, source.cell + IntVec3.South))?.north;
            }

            var item = new Item(source, clip, drawBounds, altitude + 15f / 82f);
            if (pieces.TryGetValue(building, out Piece old) && old.item == item && old.own == own &&
                old.west == west && old.south == south)
            {
                return;
            }

            changed = true;
            pieces[building] = new Piece
            {
                item = item, own = own, west = west, south = south,
                minZ = Math.Min(own.self.south, Math.Min(west?.south ?? float.PositiveInfinity,
                    south?.south ?? float.PositiveInfinity))
            };
        }

        Print Get(Source source)
        {
            if (source.building == null)
            {
                return null;
            }

            prints.TryGetValue(source.building, out Print cached);
            if (selected.Add(source.building))
            {
                cached = Select(context.groupComp, source, cached);
                prints[source.building] = cached;
            }

            return cached;
        }
    }

    private void RebuildFragments()
    {
        fragments.Clear();
        foreach (Piece piece in pieces.Values)
        {
            Append(piece, piece.own.self);
            Append(piece, piece.west);
            Append(piece, piece.south);
        }

        foreach (var fragment in fragments.Values)
        {
            fragment.mesh.SealCracks();
        }

        void Append(Piece piece, Part part)
        {
            if (part == null)
            {
                return;
            }

            foreach (var segment in part.segments)
            {
                var key = (segment.material, piece.item.height);
                if (!fragments.TryGetValue(key, out Fragment fragment))
                {
                    fragments.Add(key, fragment = new Fragment());
                }

                fragment.Append(piece, segment.vertices, segment.triangles);
            }
        }
    }
}
