namespace Universal_Lift_Structure;

public partial class ULS_AutoGroupMapComponent
{
    private void TickPortalTemperature()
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
                GroupComp.PassageControllerAt(cells[i]), rate, twoWay: false);
        }
    }
}
