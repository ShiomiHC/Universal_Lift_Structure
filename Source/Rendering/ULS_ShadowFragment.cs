namespace Universal_Lift_Structure;

internal sealed class ULS_ShadowFragment
{
    private static long lastStamp;

    internal readonly List<Vector3> verts = new List<Vector3>();
    internal readonly List<Color32> colors = new List<Color32>();
    internal readonly List<int> tris = new List<int>();

    internal long Stamp { get; private set; }

    internal void Fill(List<Vector3> sourceVerts, List<Color32> sourceColors, List<int> sourceTris)
    {
        verts.Clear();
        colors.Clear();
        tris.Clear();
        verts.AddRange(sourceVerts);
        colors.AddRange(sourceColors);
        tris.AddRange(sourceTris);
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

    internal void Clear()
    {
        aging.Clear(null);
    }
}
