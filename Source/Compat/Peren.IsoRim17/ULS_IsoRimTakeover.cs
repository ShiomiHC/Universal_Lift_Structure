using HarmonyLib;
using IsoRim;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimTakeover
{
    private static bool? models3D;

    internal static bool Enabled =>
        Models3D && ModelsLoaded && !Patch_IsoRimWallsSkipLiftStructure.Fallback.Missing &&
        !Patch_IsoRimBodiesSkipLift.Fallback.Missing;

    internal static bool StaticModelView => View3D.Active && Enabled;

    internal static bool FrameModelView => View3D.Ready && Enabled;

    private static bool Models3D
    {
        get
        {
            if (models3D == null && IsoRimMod.Settings != null)
            {
                models3D = IsoRimMod.Settings.models3D;
            }

            return models3D == true;
        }
    }

    private static bool ModelsLoaded =>
        UnityData.IsInMainThread ? ULS_IsoRimControllerModel.Available : ULS_IsoRimControllerModel.Loaded;

    internal static void Relatch()
    {
        bool before = Enabled;
        models3D = IsoRimMod.Settings is { models3D: true };
        if (Enabled == before)
        {
            return;
        }

        ULS_IsoRimLiftPresenter.Instance.ClearCaches();
        if (Current.Game != null)
        {
            ULS_SettingsEffects.RefreshLiftPresentationForAllMaps();
        }
    }
}

internal static class ULS_IsoRimLiftSkip
{
    internal static bool Structure(Building building)
    {
        return ULS_IsoRimTakeover.Enabled
            ? ULS_IsoRimLiftPresenter.Instance.Index.TryGetRun(building, out _)
            : ULS_DrawSuppression.InFlight(building);
    }

    internal static bool Thing(Thing thing)
    {
        return ULS_IsoRimTakeover.Enabled
            ? ULS_IsoRimLiftPresenter.Instance.Index.Presents(thing)
            : ULS_DrawSuppression.InFlight(thing);
    }

    internal static bool Cell(Map map, IntVec3 c)
    {
        return ULS_IsoRimTakeover.Enabled
            ? ULS_IsoRimLiftPresenter.Instance.Index.TryGetRunAt(map, c, out _)
            : c.InBounds(map) && c.GetEdifice(map) is { } edifice && ULS_DrawSuppression.InFlight(edifice);
    }
}

[HarmonyPatch(typeof(View3D), "RegenerateAllMaps")]
internal static class Patch_IsoRimRegenerateRelatch
{
    private static void Prefix()
    {
        ULS_IsoRimTakeover.Relatch();
        ULS_IsoRimOverhang.OnViewRegenerate();
        _ = ULS_IsoRimRuinModel.Available;
        ULS_IsoRimLiftPresenter.Instance.RuinPits.InvalidateAll();
    }
}
