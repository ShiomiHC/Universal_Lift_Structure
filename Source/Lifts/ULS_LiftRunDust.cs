namespace Universal_Lift_Structure;

internal sealed class ULS_LiftRunDust
{
    private readonly ULS_ControllerGroupMapComponent groupComp;

    internal ULS_LiftRunDust(ULS_ControllerGroupMapComponent groupComp)
    {
        this.groupComp = groupComp;
    }

    [ULS_ScratchBuffer]
    private static readonly List<CellRect> TmpDustUnits = new();

    private ULS_LiftDustLedger dustLedger;

    internal ULS_LiftDustLedger DustLedger => dustLedger ??= new ULS_LiftDustLedger();

    internal void EmitLiftDust(ULS_GroupLiftRun run, ULS_LiftDustKind kind, float? sinkFraction)
    {
        TmpDustUnits.Clear();
        foreach (Building_LiftController holder in run.holders)
        {
            if (holder is { Spawned: true } && holder.TryGetHeldFootprint(out CellRect rect) &&
                !HasDustUnit(rect, TmpDustUnits.Count))
            {
                TmpDustUnits.Add(rect);
            }
        }

        int holderUnits = TmpDustUnits.Count;
        foreach (Building_LiftController member in run.members)
        {
            if (member is { Spawned: true } && !CoveredByHolderUnit(member.Position, holderUnits))
            {
                TmpDustUnits.Add(CellRect.SingleCell(member.Position));
            }
        }

        ULS_LiftDust.Emit(groupComp.map, run, TmpDustUnits, kind, sinkFraction);
        TmpDustUnits.Clear();
    }

    private static bool HasDustUnit(CellRect rect, int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (TmpDustUnits[i] == rect)
            {
                return true;
            }
        }

        return false;
    }

    private static bool CoveredByHolderUnit(IntVec3 cell, int holderUnits)
    {
        for (int i = 0; i < holderUnits; i++)
        {
            if (TmpDustUnits[i].Contains(cell))
            {
                return true;
            }
        }

        return false;
    }
}
