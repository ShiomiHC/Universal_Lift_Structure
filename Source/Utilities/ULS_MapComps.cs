using System.Runtime.CompilerServices;

namespace Universal_Lift_Structure;

public static class ULS_MapComps
{
    private sealed class Entry
    {
        public ULS_ControllerGroupMapComponent groupComp;

        public ULS_AutoGroupMapComponent autoComp;
    }

    private static readonly ConditionalWeakTable<Map, Entry> Table = new();

    public static bool TryGet(Map map,
        out ULS_ControllerGroupMapComponent groupComp,
        out ULS_AutoGroupMapComponent autoComp)
    {
        groupComp = null;
        autoComp = null;
        if (map == null)
        {
            return false;
        }

        Entry entry = Table.GetValue(map, Create);
        if (entry.groupComp == null)
        {
            entry.groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        }

        if (entry.autoComp == null)
        {
            entry.autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        }

        groupComp = entry.groupComp;
        autoComp = entry.autoComp;
        return groupComp != null;
    }

    private static Entry Create(Map _)
    {
        return new Entry();
    }
}
