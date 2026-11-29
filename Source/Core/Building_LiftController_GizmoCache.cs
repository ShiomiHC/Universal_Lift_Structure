namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    private ULS_GroupLiftVerdict ungroupedVerdict;

    private bool Grouped => cachedGroupComp != null && controllerGroupId >= 1;

    public bool IsGizmoCacheValid =>
        Grouped ? cachedGroupComp.TryGetGroupVerdicts(controllerGroupId, out _, out _) : ungroupedVerdict != null;

    public ULS_GroupLiftVerdict CachedRaiseVerdict =>
        Grouped
            ? cachedGroupComp.TryGetGroupVerdicts(controllerGroupId, out ULS_GroupLiftVerdict raise, out _) ? raise : null
            : ungroupedVerdict;

    public ULS_GroupLiftVerdict CachedLowerVerdict =>
        Grouped
            ? cachedGroupComp.TryGetGroupVerdicts(controllerGroupId, out _, out ULS_GroupLiftVerdict lower) ? lower : null
            : ungroupedVerdict;

    public void CollectGroupAnomalies(
        List<(IntVec3 cell, ULS_LiftBlockKind kind, ULS_LiftActionRequest direction)> outProblemCells,
        List<ULS_OverhangBand> outOverhangBands)
    {
        outProblemCells.Clear();
        outOverhangBands.Clear();
        ULS_GroupLiftVerdict raise = CachedRaiseVerdict;
        ULS_GroupLiftVerdict lower = CachedLowerVerdict;
        CollectAnomalies(raise, ULS_LiftActionRequest.Raise, outProblemCells);
        CollectAnomalies(lower, ULS_LiftActionRequest.Lower, outProblemCells);
        CollectOverhangBands(raise, outOverhangBands);
        CollectOverhangBands(lower, outOverhangBands);
    }

    private static void CollectOverhangBands(ULS_GroupLiftVerdict verdict, List<ULS_OverhangBand> outOverhangBands)
    {
        if (verdict is { ok: false, overhangBands.Count: > 0 })
        {
            for (int i = 0; i < verdict.overhangBands.Count; i++)
            {
                outOverhangBands.Add(new ULS_OverhangBand(verdict.overhangOwners[i], verdict.overhangBands[i]));
            }
        }
    }

    private static void CollectAnomalies(ULS_GroupLiftVerdict verdict, ULS_LiftActionRequest direction,
        List<(IntVec3 cell, ULS_LiftBlockKind kind, ULS_LiftActionRequest direction)> outProblemCells)
    {
        if (verdict is not { ok: false })
        {
            return;
        }

        foreach ((IntVec3 cell, ULS_LiftBlockKind kind) in verdict.problemCells)
        {
            outProblemCells.Add((cell, kind, direction));
        }
    }

    public void RefreshGizmoCache()
    {
        if (Grouped)
        {
            cachedGroupComp.RefreshGroupVerdicts(controllerGroupId);
            return;
        }

        ungroupedVerdict = ULS_GroupLiftVerdict.Reject(ULS_LiftRejectReason.NoGroup);
    }

    public void InvalidateGizmoCache()
    {
        ungroupedVerdict = null;
        if (controllerGroupId >= 1)
        {
            cachedGroupComp?.InvalidateGroupVerdicts(controllerGroupId);
        }
    }
}
