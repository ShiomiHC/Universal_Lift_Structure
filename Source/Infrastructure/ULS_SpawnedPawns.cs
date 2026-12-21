namespace Universal_Lift_Structure;

internal readonly struct ULS_SpawnedPawns
{
    private readonly Map map;

    public ULS_SpawnedPawns(Map map)
    {
        this.map = map;
    }

    public Enumerator GetEnumerator()
    {
#pragma warning disable RS0030
        return new Enumerator(map, map.mapPawns.AllPawnsSpawned);
#pragma warning restore RS0030
    }

    internal struct Enumerator
    {
        private readonly Map map;
        private readonly IReadOnlyList<Pawn> pawns;
        private int index;

        public Enumerator(Map map, IReadOnlyList<Pawn> pawns)
        {
            this.map = map;
            this.pawns = pawns;
            index = -1;
        }

        public Pawn Current => pawns[index];

        public bool MoveNext()
        {
            while (++index < pawns.Count)
            {
                if (pawns[index].Map == map)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
