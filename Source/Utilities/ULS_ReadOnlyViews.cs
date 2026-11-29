namespace Universal_Lift_Structure;

internal readonly struct ULS_ReadOnlySetView<T>
{
    private readonly HashSet<T> set;

    public ULS_ReadOnlySetView(HashSet<T> set)
    {
        this.set = set;
    }

    public static implicit operator ULS_ReadOnlySetView<T>(HashSet<T> set) => new(set);

    public int Count => set.Count;

    public bool Contains(T item) => set.Contains(item);

    public HashSet<T>.Enumerator GetEnumerator() => set.GetEnumerator();
}

internal readonly struct ULS_ReadOnlyListView<T>
{
    private readonly List<T> list;

    public ULS_ReadOnlyListView(List<T> list)
    {
        this.list = list;
    }

    public static implicit operator ULS_ReadOnlyListView<T>(List<T> list) => new(list);

    public int Count => list.Count;

    public T this[int index] => list[index];

    public List<T>.Enumerator GetEnumerator() => list.GetEnumerator();
}
