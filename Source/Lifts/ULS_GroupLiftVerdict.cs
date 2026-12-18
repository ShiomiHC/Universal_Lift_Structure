namespace Universal_Lift_Structure;

public enum ULS_LiftBlockKind
{
    PowerOff,

    WaterUnsupported,

    OverhangUncovered,

    NonDestroyable,

    ExternalCellCheck
}

public enum ULS_LiftRejectReason
{
    None,

    NoGroup,

    PowerInsufficient,

    MultiCellNeedEveryCell,

    MultiCellCrossGroup,

    GroupDisabled,

    WaterUnsupported,

    NonDestroyableThing,

    OverhangUncovered,

    ExternalCellCheck,

    TrayNotReady,

    TrayRemoving,
}

public enum ULS_VerdictInFlight
{
    None,
    Same,
    Reverse
}

public sealed class ULS_GroupLiftVerdict
{
    public bool ok;

    public ULS_LiftRejectReason reason;

    public bool lowering;

    public ULS_VerdictInFlight inFlight;

    public bool settled;

    public readonly List<(IntVec3 cell, ULS_LiftBlockKind kind)> problemCells =
        new List<(IntVec3, ULS_LiftBlockKind)>();

    private HashSet<IntVec3> problemCellSet;

    public readonly List<Rect> overhangBands = new List<Rect>();
    public readonly List<Building> overhangOwners = new List<Building>();

    public static ULS_GroupLiftVerdict Ok()
    {
        return new ULS_GroupLiftVerdict { ok = true };
    }

    public static ULS_GroupLiftVerdict Reject(ULS_LiftRejectReason reason)
    {
        return new ULS_GroupLiftVerdict { ok = false, reason = reason };
    }

    public void AddProblemCell(IntVec3 cell, ULS_LiftBlockKind kind)
    {
        problemCellSet ??= new HashSet<IntVec3>();
        if (problemCellSet.Add(cell))
        {
            problemCells.Add((cell, kind));
        }
    }
}

public static class ULS_GroupLiftVerdictText
{
    private const int NoGroupShownOnceKey = 0x554C5347;

    public static string ReasonText(ULS_GroupLiftVerdict verdict)
    {
        if (verdict.reason == ULS_LiftRejectReason.NoGroup)
        {
            ULS_LogText.ReportOnce("ULS_Log_Error_Gameplay_LiftCommand_NoGroupShown", NoGroupShownOnceKey);
            return string.Empty;
        }

        return ReasonKey(verdict.reason).Translate();
    }

    public static string ReasonKey(ULS_LiftRejectReason reason)
    {
        return reason switch
        {
            ULS_LiftRejectReason.None or ULS_LiftRejectReason.NoGroup => throw new ArgumentOutOfRangeException(nameof(reason), reason, ULS_LogText.ThrowText("ULS_Log_Throw_Visual_LiftCommand_OkHasNoReason")),
            ULS_LiftRejectReason.PowerInsufficient => "ULS_Reason_Group_PowerInsufficient",
            ULS_LiftRejectReason.MultiCellCrossGroup => "ULS_Reason_Group_MultiCellCrossGroup",
            ULS_LiftRejectReason.MultiCellNeedEveryCell => "ULS_Reason_Group_MultiCellNeedControllerEveryCell",
            ULS_LiftRejectReason.GroupDisabled => "ULS_Reason_Group_Disabled",
            ULS_LiftRejectReason.WaterUnsupported => "ULS_Reason_Group_Unsupported",
            ULS_LiftRejectReason.OverhangUncovered => "ULS_Reason_Group_Overhang",
            ULS_LiftRejectReason.NonDestroyableThing => "ULS_Reason_Group_NonDestroyable",
            ULS_LiftRejectReason.TrayRemoving => "ULS_Reason_Group_TrayRemoving",
            ULS_LiftRejectReason.TrayNotReady => "ULS_Reason_Group_TrayNotReady",
            ULS_LiftRejectReason.ExternalCellCheck => ULS_LiftCompatHooks.RequireExternalCellCheck().ReasonKey
        };
    }

    public static ULS_InspectStateLine InspectCoveredBy(ULS_LiftRejectReason reason)
    {
        return reason switch
        {
            ULS_LiftRejectReason.None => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.NoGroup => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.PowerInsufficient => ULS_InspectStateLine.Power,
            ULS_LiftRejectReason.MultiCellNeedEveryCell => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.MultiCellCrossGroup => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.GroupDisabled => ULS_InspectStateLine.GroupDisabled,
            ULS_LiftRejectReason.WaterUnsupported => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.NonDestroyableThing => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.OverhangUncovered => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.TrayRemoving => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.TrayNotReady => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.ExternalCellCheck => ULS_InspectStateLine.None
        };
    }
}

[Flags]
public enum ULS_InspectStateLine
{
    None = 0,
    GroupDisabled = 2,
    Power = 4
}
