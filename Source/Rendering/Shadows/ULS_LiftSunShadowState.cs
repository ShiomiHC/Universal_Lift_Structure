namespace Universal_Lift_Structure;

internal sealed class ULS_LiftSunShadowState
{
    internal int slotStart = -1;
    internal int slotCapacity;
    internal int slotGeneration = -1;
    internal readonly Dictionary<Building, int> structureIndex = new Dictionary<Building, int>();
    internal int indexVersion = int.MinValue;

    internal int paramsTick = int.MinValue;
    internal int paramsVersion = int.MinValue;
    internal int paramsEpoch = int.MinValue;
    internal int paramsSinkRevision = int.MinValue;

    internal float neighborCoveredDrop = -1f;

    internal readonly ULS_LiftSunShadowCells cells = new ULS_LiftSunShadowCells();
}

internal sealed class ULS_LiftSunShadowCells
{
    internal readonly HashSet<IntVec3> memberCells = new HashSet<IntVec3>();
    internal int maskId;
    internal int serial;
    internal int markedFrame = -1;
    internal int filledVersion = int.MinValue;
}
