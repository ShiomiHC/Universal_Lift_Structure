namespace Universal_Lift_Structure;

internal enum ULS_GroupKeyedOp
{
    Discard,
    Copy,
    Move,
    CollectKeys
}

public partial class ULS_ControllerGroupMapComponent
{
    private const int GroupKeyedOrphanKeyBase = 0x55534B00;

    internal void ApplyGroupKeyedRows(ULS_GroupKeyedOp op, int from, int to, HashSet<int> keys = null)
    {
        Intents.ApplyGroupKeyedRows(op, from, to, keys);
        ApplyRow(op, trayOrderByGroupId, from, to, keys, row => row.Copy());
        ApplyRow(op, trayNamesByGroupId, from, to, keys, row => row.Copy());
        ApplyRow(op, disabledGroupIds, from, to, keys);
        AutoComp?.Config.ApplyGroupKeyedRows(op, from, to, keys);
    }

    internal static void ApplyRow<T>(ULS_GroupKeyedOp op, Dictionary<int, T> table, int from, int to, HashSet<int> keys,
        Func<T, T> copy = null)
    {
        if (table == null)
        {
            return;
        }

        switch (op)
        {
            case ULS_GroupKeyedOp.Discard:
                table.Remove(from);
                break;
            case ULS_GroupKeyedOp.Copy:
                table.Remove(to);
                if (table.TryGetValue(from, out T copied))
                {
                    table[to] = copy == null ? copied : copy(copied);
                }

                break;
            case ULS_GroupKeyedOp.Move:
                table.Remove(to);
                if (table.Remove(from, out T moved))
                {
                    table[to] = moved;
                }

                break;
            case ULS_GroupKeyedOp.CollectKeys:
                keys.UnionWith(table.Keys);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(op), op, null);
        }
    }

    internal static void ApplyRow(ULS_GroupKeyedOp op, HashSet<int> set, int from, int to, HashSet<int> keys)
    {
        if (set == null)
        {
            return;
        }

        switch (op)
        {
            case ULS_GroupKeyedOp.Discard:
                set.Remove(from);
                break;
            case ULS_GroupKeyedOp.Copy:
                set.Remove(to);
                if (set.Contains(from))
                {
                    set.Add(to);
                }

                break;
            case ULS_GroupKeyedOp.Move:
                bool had = set.Remove(from);
                set.Remove(to);
                if (had)
                {
                    set.Add(to);
                }

                break;
            case ULS_GroupKeyedOp.CollectKeys:
                keys.UnionWith(set);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(op), op, null);
        }
    }

    internal void DiscardGroupKeyedState(int groupId)
    {
        if (groupId < 1)
        {
            return;
        }

        TrayTab.Discard(groupId);
        membershipRevisionByGroupId.Remove(groupId);
        coverSpanByGroupId.Remove(groupId);
        trayCountByGroupId.Remove(groupId);
        verdictsByGroupId.Remove(groupId);
        problemCellCacheByGroupId.Remove(groupId);

        if (RenderView.coverCloseByGroupId.Remove(groupId, out ULS_CoverCloseCache coverClose))
        {
            RenderView.CellIndex.Unregister(coverClose);
        }

        if (!indexBuilt || rebuildInProgress)
        {
            return;
        }

        if (controllerCellsByGroupId.ContainsKey(groupId))
        {
            ULS_LogText.Report("ULS_Log_Error_Internal_GroupMap_DiscardGroupKeyedInIndex", map, groupId);
            return;
        }

        ApplyGroupKeyedRows(ULS_GroupKeyedOp.Discard, groupId, groupId);
        DiscardConsoleClaims(groupId);
        AutoComp?.DiscardGroupRecord(groupId);
        PowerSupply.DiscardDevPowered(groupId);
    }

    internal void DiscardGroupKeyedStateNotInIndex(bool reportFound)
    {
        if (!indexBuilt || rebuildInProgress)
        {
            return;
        }

        using var _ = new PooledHashSet<int>(out var keys);
        ApplyGroupKeyedRows(ULS_GroupKeyedOp.CollectKeys, 0, 0, keys);
        foreach (int groupId in keys)
        {
            if (controllerCellsByGroupId.ContainsKey(groupId) ||
                (reportFound && Landing.landingConfigGroupIds.Contains(groupId)))
            {
                continue;
            }

            if (reportFound)
            {
                ULS_LogText.ReportOnce("ULS_Log_Warning_Save_GroupMap_GroupKeyedStateOrphan",
                    GroupKeyedOrphanKeyBase + groupId, map, groupId);
            }

            if (groupId < 1)
            {
                ApplyGroupKeyedRows(ULS_GroupKeyedOp.Discard, groupId, groupId);
            }
            else
            {
                DiscardGroupKeyedState(groupId);
            }
        }
    }
}
