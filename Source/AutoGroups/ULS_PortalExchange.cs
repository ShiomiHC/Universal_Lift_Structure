namespace Universal_Lift_Structure;

internal sealed class ULS_PortalExchange
{
    private readonly ULS_AutoGroupMapComponent autoComp;

    internal ULS_PortalExchange(ULS_AutoGroupMapComponent autoComp)
    {
        this.autoComp = autoComp;
    }

    internal void TickPortalTemperature()
    {
        BuildingProperties vanillaDoor = ThingDefOf.Door.building;
        int tick = Find.TickManager.TicksGame;
        if (tick % vanillaDoor.doorTempEqualizeIntervalOpen == 0)
        {
            EqualizePortals(open: true, vanillaDoor.doorTempEqualizeRate);
        }

        if (tick % vanillaDoor.doorTempEqualizeIntervalClosed == 0)
        {
            EqualizePortals(open: false, 0f);
        }
    }

    private void EqualizePortals(bool open, float rate)
    {
        using var pooled = new PooledList<IntVec3>(out var cells);
        CopyPortalCells(cells, open);
        for (int i = 0; i < cells.Count; i++)
        {
            GenTemperature.EqualizeTemperaturesThroughBuilding(
                autoComp.GroupComp.PassageControllerAt(cells[i]), rate, twoWay: false);
        }
    }

    internal void CopyPortalCells(List<IntVec3> cells, bool open)
    {
        cells.Clear();
        using var pooled = new PooledList<IntVec3>(out var groupCells);
        foreach (KeyValuePair<int, ULS_AutoGroupRecord> entry in autoComp.recordByGroupId)
        {
            if (entry.Value.kind == ULS_PassageGroupKind.Door)
            {
                autoComp.GroupComp.CopyGroupControllerCells(entry.Key, groupCells);
                AddPortals(groupCells, cells, open);
            }
        }

        foreach (ULS_GroupLiftRun run in autoComp.GroupComp.LiftRuns.InFlightLiftRuns)
        {
            if (autoComp.TryGetGroupKind(run.groupId, out ULS_PassageGroupKind kind) && kind == ULS_PassageGroupKind.Door)
            {
                continue;
            }

            autoComp.GroupComp.CopyGroupControllerCells(run.groupId, groupCells);
            AddPortals(groupCells, cells, open);
        }
    }

    private void AddPortals(List<IntVec3> from, List<IntVec3> into, bool open)
    {
        for (int i = 0; i < from.Count; i++)
        {
            if (open)
            {
                Building_LiftController controller = autoComp.GroupComp.PassageControllerAt(from[i]);
                if (controller == null || (!controller.InLiftProcess && !controller.PassageHasLowered))
                {
                    continue;
                }
            }

            ULS_CellPassage passage = ULS_PassageRules.Evaluate(autoComp.map, from[i]);
            if (passage.Portal && passage.PhysicallyOpen == open && !ULS_PassageRules.VanillaDoorOwnsCell(autoComp.map, from[i]))
            {
                into.Add(from[i]);
            }
        }
    }
}
