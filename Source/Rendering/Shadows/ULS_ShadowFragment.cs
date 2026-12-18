namespace Universal_Lift_Structure;

internal sealed class ULS_ShadowFragment
{
    private static long lastStamp;

    internal readonly List<Vector3> verts = new List<Vector3>();
    internal readonly List<Color32> colors = new List<Color32>();
    internal readonly List<int> tris = new List<int>();

    internal readonly List<Vector2> uvs = new List<Vector2>();
    internal readonly List<Vector3> uv2s = new List<Vector3>();

    internal int maxSlot = -1;

    internal long Stamp { get; private set; }

    internal List<ULS_LiftClipLines> pieceLines;

    internal void SealCracks() => Stamp = ++lastStamp;

    internal void Fill(List<Vector3> sourceVerts, List<Color32> sourceColors, List<int> sourceTris)
    {
        verts.Clear();
        colors.Clear();
        tris.Clear();
        verts.AddRange(sourceVerts);
        colors.AddRange(sourceColors);
        tris.AddRange(sourceTris);
        uvs.Clear();
        uv2s.Clear();
        maxSlot = -1;
        Stamp = ++lastStamp;
    }

    internal void Fill(List<Vector3> sourceVerts, List<Color32> sourceColors, List<int> sourceTris,
        List<Vector2> sourceUvs, int sourceMaxSlot)
    {
        verts.Clear();
        colors.Clear();
        tris.Clear();
        uvs.Clear();
        uv2s.Clear();
        verts.AddRange(sourceVerts);
        colors.AddRange(sourceColors);
        tris.AddRange(sourceTris);
        uvs.AddRange(sourceUvs);
        maxSlot = sourceMaxSlot;
        Stamp = ++lastStamp;
    }

    internal void Fill(List<Vector3> sourceVerts, List<int> sourceTris, List<Vector2> sourceUvs,
        List<Vector3> sourceUv2s, int sourceMaxSlot)
    {
        verts.Clear();
        colors.Clear();
        tris.Clear();
        uvs.Clear();
        uv2s.Clear();
        verts.AddRange(sourceVerts);
        tris.AddRange(sourceTris);
        uvs.AddRange(sourceUvs);
        uv2s.AddRange(sourceUv2s);
        maxSlot = sourceMaxSlot;
        Stamp = ++lastStamp;
    }
}

internal sealed class ULS_FrameFragmentCache<TKey> where TKey : IEquatable<TKey>
{
    private readonly ULS_FrameAging<TKey, ULS_ShadowFragment> aging =
        new ULS_FrameAging<TKey, ULS_ShadowFragment>();

    internal bool IsEmpty => aging.Count == 0 && aging.FreeCount == 0;

    internal bool TryGet(in TKey key, out ULS_ShadowFragment fragment)
    {
        return aging.TryGet(key, out fragment);
    }

    internal ULS_ShadowFragment Rent()
    {
        return aging.TryPopFree(out ULS_ShadowFragment fragment) ? fragment : new ULS_ShadowFragment();
    }

    internal void Add(in TKey key, ULS_ShadowFragment fragment)
    {
        aging.Add(key, fragment);
    }

    internal void RemoveWhere(Func<TKey, bool> match)
    {
        aging.RemoveWhere(match);
    }

    internal void Clear()
    {
        aging.Clear(null);
    }
}
