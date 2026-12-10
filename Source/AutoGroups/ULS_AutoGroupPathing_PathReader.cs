using Verse.AI;

namespace Universal_Lift_Structure;

public readonly struct ULS_RemainingPath
{
    private readonly PawnPath pawnPath;

    private readonly object vehiclePath;

    public readonly int NodesLeft;

    private ULS_RemainingPath(PawnPath pawnPath)
    {
        this.pawnPath = pawnPath;
        vehiclePath = null;
        NodesLeft = pawnPath.NodesLeftCount;
    }

    private ULS_RemainingPath(object vehiclePath, int nodesLeft)
    {
        pawnPath = null;
        this.vehiclePath = vehiclePath;
        NodesLeft = nodesLeft;
    }

    public static ULS_RemainingPath FromPawnPath(PawnPath pawnPath)
    {
        return pawnPath is { Found: true } ? new ULS_RemainingPath(pawnPath) : default;
    }

    public static ULS_RemainingPath FromVehiclePath(object vehiclePath)
    {
        int nodesLeft = vehiclePath == null ? 0 : ULS_VehicleCompatHooks.PathNodesLeft(vehiclePath);
        return nodesLeft > 0 ? new ULS_RemainingPath(vehiclePath, nodesLeft) : default;
    }

    public IntVec3 Peek(int i)
    {
        if (pawnPath != null)
        {
            return pawnPath.Peek(i);
        }

        return ULS_VehicleCompatHooks.PathPeek(vehiclePath, i);
    }
}
