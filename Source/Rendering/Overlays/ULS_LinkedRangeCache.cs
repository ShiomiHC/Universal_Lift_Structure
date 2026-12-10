namespace Universal_Lift_Structure;

internal sealed class ULS_LinkedRangeCache
{
    internal sealed class Entry
    {
        internal readonly List<Building_LiftController> controllers = new();
        internal readonly List<IntVec3> controllerCells = new();
        internal readonly List<IntVec3> objectCells = new();

        internal CellRect bounds;
    }

    internal readonly ULS_RefreshGate gate = new();
    internal int revision = -1;
    internal readonly List<Entry> entries = new();

    internal int count;
}
