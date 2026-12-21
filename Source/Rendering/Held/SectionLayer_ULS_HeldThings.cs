namespace Universal_Lift_Structure;

public sealed class SectionLayer_ULS_HeldThings : SectionLayer_ThingsGeneral
{
    private struct Span
    {
        internal LayerSubMesh subMesh;
        internal int vertStart;
        internal int vertCount;
        internal int triStart;
        internal int triCount;
    }

    private sealed class FreshMesh
    {
        internal Material material;
        internal readonly List<Vector3> verts = new List<Vector3>();
        internal readonly List<int> tris = new List<int>();
        internal readonly List<Color32> colors = new List<Color32>();
        internal readonly List<Vector3> uvs = new List<Vector3>();
        internal readonly List<Vector3> uvsChannelTwo = new List<Vector3>();
        internal readonly List<Vector3> normals = new List<Vector3>();

        internal void CopyFrom(LayerSubMesh source)
        {
            material = source.material;
            verts.AddRange(source.verts);
            tris.AddRange(source.tris);
            colors.AddRange(source.colors);
            uvs.AddRange(source.uvs);
            uvsChannelTwo.AddRange(source.uvsChannelTwo);
            normals.AddRange(source.normals);
        }

        internal void Clear()
        {
            material = null;
            verts.Clear();
            tris.Clear();
            colors.Clear();
            uvs.Clear();
            uvsChannelTwo.Clear();
            normals.Clear();
        }
    }

    private sealed class Piece
    {
        internal Thing thing;
        internal readonly List<Span> spans = new List<Span>();
        internal bool reprinted;
        internal readonly List<FreshMesh> fresh = new List<FreshMesh>();
        internal readonly List<Span> freshSpans = new List<Span>();
    }

    private readonly List<Piece> pieces = new List<Piece>();
    private readonly Stack<Piece> piecePool = new Stack<Piece>();
    private readonly Stack<FreshMesh> freshPool = new Stack<FreshMesh>();
    private readonly HashSet<LayerSubMesh> pendingSubMeshes = new HashSet<LayerSubMesh>();
    private readonly HashSet<Material> pendingMaterials = new HashSet<Material>();
    private readonly List<int> vertMarks = new List<int>();
    private readonly List<int> triMarks = new List<int>();
    private readonly List<Vector3> scratchVerts = new List<Vector3>();
    private readonly List<int> scratchTris = new List<int>();
    private readonly List<Color32> scratchColors = new List<Color32>();
    private readonly List<Vector3> scratchUvs = new List<Vector3>();
    private readonly List<Vector3> scratchUvsChannelTwo = new List<Vector3>();
    private readonly List<Vector3> scratchNormals = new List<Vector3>();
    private CellRect bounds;

    private bool unsliceable;
    private bool wholeRegenRequested;

    public SectionLayer_ULS_HeldThings(Section section)
        : base(section)
    {
        relevantChangeTypes = ULS_MapMeshFlagDefOf.ULS_HeldThings;
        if (!ULS_RenderDirty.CanFilterHeld)
        {
            relevantChangeTypes |= MapMeshFlagDefOf.Things;
        }
    }

    public override CellRect GetBoundaryRect() => bounds;

    public override void Regenerate()
    {
        ULS_MapComps.TryGet(Map, out ULS_ControllerGroupMapComponent groupComp, out _);
        for (int i = 0; i < pieces.Count; i++)
        {
            groupComp?.HeldReprint.ForgetHeldPiece(pieces[i].thing, this);
            Release(pieces[i]);
        }

        pieces.Clear();
        pendingSubMeshes.Clear();
        pendingMaterials.Clear();
        unsliceable = false;
        wholeRegenRequested = false;
        ClearSubMeshes(MeshParts.All);
        bounds = section.CellRect;
        if (groupComp != null && ULS_LiftPresentation.AnimationActive(Map))
        {
            foreach (IntVec3 cell in section.CellRect)
            {
                List<Thing> things = Map.thingGrid.ThingsListAt(cell);
                for (int i = 0; i < things.Count; i++)
                {
                    Thing thing = things[i];
                    if (thing.Position != cell || !ULS_HeldSet.PassesThingsLayerFilter(thing, Map, requireAddToMapMesh) ||
                        !ULS_HeldSet.IsHeld(thing))
                    {
                        continue;
                    }

                    Piece piece = Rent(thing);
                    pieces.Add(piece);
                    groupComp.HeldReprint.NoteHeldPiece(thing, this);
                    if (thing is Building building && ULS_HeldSet.PrintsInHeldLayer(groupComp, building))
                    {
                        PrintInPlace(piece);
                    }

                    bounds = bounds.Encapsulate(thing.OccupiedDrawRect());
                }
            }
        }

        for (int i = 0; i < subMeshes.Count; i++)
        {
            CheckSideLists(subMeshes[i]);
        }

        FinalizeMesh(MeshParts.All);
        groupComp?.HeldReprint.NoteHeldThingsLayerChanged(section);
    }

    internal void Reprint(ULS_ControllerGroupMapComponent groupComp, Thing thing)
    {
        Piece piece = Find(thing);
        if (piece == null)
        {
            IntVec3 cell = thing.Position;
            List<Thing> things = Map.thingGrid.ThingsListAtFast(cell);
            int order = things.IndexOf(thing);
            int index = 0;
            for (; index < pieces.Count; index++)
            {
                Thing other = pieces[index].thing;
                IntVec3 pos = other.Position;
                if (pos.z > cell.z || pos.z == cell.z && pos.x > cell.x ||
                    pos == cell && things.IndexOf(other) > order)
                {
                    break;
                }
            }

            piece = Rent(thing);
            pieces.Insert(index, piece);
            groupComp.HeldReprint.NoteHeldPiece(thing, this);
            bounds = bounds.Encapsulate(thing.OccupiedDrawRect());
        }

        if (unsliceable)
        {
            RequestWholeRegen();
            return;
        }

        MarkSpans(piece);
        ReleaseFresh(piece);
        piece.reprinted = true;
        if (thing is not Building building || !ULS_HeldSet.PrintsInHeldLayer(groupComp, building))
        {
            return;
        }

        SectionLayer_ThingsGeneral draft = groupComp.HeldReprint.HeldPrintDraft;
        ULS_PrintDraft.PrintInto(draft, building);
        for (int i = 0; i < draft.subMeshes.Count; i++)
        {
            LayerSubMesh sub = draft.subMeshes[i];
            if (sub.verts.Count > 0)
            {
                FreshMesh mesh = freshPool.Count > 0 ? freshPool.Pop() : new FreshMesh();
                mesh.CopyFrom(sub);
                piece.fresh.Add(mesh);
                pendingMaterials.Add(sub.material);
                sub.Clear(MeshParts.All);
            }
            else if (sub.tris.Count > 0)
            {
                sub.Clear(MeshParts.All);
            }
        }
    }

    internal void RemovePiece(Thing thing)
    {
        Piece piece = Find(thing);
        if (piece == null)
        {
            return;
        }

        if (unsliceable)
        {
            RequestWholeRegen();
        }
        else
        {
            MarkSpans(piece);
        }

        pieces.Remove(piece);
        Release(piece);
    }

    internal void ApplyPendingSplice(ULS_ControllerGroupMapComponent groupComp)
    {
        if (pendingSubMeshes.Count == 0 && pendingMaterials.Count == 0)
        {
            return;
        }

        foreach (Material material in pendingMaterials)
        {
            pendingSubMeshes.Add(GetSubMesh(material));
        }

        foreach (LayerSubMesh sub in pendingSubMeshes)
        {
            Rebuild(sub);
        }

        pendingSubMeshes.Clear();
        pendingMaterials.Clear();
        for (int p = 0; p < pieces.Count; p++)
        {
            Piece piece = pieces[p];
            if (!piece.reprinted)
            {
                continue;
            }

            piece.spans.Clear();
            piece.spans.AddRange(piece.freshSpans);
            piece.freshSpans.Clear();
            ReleaseFresh(piece);
            piece.reprinted = false;
        }

        RefreshSubMeshBounds();
        groupComp.HeldReprint.NoteHeldThingsLayerChanged(section);
    }

    private void PrintInPlace(Piece piece)
    {
        int before = subMeshes.Count;
        vertMarks.Clear();
        triMarks.Clear();
        for (int i = 0; i < before; i++)
        {
            vertMarks.Add(subMeshes[i].verts.Count);
            triMarks.Add(subMeshes[i].tris.Count);
        }

        TakePrintFrom(piece.thing);
        for (int i = 0; i < subMeshes.Count; i++)
        {
            LayerSubMesh sub = subMeshes[i];
            int v0 = i < before ? vertMarks[i] : 0;
            int t0 = i < before ? triMarks[i] : 0;
            if (sub.verts.Count == v0 && sub.tris.Count == t0)
            {
                continue;
            }

            piece.spans.Add(new Span
            {
                subMesh = sub,
                vertStart = v0,
                vertCount = sub.verts.Count - v0,
                triStart = t0,
                triCount = sub.tris.Count - t0,
            });
        }
    }

    private void Rebuild(LayerSubMesh sub)
    {
        scratchVerts.Clear();
        scratchTris.Clear();
        scratchColors.Clear();
        scratchUvs.Clear();
        scratchUvsChannelTwo.Clear();
        scratchNormals.Clear();
        for (int p = 0; p < pieces.Count; p++)
        {
            Piece piece = pieces[p];
            if (piece.reprinted)
            {
                for (int m = 0; m < piece.fresh.Count; m++)
                {
                    FreshMesh mesh = piece.fresh[m];
                    if (mesh.material != sub.material)
                    {
                        continue;
                    }

                    int vertStart = scratchVerts.Count;
                    int triStart = scratchTris.Count;
                    scratchVerts.AddRange(mesh.verts);
                    AppendPrefix(mesh.colors, 0, mesh.verts.Count, scratchColors, vertStart);
                    AppendPrefix(mesh.uvs, 0, mesh.verts.Count, scratchUvs, vertStart);
                    AppendPrefix(mesh.uvsChannelTwo, 0, mesh.verts.Count, scratchUvsChannelTwo, vertStart);
                    AppendPrefix(mesh.normals, 0, mesh.verts.Count, scratchNormals, vertStart);
                    for (int t = 0; t < mesh.tris.Count; t++)
                    {
                        scratchTris.Add(vertStart + mesh.tris[t]);
                    }

                    piece.freshSpans.Add(new Span
                    {
                        subMesh = sub,
                        vertStart = vertStart,
                        vertCount = mesh.verts.Count,
                        triStart = triStart,
                        triCount = mesh.tris.Count,
                    });
                }

                continue;
            }

            for (int s = 0; s < piece.spans.Count; s++)
            {
                Span span = piece.spans[s];
                if (span.subMesh != sub)
                {
                    continue;
                }

                int vertStart = scratchVerts.Count;
                int triStart = scratchTris.Count;
                AppendPrefix(sub.verts, span.vertStart, span.vertCount, scratchVerts, vertStart);
                AppendPrefix(sub.colors, span.vertStart, span.vertCount, scratchColors, vertStart);
                AppendPrefix(sub.uvs, span.vertStart, span.vertCount, scratchUvs, vertStart);
                AppendPrefix(sub.uvsChannelTwo, span.vertStart, span.vertCount, scratchUvsChannelTwo, vertStart);
                AppendPrefix(sub.normals, span.vertStart, span.vertCount, scratchNormals, vertStart);
                int shift = vertStart - span.vertStart;
                for (int t = span.triStart; t < span.triStart + span.triCount; t++)
                {
                    scratchTris.Add(sub.tris[t] + shift);
                }

                span.vertStart = vertStart;
                span.triStart = triStart;
                piece.spans[s] = span;
            }
        }

        sub.Clear(MeshParts.All);
        sub.verts.AddRange(scratchVerts);
        sub.tris.AddRange(scratchTris);
        sub.colors.AddRange(scratchColors);
        sub.uvs.AddRange(scratchUvs);
        sub.uvsChannelTwo.AddRange(scratchUvsChannelTwo);
        sub.normals.AddRange(scratchNormals);
        if (!CheckSideLists(sub))
        {
            RequestWholeRegen();
        }

        if (sub.verts.Count > 0)
        {
            sub.FinalizeMesh(MeshParts.All);
        }
    }

    private static void AppendPrefix<T>(List<T> source, int start, int count, List<T> target, int targetStart)
    {
        int available = Math.Min(source.Count - start, count);
        if (available <= 0)
        {
            return;
        }

        while (target.Count < targetStart)
        {
            target.Add(default);
        }

        for (int i = start; i < start + available; i++)
        {
            target.Add(source[i]);
        }
    }

    private bool CheckSideLists(LayerSubMesh sub)
    {
        int n = sub.verts.Count;
        if (sub.colors.Count <= n && sub.uvs.Count <= n && sub.uvsChannelTwo.Count <= n && sub.normals.Count <= n)
        {
            return true;
        }

        ULS_LogText.ReportOnce("ULS_Log_Warning_Internal_HeldLayer_SideListOverlong", section.botLeft.GetHashCode(),
            section.botLeft, sub.material?.name);
        unsliceable = true;
        return false;
    }

    private void RequestWholeRegen()
    {
        if (wholeRegenRequested)
        {
            return;
        }

        wholeRegenRequested = true;
        Map.GetComponent<ULS_ControllerGroupMapComponent>().Dirty.WholeHeld(section.botLeft);
    }

    private Piece Rent(Thing thing)
    {
        Piece piece = piecePool.Count > 0 ? piecePool.Pop() : new Piece();
        piece.thing = thing;
        return piece;
    }

    private void Release(Piece piece)
    {
        ReleaseFresh(piece);
        piece.thing = null;
        piece.spans.Clear();
        piece.freshSpans.Clear();
        piece.reprinted = false;
        piecePool.Push(piece);
    }

    private void ReleaseFresh(Piece piece)
    {
        for (int i = 0; i < piece.fresh.Count; i++)
        {
            piece.fresh[i].Clear();
            freshPool.Push(piece.fresh[i]);
        }

        piece.fresh.Clear();
    }

    private Piece Find(Thing thing)
    {
        for (int i = 0; i < pieces.Count; i++)
        {
            if (ReferenceEquals(pieces[i].thing, thing))
            {
                return pieces[i];
            }
        }

        return null;
    }

    private void MarkSpans(Piece piece)
    {
        for (int i = 0; i < piece.spans.Count; i++)
        {
            pendingSubMeshes.Add(piece.spans[i].subMesh);
        }
    }
}
