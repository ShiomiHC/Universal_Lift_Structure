using System.Collections;
using System.Reflection;

namespace Universal_Lift_Structure;

[HarmonyPatch]
public static class Patch_VacuumPortalExchange
{
    private delegate bool DirectPathProbe(VacuumComponent component, Room room, out HashSet<IntVec3> warning);

    private static MethodBase target;
    private static FieldInfo roomGroups;
    private static FieldInfo adjacent;
    private static FieldInfo directWarnings;
    private static FieldInfo hasDirectPath;
    private static DirectPathProbe probeDirectPath;

    public static bool Prepare(MethodBase original)
    {
        if (original != null)
        {
            return true;
        }

        Type groupData = AccessTools.Inner(typeof(VacuumComponent), "GroupData");
        target = AccessTools.DeclaredMethod(typeof(VacuumComponent), "MergeRoomsIntoGroups");
        roomGroups = AccessTools.Field(typeof(VacuumComponent), "roomGroups");
        MethodInfo probe = AccessTools.DeclaredMethod(typeof(VacuumComponent), "HasDirectPathToVacuum",
            new[] { typeof(Room), typeof(HashSet<IntVec3>).MakeByRefType() });
        adjacent = groupData == null ? null : AccessTools.Field(groupData, "adjacent");
        directWarnings = groupData == null ? null : AccessTools.Field(groupData, "directWarnings");
        hasDirectPath = groupData == null ? null : AccessTools.Field(groupData, "hasDirectPathToVacuum");
        if (target == null || roomGroups == null || probe == null || adjacent == null || directWarnings == null ||
            hasDirectPath == null)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_PortalDoor_VacuumPatchMissing", ULS_LogLocate.VanillaMember("VacuumComponent.MergeRoomsIntoGroups / roomGroups / HasDirectPathToVacuum / GroupData.adjacent / directWarnings / hasDirectPathToVacuum"));
            return false;
        }

        probeDirectPath = AccessTools.MethodDelegate<DirectPathProbe>(probe);
        return true;
    }

    public static MethodBase TargetMethod() => target;

    public static void Postfix(VacuumComponent __instance)
    {
        Map map = __instance.map;
        if (!ULS_MapComps.TryGet(map, out _, out ULS_AutoGroupMapComponent autoComp) || autoComp == null)
        {
            return;
        }

        using var pooled = new PooledList<IntVec3>(out var openCells);
        autoComp.Portals.CopyPortalCells(openCells, open: true);
        if (openCells.Count == 0)
        {
            return;
        }

        var groups = (IDictionary)roomGroups.GetValue(__instance);
        var pending = new HashSet<IntVec3>(openCells);
        while (pending.Count > 0)
        {
            LinkBlock(map, TakeBlock(pending), groups);
        }

        foreach (DictionaryEntry entry in groups)
        {
            if (!(bool)hasDirectPath.GetValue(entry.Value) &&
                probeDirectPath(__instance, (Room)entry.Key, out HashSet<IntVec3> warning))
            {
                hasDirectPath.SetValue(entry.Value, true);
                directWarnings.SetValue(entry.Value, warning);
            }
        }
    }

    private static HashSet<IntVec3> TakeBlock(HashSet<IntVec3> pending)
    {
        var block = new HashSet<IntVec3>();
        var frontier = new Queue<IntVec3>();
        IntVec3 first = pending.First();
        pending.Remove(first);
        frontier.Enqueue(first);
        while (frontier.TryDequeue(out IntVec3 cell))
        {
            block.Add(cell);
            foreach (IntVec3 direction in GenAdj.CardinalDirections)
            {
                if (pending.Remove(cell + direction))
                {
                    frontier.Enqueue(cell + direction);
                }
            }
        }

        return block;
    }

    private static void LinkBlock(Map map, HashSet<IntVec3> block, IDictionary groups)
    {
        var inner = new HashSet<Room>();
        foreach (IntVec3 cell in block)
        {
            if (cell.GetRoom(map) is { } room)
            {
                inner.Add(room);
            }
        }

        var outer = new Dictionary<Room, List<IntVec3>>();
        foreach (IntVec3 cell in block)
        {
            foreach (IntVec3 direction in GenAdj.CardinalDirections)
            {
                IntVec3 beside = cell + direction;
                if (block.Contains(beside) || !beside.InBounds(map) ||
                    beside.GetEdifice(map) is { ExchangeVacuum: false } ||
                    beside.GetRoom(map) is not { } room || inner.Contains(room))
                {
                    continue;
                }

                if (!outer.TryGetValue(room, out List<IntVec3> touching))
                {
                    outer[room] = touching = new List<IntVec3>();
                }

                touching.Add(cell);
            }
        }

        foreach (KeyValuePair<Room, List<IntVec3>> far in outer)
        {
            foreach (Room near in outer.Keys)
            {
                if (near != far.Key)
                {
                    AddAdjacent(groups, near, far.Key, far.Value);
                }
            }

            foreach (Room portalRoom in inner)
            {
                AddAdjacent(groups, portalRoom, far.Key, far.Value);
            }
        }
    }

    private static void AddAdjacent(IDictionary groups, Room room, Room other, List<IntVec3> cells)
    {
        if (!groups.Contains(room))
        {
            return;
        }

        var links = (Dictionary<Room, HashSet<IntVec3>>)adjacent.GetValue(groups[room]);
        if (!links.TryGetValue(other, out HashSet<IntVec3> set))
        {
            links[other] = set = SimplePool<HashSet<IntVec3>>.Get();
        }

        set.AddRange(cells);
    }
}
