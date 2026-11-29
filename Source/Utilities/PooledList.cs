namespace Universal_Lift_Structure;

public readonly ref struct PooledList<T>
{
    public readonly List<T> List;

    public PooledList(out List<T> list)
    {
        List = SimplePool<List<T>>.Get();
        List.Clear();
        list = List;
    }

    public void Dispose()
    {
        List.Clear();
        SimplePool<List<T>>.Return(List);
    }
}

public readonly ref struct PooledHashSet<T>
{
    public readonly HashSet<T> Set;

    public PooledHashSet(out HashSet<T> set)
    {
        Set = SimplePool<HashSet<T>>.Get();
        Set.Clear();
        set = Set;
    }

    public void Dispose()
    {
        Set.Clear();
        SimplePool<HashSet<T>>.Return(Set);
    }
}
