namespace Universal_Lift_Structure;

internal static class ULS_LoweredDeathScope
{
    [ULS_ScratchBuffer]
    private static readonly List<(Pawn pawn, Thing_ULS_ControllerContainer container)> Entries = new();

    internal static void Push(Pawn pawn, Thing_ULS_ControllerContainer container)
    {
        Entries.Add((pawn, container));
    }

    internal static void Pop(Pawn pawn)
    {
        for (int i = Entries.Count - 1; i >= 0; i--)
        {
            if (Entries[i].pawn == pawn)
            {
                Entries.RemoveAt(i);
                return;
            }
        }
    }

    internal static bool TryGet(Pawn pawn, out Thing_ULS_ControllerContainer container)
    {
        for (int i = Entries.Count - 1; i >= 0; i--)
        {
            if (Entries[i].pawn == pawn)
            {
                container = Entries[i].container;
                return true;
            }
        }

        container = null;
        return false;
    }
}
