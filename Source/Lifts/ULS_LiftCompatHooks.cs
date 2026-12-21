namespace Universal_Lift_Structure;

internal sealed record ULS_ExternalCellCheck(Func<Map, IntVec3, bool> Blocked, string ReasonKey);

internal static class ULS_LiftCompatHooks
{
    internal static Func<Building, Building, bool> AttachedToEdifice { get; set; }

    internal static ULS_ExternalCellCheck ExternalCellCheck { get; private set; }

    internal static void RegisterExternalCellCheck(ULS_ExternalCellCheck check)
    {
        if (ExternalCellCheck != null)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_LiftCommand_ExternalCellCheckTwice"));
        }

        ExternalCellCheck = check ?? throw new ArgumentNullException(nameof(check));
    }

    internal static ULS_ExternalCellCheck RequireExternalCellCheck()
    {
        return ExternalCellCheck ??
               throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_LiftCommand_ExternalCellCheckMissing"));
    }
}
