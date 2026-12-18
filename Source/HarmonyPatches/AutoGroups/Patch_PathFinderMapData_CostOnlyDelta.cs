using System.Reflection;
using System.Runtime.CompilerServices;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(PathFinderMapData), nameof(PathFinderMapData.Notify_CellDelta), typeof(IntVec3))]
public static class Patch_PathFinderMapData_CostOnlyDelta
{
    private static readonly string[] CostFieldNames = { "normalCost", "fenceBlockedCost", "flyingCost" };

    private static readonly ConditionalWeakTable<PathFinderMapData, CostOnlySource> Sources = new();

    private static FieldInfo[] costFields;

    private static IntVec3 s_Cell = IntVec3.Invalid;
    private static bool s_WalkableBefore;

    public static bool Prepare(MethodBase original)
    {
        if (original != null)
        {
            return true;
        }

        costFields = CostFieldNames.Select(name => AccessTools.Field(typeof(PathFinderMapData), name)).ToArray();
        if (costFields.All(field => field != null && field.FieldType == typeof(CostSource)))
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Error_Internal_AutoGroup_CostOnlyDeltaPatchMissing",
            ULS_LogLocate.VanillaMember("PathFinderMapData." + string.Join(" / ", CostFieldNames)));
        return false;
    }

    internal static void Recalculate(Map map, IntVec3 cell, bool keepFacts)
    {
        if (!map.pathing.IncrementalDirtyingDisabled)
        {
            s_WalkableBefore = cell.WalkableByAny(map);
            s_Cell = cell;
        }

        try
        {
            if (keepFacts)
            {
                Patch_AutoGroupPathing.RecalculateKeepingFacts(map, cell);
            }
            else
            {
                map.pathing.RecalculatePerceivedPathCostAt(cell);
            }
        }
        finally
        {
            s_Cell = IntVec3.Invalid;
        }
    }

    public static bool Prefix(PathFinderMapData __instance, Map ___map, IntVec3 cell)
    {
        if (cell != s_Cell || cell.WalkableByAny(___map) != s_WalkableBefore)
        {
            return true;
        }

        Sources.GetValue(__instance, Register).Add(cell);
        return false;
    }

    private static CostOnlySource Register(PathFinderMapData data)
    {
        var source = new CostOnlySource(costFields.Select(field => (CostSource)field.GetValue(data)).ToArray());
        data.RegisterSource(source);
        return source;
    }

    private sealed class CostOnlySource : IPathFinderDataSource
    {
        private readonly CostSource[] costs;
        private readonly HashSet<IntVec3> pending = new();
        private readonly List<IntVec3> cells = new();

        internal CostOnlySource(CostSource[] costs)
        {
            this.costs = costs;
        }

        internal void Add(IntVec3 cell)
        {
            if (pending.Add(cell))
            {
                cells.Add(cell);
            }
        }

        public void ComputeAll(IEnumerable<PathRequest> requests) => Clear();

        public bool UpdateIncrementally(IEnumerable<PathRequest> requests, List<IntVec3> cellDeltas)
        {
            if (cells.Count == 0)
            {
                return false;
            }

            foreach (CostSource cost in costs)
            {
                cost.UpdateIncrementally(requests, cells);
            }

            Clear();
            return true;
        }

        public void Dispose()
        {
        }

        private void Clear()
        {
            pending.Clear();
            cells.Clear();
        }
    }
}
