namespace Universal_Lift_Structure;

internal static class ULS_LiftPresentation
{
    internal static bool groupDrawPatched;

    internal static bool AnimationEnabled =>
        UniversalLiftStructureMod.Settings is { liftAnimation: true } && groupDrawPatched;

    internal static Func<Map, bool> SimplifiedMap = null;

    internal static bool AnimationActive(Map map) => AnimationEnabled && AllowsAnimation(map);

    internal static bool IndicatorActive(Map map) => map != null && !AnimationActive(map) &&
        UniversalLiftStructureMod.Settings is { hideLiftIndicator: false };

    internal static bool AllowsAnimation(Map map)
    {
        if (map == null)
        {
            return false;
        }

        try
        {
            return SimplifiedMap?.Invoke(map) != true;
        }
        catch (Exception ex)
        {
            ULS_LogText.ReportOnce("ULS_Log_Error_Visual_GroupDraw_MapQueryFailed", map.uniqueID, map.uniqueID, ex);
            return false;
        }
    }

    internal static bool DustActive => UniversalLiftStructureMod.Settings is { liftDust: true };

    internal static bool SoundActive => UniversalLiftStructureMod.Settings is not { liftSound: false };
}
