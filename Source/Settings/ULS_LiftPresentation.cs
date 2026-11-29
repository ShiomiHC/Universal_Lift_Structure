namespace Universal_Lift_Structure;

internal static class ULS_LiftPresentation
{
    internal static bool groupDrawPatched;

    internal static bool AnimationActive =>
        UniversalLiftStructureMod.Settings is { liftAnimation: true } && groupDrawPatched;

    internal static bool DustActive => UniversalLiftStructureMod.Settings is { liftDust: true };

    internal static bool SoundActive => UniversalLiftStructureMod.Settings is not { liftSound: false };
}
