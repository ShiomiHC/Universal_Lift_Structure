namespace Universal_Lift_Structure;

[Flags]
internal enum ULS_CellChangeKind : ushort
{
    None = 0,
    Buildings = 1 << 0,
    Things = 1 << 1,
    GroundCover = 1 << 2,
    ControllerGlow = 1 << 3,
    RunFootprint = 1 << 4,
    SunShadowLayer = 1 << 5,
    ThingsLayer = 1 << 6,
    HeldLayer = 1 << 7,
    Terrain = 1 << 8,
    Cracks = 1 << 9,
}

internal interface IULS_CellReader
{
    void Invalidate(CellRect changed, ULS_CellChangeKind kind);
}

internal sealed class ULS_CellInvalidationIndex
{
    private sealed class Registration
    {
        internal IULS_CellReader reader;
        internal CellRect rect;
        internal ULS_CellChangeKind kinds;
        internal int dispatchSerial;
    }

    private readonly Map map;
    private readonly Dictionary<IULS_CellReader, Registration> byReader =
        new Dictionary<IULS_CellReader, Registration>(ReferenceEqualityComparer.Instance);
    private List<Registration>[] buckets;
    private int sectionsX;
    private int serial;
    private int dispatchDepth;
    private readonly List<IULS_CellReader> hitsScratch = new List<IULS_CellReader>();

    internal ULS_CellInvalidationIndex(Map map)
    {
        this.map = map;
    }

    internal void Register(IULS_CellReader reader, CellRect readRect, ULS_CellChangeKind kinds)
    {
        CellRect clipped = readRect.ClipInsideMap(map);
        if (clipped.IsEmpty || kinds == ULS_CellChangeKind.None)
        {
            Unregister(reader);
            return;
        }

        EnsureBuckets();
        if (byReader.TryGetValue(reader, out Registration registration))
        {
            if (registration.rect == clipped && registration.kinds == kinds)
            {
                return;
            }

            RemoveFromBuckets(registration);
        }
        else
        {
            registration = new Registration { reader = reader };
            byReader.Add(reader, registration);
        }

        registration.rect = clipped;
        registration.kinds = kinds;
        AddToBuckets(registration);
    }

    internal void Unregister(IULS_CellReader reader)
    {
        if (byReader.Remove(reader, out Registration registration))
        {
            RemoveFromBuckets(registration);
        }
    }

    internal void Report(CellRect changed, ULS_CellChangeKind kind)
    {
        int reportSerial = ++serial;
        if (byReader.Count == 0 || kind == ULS_CellChangeKind.None)
        {
            return;
        }

        CellRect clipped = changed.ClipInsideMap(map);
        if (clipped.IsEmpty)
        {
            return;
        }

        List<IULS_CellReader> hits = dispatchDepth == 0 ? hitsScratch : new List<IULS_CellReader>();
        int minX = clipped.minX / Section.Size;
        int maxX = clipped.maxX / Section.Size;
        int minZ = clipped.minZ / Section.Size;
        int maxZ = clipped.maxZ / Section.Size;
        for (int sz = minZ; sz <= maxZ; sz++)
        {
            for (int sx = minX; sx <= maxX; sx++)
            {
                List<Registration> bucket = buckets[sz * sectionsX + sx];
                if (bucket == null)
                {
                    continue;
                }

                for (int i = 0; i < bucket.Count; i++)
                {
                    Registration registration = bucket[i];
                    if (registration.dispatchSerial != reportSerial && (registration.kinds & kind) != 0 &&
                        registration.rect.Overlaps(clipped))
                    {
                        registration.dispatchSerial = reportSerial;
                        hits.Add(registration.reader);
                    }
                }
            }
        }

        dispatchDepth++;
        try
        {
            for (int i = 0; i < hits.Count; i++)
            {
                hits[i].Invalidate(clipped, kind);
            }
        }
        finally
        {
            dispatchDepth--;
            hits.Clear();
        }
    }


    private void EnsureBuckets()
    {
        if (buckets != null)
        {
            return;
        }

        sectionsX = (map.Size.x + Section.Size - 1) / Section.Size;
        int sectionsZ = (map.Size.z + Section.Size - 1) / Section.Size;
        buckets = new List<Registration>[sectionsX * sectionsZ];
    }

    private void AddToBuckets(Registration registration)
    {
        CellRect rect = registration.rect;
        for (int sz = rect.minZ / Section.Size; sz <= rect.maxZ / Section.Size; sz++)
        {
            for (int sx = rect.minX / Section.Size; sx <= rect.maxX / Section.Size; sx++)
            {
                int index = sz * sectionsX + sx;
                (buckets[index] ??= new List<Registration>()).Add(registration);
            }
        }
    }

    private void RemoveFromBuckets(Registration registration)
    {
        CellRect rect = registration.rect;
        for (int sz = rect.minZ / Section.Size; sz <= rect.maxZ / Section.Size; sz++)
        {
            for (int sx = rect.minX / Section.Size; sx <= rect.maxX / Section.Size; sx++)
            {
                buckets[sz * sectionsX + sx].Remove(registration);
            }
        }
    }
}
