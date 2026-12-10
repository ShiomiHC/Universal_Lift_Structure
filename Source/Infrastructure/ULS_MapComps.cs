using System.Runtime.CompilerServices;

namespace Universal_Lift_Structure;

public static class ULS_MapComps
{
    private sealed class Entry
    {
        public ULS_ControllerGroupMapComponent groupComp;

        public ULS_AutoGroupMapComponent autoComp;

        public Hot hot;
    }

    private sealed class Hot
    {
        public readonly Map map;

        public readonly ULS_ControllerGroupMapComponent groupComp;

        public readonly ULS_AutoGroupMapComponent autoComp;

        public Hot(Map map, ULS_ControllerGroupMapComponent groupComp, ULS_AutoGroupMapComponent autoComp)
        {
            this.map = map;
            this.groupComp = groupComp;
            this.autoComp = autoComp;
        }
    }

    private static readonly ConditionalWeakTable<Map, Entry> Table = new();

    private static volatile Hot hot;

    public static bool TryGet(Map map,
        out ULS_ControllerGroupMapComponent groupComp,
        out ULS_AutoGroupMapComponent autoComp)
    {
        Hot current = hot;
        if (current != null && current.map == map)
        {
            groupComp = current.groupComp;
            autoComp = current.autoComp;
            return true;
        }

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
        if (groupComp != null && autoComp != null)
        {
            hot = entry.hot ??= new Hot(map, groupComp, autoComp);
        }

        return groupComp != null;
    }

    internal static void ClearHot()
    {
        hot = null;
    }

    internal static bool HotEmpty => hot == null;

    internal static void ForgetMap(ULS_MapForget forget)
    {
        if (hot?.map == forget.map)
        {
            hot = null;
        }
    }

    private static Entry Create(Map _)
    {
        return new Entry();
    }
}
