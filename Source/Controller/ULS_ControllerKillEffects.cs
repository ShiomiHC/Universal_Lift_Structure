using Verse.Sound;

namespace Universal_Lift_Structure;

internal static class ULS_ControllerKillEffects
{
    private static readonly Func<Building, SoundDef> DestroySound =
        ULS_VisualBinding.Delegate<Func<Building, SoundDef>>(AccessTools.Method(typeof(Building), "GetDestroySound"),
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_ControllerKill_DestroySoundMissing",
                ULS_LogLocate.VanillaMember("Building.GetDestroySound")));

    private static readonly AccessTools.FieldRef<SimpleCurve> ShakeAmountPerAreaCurve =
        ULS_VisualBinding.StaticFieldRef<SimpleCurve>(typeof(Building), "ShakeAmountPerAreaCurve",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_ControllerKill_ShakeCurveMissing",
                ULS_LogLocate.VanillaMember("Building.ShakeAmountPerAreaCurve")));

    internal static void Play(Building_LiftController controller, Map map, bool chained)
    {
        ThingDef def = controller.def;
        if (def.building.destroyEffecter != null && !controller.Position.Fogged(map))
        {
            return;
        }

        if (!chained)
        {
            DestroySound?.Invoke(controller)?.PlayOneShot(new TargetInfo(controller.Position, map));
        }

        foreach (IntVec3 cell in controller.OccupiedRect())
        {
            int puffs = def.building.isNaturalRock ? 1 : Rand.RangeInclusive(3, 5);
            for (int i = 0; i < puffs; i++)
            {
                FleckMaker.ThrowDustPuffThick(cell.ToVector3Shifted(), map, Rand.Range(1.5f, 2f), Color.white);
            }
        }

        if (chained || !controller.Position.ShouldSpawnMotesAt(map))
        {
            return;
        }

        float shake = def.building.destroyShakeAmount;
        if (shake < 0f)
        {
            if (ShakeAmountPerAreaCurve == null)
            {
                return;
            }

            shake = ShakeAmountPerAreaCurve().Evaluate(def.Size.Area);
        }

        CompLifespan lifespan = controller.TryGetComp<CompLifespan>();
        if (lifespan == null || lifespan.age < lifespan.Props.lifespanTicks)
        {
            Find.CameraDriver.shaker.DoShake(shake);
        }
    }
}
